using System;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Data;
using Infrastructure.IRepository.ServiceRepository;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;

namespace FreeBook.Tests;

public class SubscriptionRepositoryTests
{
    [Fact]
    public async Task SaveAsync_RejectsInvertedDateRange()
    {
        using var context = CreateContext();
        var subscriberId = await SeedSubscriberAsync(context);
        var subscriptions = CreateRepository(context);

        var result = await subscriptions.SaveAsync(new SubscriptionCommand
        {
            SubscriberId = subscriberId,
            StartDate = DateTime.UtcNow.AddDays(10),
            EndDate = DateTime.UtcNow.AddDays(1),
            CreatedById = "admin-id"
        });

        Assert.False(result.IsSuccess);
        Assert.Equal("INVALID_DATE_RANGE", result.Error?.Code);
        Assert.Empty(await context.Subscriptions.ToListAsync());
    }

    [Fact]
    public async Task SaveAsync_RejectsUnknownSubscriber()
    {
        using var context = CreateContext();
        var subscriptions = CreateRepository(context);

        var result = await subscriptions.SaveAsync(new SubscriptionCommand
        {
            SubscriberId = Guid.NewGuid(),
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddMonths(1),
            CreatedById = "admin-id"
        });

        Assert.False(result.IsSuccess);
        Assert.Equal("SUBSCRIBER_NOT_FOUND", result.Error?.Code);
    }

    [Fact]
    public async Task SaveAsync_PersistsValidSubscription()
    {
        using var context = CreateContext();
        var subscriberId = await SeedSubscriberAsync(context);
        var subscriptions = CreateRepository(context);
        var start = DateTime.UtcNow;
        var end = start.AddMonths(1);

        var result = await subscriptions.SaveAsync(new SubscriptionCommand
        {
            SubscriberId = subscriberId,
            StartDate = start,
            EndDate = end,
            CreatedById = "admin-id"
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        var saved = await context.Subscriptions.SingleAsync();
        Assert.Equal(subscriberId, saved.SubscriberId);
        Assert.Equal(end, saved.EndDate);
    }

    private static ServicesSubscription CreateRepository(FreeBookDbContext context) =>
        new(context, Mock.Of<ILogger<ServicesSubscription>>());

    private static FreeBookDbContext CreateContext() => new(new DbContextOptionsBuilder<FreeBookDbContext>()
        .UseInMemoryDatabase($"SubscriptionTests_{Guid.NewGuid():N}")
        .Options);

    private static async Task<Guid> SeedSubscriberAsync(FreeBookDbContext context)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var governorate = new Governorate { Id = Guid.NewGuid(), Name = $"Sub Gov {suffix}" };
        var area = new Area { Id = Guid.NewGuid(), Name = $"Sub Area {suffix}", GovernorateId = governorate.Id };
        var subscriber = new Subscriber
        {
            Id = Guid.NewGuid(),
            FirstName = "Subscription",
            LastName = suffix,
            DateOfBirth = DateTime.UtcNow.AddYears(-30),
            NationalId = $"77{suffix}",
            MobileNumber = $"015{suffix}",
            Email = $"subscription-{suffix}@test.local",
            GovernorateId = governorate.Id,
            AreaId = area.Id
        };

        context.AddRange(governorate, area, subscriber);
        await context.SaveChangesAsync();
        return subscriber.Id;
    }
}
