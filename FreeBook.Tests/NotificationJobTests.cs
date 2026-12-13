using Domin.Entity;
using FreeBook.Jobs;
using FreeBook.Services;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.Common.Configuration;
using Infrastructure.Common.Interfaces;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Infrastructure.IRepository.ServiceRepository;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace FreeBook.Tests;

public class NotificationJobTests
{
    private static FreeBookDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<FreeBookDbContext>()
            .UseInMemoryDatabase($"FreeBookJobNotifications_{Guid.NewGuid():N}")
            .Options);

    private static SubscriberDto NewSubscriber() => new()
    {
        Id = Guid.NewGuid(),
        FirstName = "Ahmed",
        LastName = "Ali",
        NationalId = "12345678901234",
        MobileNumber = "0501234567",
        Email = "ahmed@example.com",
        AreaId = Guid.NewGuid(),
        GovernorateId = Guid.NewGuid()
    };

    private static SubscriptionExpiryNotificationService CreateExpiryService(
        FreeBookDbContext context,
        ISubscriptionRepository subscriptionRepo,
        IServiceRepository<SubscriberDto, SubscriberCommand> subscriberRepo)
    {
        var notificationRepo = new ServicesNotification(context, Mock.Of<ILogger<ServicesNotification>>());
        var expiryRepo = new ServicesSubscriptionExpiryNotification(
            context,
            Mock.Of<ILogger<ServicesSubscriptionExpiryNotification>>());
        var memberNotifications = new MemberNotificationService(
            new ServicesMemberNotification(context, Mock.Of<ILogger<ServicesMemberNotification>>()),
            new ServicesEmailOutbox(context, Mock.Of<ILogger<ServicesEmailOutbox>>()),
            Options.Create(new EmailSettings()),
            Options.Create(new FineSettings()),
            Mock.Of<ILogger<MemberNotificationService>>());

        return new SubscriptionExpiryNotificationService(
            subscriptionRepo,
            subscriberRepo,
            notificationRepo,
            expiryRepo,
            memberNotifications,
            Mock.Of<ILogger<SubscriptionExpiryNotificationService>>(),
            Options.Create(new SubscriptionExpirySettings()));
    }

    [Fact]
    public async Task ExpiryService_WritesOneNotificationPerStage()
    {
        using var context = CreateContext();
        var subscriber = NewSubscriber();
        var subscription = new SubscriptionDto
        {
            Id = Guid.NewGuid(),
            SubscriberId = subscriber.Id,
            EndDate = DateTime.UtcNow.AddDays(2)
        };

        var subRepo = new Mock<ISubscriptionRepository>();
        subRepo.Setup(x => x.GetExpiringSubscriptionsAsync(7))
            .ReturnsAsync(Result.Success(new List<SubscriptionDto> { subscription }));
        var subscriberRepo = new Mock<IServiceRepository<SubscriberDto, SubscriberCommand>>();
        subscriberRepo.Setup(x => x.FindByIdAsync(subscriber.Id))
            .ReturnsAsync(Result.Success<SubscriberDto?>(subscriber));

        var service = CreateExpiryService(context, subRepo.Object, subscriberRepo.Object);

        var sent1 = await service.SendExpiryNotificationsAsync();
        var sent2 = await service.SendExpiryNotificationsAsync();

        Assert.Equal(1, sent1);
        Assert.Equal(0, sent2);

        var stored = await context.Notifications.SingleAsync();
        Assert.Equal(NotificationType.SubscriptionExpiring, stored.Type);
        Assert.Equal($"sub:{subscription.Id}:3", stored.DedupeKey);
        Assert.Equal(3, stored.Days);
        Assert.Equal("Ahmed Ali", stored.SubscriberName);
    }

    [Fact]
    public async Task ExpiryService_UsesOneDayStageForTomorrow()
    {
        using var context = CreateContext();
        var subscriber = NewSubscriber();
        var subscription = new SubscriptionDto
        {
            Id = Guid.NewGuid(),
            SubscriberId = subscriber.Id,
            EndDate = DateTime.UtcNow.AddDays(1)
        };

        var subRepo = new Mock<ISubscriptionRepository>();
        subRepo.Setup(x => x.GetExpiringSubscriptionsAsync(7))
            .ReturnsAsync(Result.Success(new List<SubscriptionDto> { subscription }));
        var subscriberRepo = new Mock<IServiceRepository<SubscriberDto, SubscriberCommand>>();
        subscriberRepo.Setup(x => x.FindByIdAsync(subscriber.Id))
            .ReturnsAsync(Result.Success<SubscriberDto?>(subscriber));

        var service = CreateExpiryService(context, subRepo.Object, subscriberRepo.Object);

        await service.SendExpiryNotificationsAsync();

        var stored = await context.Notifications.SingleAsync();
        Assert.Equal($"sub:{subscription.Id}:1", stored.DedupeKey);
        Assert.Equal(1, stored.Days);
    }

    private static RentalDto NewOverdueRental(SubscriberDto subscriber, out Guid copyId)
    {
        copyId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var endDate = new DateTime(now.Year, now.Month, now.Day, 0, 0, 0, DateTimeKind.Utc).AddDays(-4);
        return new RentalDto
        {
            Id = Guid.NewGuid(),
            SubscriberId = subscriber.Id,
            StartDate = endDate.AddDays(-20),
            RentalCopies = new List<RentalCopyDto>
            {
                new()
                {
                    RentalId = Guid.Empty,
                    BookCopyId = copyId,
                    BookCopy = new BookCopyDto
                    {
                        Id = copyId,
                        Book = new BookDto { Id = Guid.NewGuid(), Name = "Clean Code" }
                    },
                    EndDate = endDate
                }
            }
        };
    }

    [Fact]
    public async Task OverdueService_WritesOneNotificationPerOverdueCopy()
    {
        using var context = CreateContext();
        var notificationRepo = new ServicesNotification(context, Mock.Of<ILogger<ServicesNotification>>());
        var overdueRepo = new ServicesOverdueNotification(context, Mock.Of<ILogger<ServicesOverdueNotification>>());
        var memberNotifications = new MemberNotificationService(
            new ServicesMemberNotification(context, Mock.Of<ILogger<ServicesMemberNotification>>()),
            new ServicesEmailOutbox(context, Mock.Of<ILogger<ServicesEmailOutbox>>()),
            Options.Create(new EmailSettings()),
            Options.Create(new FineSettings()),
            Mock.Of<ILogger<MemberNotificationService>>());

        var subscriber = NewSubscriber();
        var rental = NewOverdueRental(subscriber, out var copyId);

        var rentalRepo = new Mock<IRentalRepository>();
        rentalRepo.Setup(x => x.GetOverdueRentalsAsync())
            .ReturnsAsync(Result.Success(new List<RentalDto> { rental }));
        var subscriberRepo = new Mock<IServiceRepository<SubscriberDto, SubscriberCommand>>();
        subscriberRepo.Setup(x => x.FindByIdAsync(subscriber.Id))
            .ReturnsAsync(Result.Success<SubscriberDto?>(subscriber));

        var service = new OverdueNotificationService(
            rentalRepo.Object,
            subscriberRepo.Object,
            overdueRepo,
            notificationRepo,
            memberNotifications,
            Mock.Of<ILogger<OverdueNotificationService>>(),
            Options.Create(new OverdueNotificationSettings()));

        await service.SendOverdueNotificationsAsync();
        await service.SendOverdueNotificationsAsync();

        var stored = await context.Notifications.SingleAsync();
        Assert.Equal(NotificationType.RentalOverdue, stored.Type);
        Assert.Equal($"overdue:{rental.Id}:{copyId}", stored.DedupeKey);
        Assert.Equal("Clean Code", stored.BookTitle);
        Assert.Equal(5, stored.Days);
    }

    [Fact]
    public async Task FineJob_WritesNotificationWithCalculatedAmount()
    {
        using var context = CreateContext();
        var notificationRepo = new ServicesNotification(context, Mock.Of<ILogger<ServicesNotification>>());
        var memberNotifications = new MemberNotificationService(
            new ServicesMemberNotification(context, Mock.Of<ILogger<ServicesMemberNotification>>()),
            new ServicesEmailOutbox(context, Mock.Of<ILogger<ServicesEmailOutbox>>()),
            Options.Create(new EmailSettings()),
            Options.Create(new FineSettings { DailyRate = 1m, GracePeriodDays = 0, MaxFinePerBook = 50m }),
            Mock.Of<ILogger<MemberNotificationService>>());

        var subscriber = NewSubscriber();
        var rental = NewOverdueRental(subscriber, out var copyId);
        rental.TotalFine = 0;

        RentalCommand? savedCommand = null;
        var rentalRepo = new Mock<IRentalRepository>();
        rentalRepo.Setup(x => x.GetRentalsWithOutstandingFinesAsync())
            .ReturnsAsync(Result.Success(new List<RentalDto> { rental }));
        rentalRepo.Setup(x => x.SaveAsync(It.IsAny<RentalCommand>(), It.IsAny<Guid?>()))
            .Callback<RentalCommand, Guid?>((command, _) => savedCommand = command)
            .ReturnsAsync(Result.Success(true));
        var subscriberRepo = new Mock<IServiceRepository<SubscriberDto, SubscriberCommand>>();
        subscriberRepo.Setup(x => x.FindByIdAsync(subscriber.Id))
            .ReturnsAsync(Result.Success<SubscriberDto?>(subscriber));

        var job = new FineCalculationJob(
            rentalRepo.Object,
            subscriberRepo.Object,
            notificationRepo,
            memberNotifications,
            Mock.Of<ISmsService>(),
            Options.Create(new FineSettings { DailyRate = 1m, GracePeriodDays = 0, MaxFinePerBook = 50m }),
            Mock.Of<ILogger<FineCalculationJob>>());

        await job.CalculateDailyFinesAsync();
        await job.CalculateDailyFinesAsync();

        var stored = await context.Notifications.SingleAsync();
        Assert.Equal(NotificationType.FineApplied, stored.Type);
        Assert.Equal($"fine:{rental.Id}:{copyId}", stored.DedupeKey);
        Assert.Equal(4m, stored.Amount);
        Assert.Equal("Clean Code", stored.BookTitle);
        Assert.NotNull(savedCommand);
        Assert.Equal(4m, savedCommand!.TotalFine);
    }
}
