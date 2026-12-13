using Domin.Entity;
using FreeBook.Services;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.Common.Configuration;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Infrastructure.IRepository.ServiceRepository;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace FreeBook.Tests;

/// <summary>
/// InMemory coverage for the expiry reminder orchestration: stage selection,
/// localized email, admin notification pairing, and idempotency.
/// </summary>
public class SubscriptionExpiryNotificationTests
{
    private static FreeBookDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<FreeBookDbContext>()
            .UseInMemoryDatabase($"FreeBookExpiryNotifications_{Guid.NewGuid():N}")
            .Options);

    private static SubscriberDto NewSubscriber(string email = "ahmed@example.com") => new()
    {
        Id = Guid.NewGuid(),
        FirstName = "Ahmed",
        LastName = "Ali",
        NationalId = "12345678901234",
        MobileNumber = "0501234567",
        Email = email,
        AreaId = Guid.NewGuid(),
        GovernorateId = Guid.NewGuid()
    };

    private static SubscriptionDto NewSubscription(
        SubscriberDto subscriber,
        int daysLeft,
        int? startsInDays = null)
    {
        var today = DateTime.UtcNow.Date;
        return new SubscriptionDto
        {
            Id = Guid.NewGuid(),
            SubscriberId = subscriber.Id,
            StartDate = startsInDays is null
                ? today.AddDays(-10)
                : today.AddDays(startsInDays.Value),
            EndDate = today.AddDays(daysLeft).AddHours(12)
        };
    }

    private static SubscriptionExpiryNotificationService CreateService(
        FreeBookDbContext context,
        ISubscriptionRepository subscriptionRepo,
        IServiceRepository<SubscriberDto, SubscriberCommand> subscriberRepo,
        SubscriptionExpirySettings? settings = null)
    {
        var memberNotifications = new MemberNotificationService(
            new ServicesMemberNotification(context, Mock.Of<ILogger<ServicesMemberNotification>>()),
            new ServicesEmailOutbox(context, Mock.Of<ILogger<ServicesEmailOutbox>>()),
            Options.Create(new EmailSettings { DefaultCulture = "en" }),
            Options.Create(new FineSettings()),
            Mock.Of<ILogger<MemberNotificationService>>());

        return new SubscriptionExpiryNotificationService(
            subscriptionRepo,
            subscriberRepo,
            new ServicesNotification(context, Mock.Of<ILogger<ServicesNotification>>()),
            new ServicesSubscriptionExpiryNotification(
                context,
                Mock.Of<ILogger<ServicesSubscriptionExpiryNotification>>()),
            memberNotifications,
            Mock.Of<ILogger<SubscriptionExpiryNotificationService>>(),
            Options.Create(settings ?? new SubscriptionExpirySettings()));
    }

    private static Mock<ISubscriptionRepository> SetupExpiring(params SubscriptionDto[] subscriptions)
    {
        var repo = new Mock<ISubscriptionRepository>();
        repo.Setup(x => x.GetExpiringSubscriptionsAsync(It.IsAny<int>()))
            .ReturnsAsync(Result.Success(subscriptions.ToList()));
        return repo;
    }

    private static Mock<IServiceRepository<SubscriberDto, SubscriberCommand>> SetupSubscribers(
        params SubscriberDto[] subscribers)
    {
        var repo = new Mock<IServiceRepository<SubscriberDto, SubscriberCommand>>();
        foreach (var subscriber in subscribers)
        {
            repo.Setup(x => x.FindByIdAsync(subscriber.Id))
                .ReturnsAsync(Result.Success<SubscriberDto?>(subscriber));
        }
        return repo;
    }

    [Fact]
    public async Task SendsLocalizedEmailAndWritesAdminNotificationForStage()
    {
        using var context = CreateContext();
        var subscriber = NewSubscriber();
        var subscription = NewSubscription(subscriber, 3);
        var service = CreateService(
            context,
            SetupExpiring(subscription).Object,
            SetupSubscribers(subscriber).Object);

        var sent = await service.SendExpiryNotificationsAsync();

        Assert.Equal(1, sent);

        // Check that admin notification was created
        var notification = await context.Notifications.SingleAsync();
        Assert.Equal(NotificationType.SubscriptionExpiring, notification.Type);
        Assert.Equal($"sub:{subscription.Id}:3", notification.DedupeKey);
        Assert.Equal(3, notification.Days);
        Assert.Equal("Ahmed Ali", notification.SubscriberName);

        // Check that outbox record was created
        var outbox = await context.EmailOutboxMessages.SingleAsync();
        Assert.Equal(subscriber.Email, outbox.ToEmail);
        Assert.Contains("expires in 3 day(s)", outbox.Subject);
        Assert.Contains("<strong>3 day(s)</strong>", outbox.HtmlBody);
        Assert.Contains(subscription.EndDate.ToString("yyyy-MM-dd"), outbox.HtmlBody);
        Assert.Contains(
            "<a href=\"http://localhost:5128/Member/Subscriptions\">",
            outbox.HtmlBody);

        var record = await context.SubscriptionExpiryNotifications.SingleAsync();
        Assert.Equal(subscription.Id, record.SubscriptionId);
        Assert.Equal(3, record.StageDays);
        Assert.Equal("Email", record.Channel);
        Assert.Equal("en", record.Culture);
        Assert.Equal(subscriber.Email, record.RecipientEmail);
    }

    [Fact]
    public async Task SecondRunDoesNotSendDuplicateEmailOrRows()
    {
        using var context = CreateContext();
        var subscriber = NewSubscriber();
        var subscription = NewSubscription(subscriber, 3);
        var service = CreateService(
            context,
            SetupExpiring(subscription).Object,
            SetupSubscribers(subscriber).Object);

        Assert.Equal(1, await service.SendExpiryNotificationsAsync());
        Assert.Equal(0, await service.SendExpiryNotificationsAsync());

        Assert.Single(context.EmailOutboxMessages);
        Assert.Equal(1, await context.Notifications.CountAsync());
        Assert.Equal(1, await context.SubscriptionExpiryNotifications.CountAsync());
    }

    [Fact]
    public async Task NotifiesConfiguredStagesAndSkipsDistantOrFutureSubscriptions()
    {
        using var context = CreateContext();
        var subscriber = NewSubscriber();
        var sevenDays = NewSubscription(subscriber, 7);
        var twoDays = NewSubscription(subscriber, 2);
        var tomorrow = NewSubscription(subscriber, 1);
        var distant = NewSubscription(subscriber, 8);
        var future = NewSubscription(subscriber, 3, startsInDays: 5);

        var service = CreateService(
            context,
            SetupExpiring(sevenDays, twoDays, tomorrow, distant, future).Object,
            SetupSubscribers(subscriber).Object);

        var sent = await service.SendExpiryNotificationsAsync();

        Assert.Equal(3, sent);
        Assert.Equal(3, await context.EmailOutboxMessages.CountAsync());

        var stages = await context.SubscriptionExpiryNotifications
            .OrderByDescending(x => x.StageDays)
            .Select(x => x.StageDays)
            .ToListAsync();
        Assert.Equal(new[] { 7, 3, 1 }, stages);

        var keys = await context.Notifications
            .OrderByDescending(x => x.Days)
            .Select(x => x.DedupeKey)
            .ToListAsync();
        Assert.Equal(
            new[]
            {
                $"sub:{sevenDays.Id}:7",
                $"sub:{twoDays.Id}:3",
                $"sub:{tomorrow.Id}:1"
            },
            keys);
    }

    [Fact]
    public async Task UsesArabicResourcesAndConfiguredBaseUrl()
    {
        using var context = CreateContext();
        var subscriber = NewSubscriber();
        var subscription = NewSubscription(subscriber, 1);

        var memberNotifications = new MemberNotificationService(
            new ServicesMemberNotification(context, Mock.Of<ILogger<ServicesMemberNotification>>()),
            new ServicesEmailOutbox(context, Mock.Of<ILogger<ServicesEmailOutbox>>()),
            Options.Create(new EmailSettings { DefaultCulture = "ar", BaseUrl = "https://library.example/" }),
            Options.Create(new FineSettings()),
            Mock.Of<ILogger<MemberNotificationService>>());

        var service = new SubscriptionExpiryNotificationService(
            SetupExpiring(subscription).Object,
            SetupSubscribers(subscriber).Object,
            new ServicesNotification(context, Mock.Of<ILogger<ServicesNotification>>()),
            new ServicesSubscriptionExpiryNotification(
                context,
                Mock.Of<ILogger<ServicesSubscriptionExpiryNotification>>()),
            memberNotifications,
            Mock.Of<ILogger<SubscriptionExpiryNotificationService>>(),
            Options.Create(new SubscriptionExpirySettings()));

        await service.SendExpiryNotificationsAsync();

        var outbox = Assert.Single(context.EmailOutboxMessages);
        Assert.Equal("اشتراكك في Bookify ينتهي خلال 1 يوم", outbox.Subject);
        Assert.Contains("ينتهي اشتراكك خلال", outbox.HtmlBody);
        Assert.Contains(
            "<a href=\"https://library.example/Member/Subscriptions\">",
            outbox.HtmlBody);
        Assert.Contains("https://library.example/Member/Subscriptions", outbox.TextBody);
    }

    [Fact]
    public async Task DisabledSettingsSendNothing()
    {
        using var context = CreateContext();
        var subscriber = NewSubscriber();
        var subscription = NewSubscription(subscriber, 3);
        var subscriptionRepo = SetupExpiring(subscription);
        var service = CreateService(
            context,
            subscriptionRepo.Object,
            SetupSubscribers(subscriber).Object,
            new SubscriptionExpirySettings { Enabled = false });

        var sent = await service.SendExpiryNotificationsAsync();

        Assert.Equal(0, sent);
        Assert.Empty(context.EmailOutboxMessages);
        Assert.Equal(0, await context.Notifications.CountAsync());
        Assert.Equal(0, await context.SubscriptionExpiryNotifications.CountAsync());
        subscriptionRepo.Verify(x => x.GetExpiringSubscriptionsAsync(It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task MissingSubscriberEmailSkipsEmailButKeepsAdminNotification()
    {
        using var context = CreateContext();
        var subscriber = NewSubscriber(email: string.Empty);
        var subscription = NewSubscription(subscriber, 1);
        var service = CreateService(
            context,
            SetupExpiring(subscription).Object,
            SetupSubscribers(subscriber).Object);

        var sent = await service.SendExpiryNotificationsAsync();

        Assert.Equal(0, sent);
        Assert.Empty(context.EmailOutboxMessages);
        Assert.Equal(1, await context.Notifications.CountAsync());
        Assert.Equal(0, await context.SubscriptionExpiryNotifications.CountAsync());
    }

    [Fact]
    public async Task ExpiredSubscriptionIsIgnored()
    {
        using var context = CreateContext();
        var subscriber = NewSubscriber();
        var subscription = NewSubscription(subscriber, -1);
        var service = CreateService(
            context,
            SetupExpiring(subscription).Object,
            SetupSubscribers(subscriber).Object);

        var sent = await service.SendExpiryNotificationsAsync();

        Assert.Equal(0, sent);
        Assert.Empty(context.EmailOutboxMessages);
        Assert.Equal(0, await context.Notifications.CountAsync());
    }
}
