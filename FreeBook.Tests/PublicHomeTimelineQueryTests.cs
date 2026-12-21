using System;
using System.Linq;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Data;
using Infrastructure.IRepository.ServiceRepository;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FreeBook.Tests;

public class PublicHomeTimelineQueryTests
{
    [Fact]
    public async Task GetAdminTimelineAsync_EnrichesRenewalsFromPaymentIntent()
    {
        await using var context = CreateContext();
        var subscriber = NewSubscriber("Renewal Timeline");
        var payment = new PaymentIntent
        {
            Id = Guid.NewGuid(),
            SubscriberId = subscriber.Id,
            Amount = 12.5m,
            Currency = "USD",
            Status = "Succeeded",
            CreatedOn = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc),
            CompletedOn = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc)
        };
        var renewal = new Subscription
        {
            Id = Guid.NewGuid(),
            SubscriberId = subscriber.Id,
            StartDate = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc),
            EndDate = new DateTime(2027, 1, 19, 0, 0, 0, DateTimeKind.Utc),
            CreatedOn = payment.CreatedOn,
            RenewalPaymentIntentId = payment.Id
        };
        var manual = new Subscription
        {
            Id = Guid.NewGuid(),
            SubscriberId = subscriber.Id,
            StartDate = new DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc),
            EndDate = new DateTime(2027, 1, 17, 0, 0, 0, DateTimeKind.Utc),
            CreatedOn = new DateTime(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc)
        };

        context.AddRange(subscriber, payment, renewal, manual);
        await context.SaveChangesAsync();

        var service = new ServicesPublicHome(context, NullLogger<ServicesPublicHome>.Instance);
        var result = await service.GetAdminTimelineAsync(10);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var items = result.Value!;
        Assert.Equal(2, items.Count);

        var renewalItem = Assert.Single(items, x => x.EventType == AdminTimelineEventType.Renewal);
        Assert.Equal(12.5m, renewalItem.Amount);
        Assert.Equal("USD", renewalItem.Currency);
        Assert.True(renewalItem.IsPaid);
        Assert.Equal(renewal.CreatedOn, renewalItem.OccurredOn);
        Assert.Equal(subscriber.FullName, renewalItem.SubscriberName);

        var manualItem = Assert.Single(items, x => x.EventType == AdminTimelineEventType.NewSubscription);
        Assert.Null(manualItem.Amount);
        Assert.Null(manualItem.Currency);
        Assert.Null(manualItem.IsPaid);
    }

    [Fact]
    public async Task GetAdminTimelineAsync_OrdersFinesByAppliedOnAndIncludesPaidFines()
    {
        await using var context = CreateContext();
        var subscriber = NewSubscriber("Fine Timeline");
        var appliedOn = new DateTime(2026, 12, 21, 8, 0, 0, DateTimeKind.Utc);
        var paidAppliedOn = new DateTime(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc);
        var legacyStart = new DateTime(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);

        var unpaid = new Rental
        {
            Id = Guid.NewGuid(),
            SubscriberId = subscriber.Id,
            StartDate = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc),
            TotalFine = 7m,
            FineAppliedOn = appliedOn
        };
        var paid = new Rental
        {
            Id = Guid.NewGuid(),
            SubscriberId = subscriber.Id,
            StartDate = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc),
            TotalFine = 3m,
            FineAppliedOn = paidAppliedOn,
            PenaltyPaid = true,
            PenaltyPaidOn = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc)
        };
        var legacy = new Rental
        {
            Id = Guid.NewGuid(),
            SubscriberId = subscriber.Id,
            StartDate = legacyStart,
            TotalFine = 5m
        };

        context.AddRange(subscriber, unpaid, paid, legacy);
        await context.SaveChangesAsync();

        var service = new ServicesPublicHome(context, NullLogger<ServicesPublicHome>.Instance);
        var result = await service.GetAdminTimelineAsync(10);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var items = result.Value!;
        Assert.Equal(3, items.Count);
        Assert.All(items, item => Assert.Equal(AdminTimelineEventType.Fine, item.EventType));
        Assert.Equal(new[] { appliedOn, paidAppliedOn, legacyStart }, items.Select(x => x.OccurredOn));

        var unpaidItem = Assert.Single(items, x => x.Amount == 7m);
        Assert.False(unpaidItem.IsPaid);
        var paidItem = Assert.Single(items, x => x.Amount == 3m);
        Assert.True(paidItem.IsPaid);
        Assert.Single(items, x => x.Amount == 5m);
    }

    [Fact]
    public async Task GetAdminTimelineAsync_AppliesTakeToMergedSubscriptionsAndFines()
    {
        await using var context = CreateContext();
        var subscriber = NewSubscriber("Take Timeline");

        context.AddRange(
            subscriber,
            NewSubscription(subscriber.Id, new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc)),
            NewSubscription(subscriber.Id, new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc)),
            NewRental(subscriber.Id, new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc), 2m),
            NewRental(subscriber.Id, new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc), 1m));
        await context.SaveChangesAsync();

        var service = new ServicesPublicHome(context, NullLogger<ServicesPublicHome>.Instance);
        var result = await service.GetAdminTimelineAsync(2);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var items = result.Value!;
        Assert.Equal(2, items.Count);
        Assert.Equal(
            new[]
            {
                new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc)
            },
            items.Select(x => x.OccurredOn));
        Assert.Equal(AdminTimelineEventType.Fine, items[0].EventType);
        Assert.Equal(AdminTimelineEventType.NewSubscription, items[1].EventType);
    }

    private static FreeBookDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<FreeBookDbContext>()
            .UseInMemoryDatabase($"PublicHomeTimeline_{Guid.NewGuid():N}")
            .Options);

    private static Subscriber NewSubscriber(string name) => new()
    {
        Id = Guid.NewGuid(),
        FirstName = name,
        LastName = "Tester",
        NationalId = "1234567890",
        MobileNumber = "12345678",
        Email = $"{name.Replace(" ", "-").ToLowerInvariant()}@test.local",
        DateOfBirth = new DateTime(1990, 1, 1),
        AreaId = Guid.NewGuid(),
        GovernorateId = Guid.NewGuid()
    };

    private static Subscription NewSubscription(Guid subscriberId, DateTime createdOn) => new()
    {
        Id = Guid.NewGuid(),
        SubscriberId = subscriberId,
        StartDate = createdOn.Date,
        EndDate = createdOn.Date.AddDays(30),
        CreatedOn = createdOn
    };

    private static Rental NewRental(Guid subscriberId, DateTime fineAppliedOn, decimal fine) => new()
    {
        Id = Guid.NewGuid(),
        SubscriberId = subscriberId,
        StartDate = fineAppliedOn.AddDays(-10),
        TotalFine = fine,
        FineAppliedOn = fineAppliedOn
    };
}
