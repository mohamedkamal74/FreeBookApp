using Domin.Entity;
using Infrastructure.Data;
using Infrastructure.IRepository.ServiceRepository;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;

namespace FreeBook.Tests;

/// <summary>
/// Relational coverage for the renewal guard that EF InMemory cannot enforce:
/// Subscriber.RowVersion makes a renewal from a stale snapshot fail with STALE_REQUEST
/// instead of writing a duplicate subscription. Set BOOKIFY_TEST_SQL_CONNECTION to run.
/// </summary>
public sealed class RelationalSubscriptionRenewalTests
{
    private const string ConnectionStringVariable = "BOOKIFY_TEST_SQL_CONNECTION";

    [Fact]
    public async Task Renewal_FromStaleSnapshot_IsRejectedWithoutPartialRows()
    {
        var template = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        if (string.IsNullOrWhiteSpace(template))
            return;

        var connectionString = NewDatabase(template);
        await using var context = await CreateMigratedContextAsync(connectionString);
        try
        {
            var seed = await SeedAsync(context);

            await using var staleContext = Open(connectionString);
            // A second request that already read the subscriber before the first renewal committed.
            await staleContext.Subscribers.FirstAsync(x => x.Id == seed.SubscriberId);

            await using var firstContext = Open(connectionString);
            var first = await CreateSubscriptions(firstContext)
                .RenewAsync(seed.SubscriberId, "admin-one", 30, 10m);
            Assert.True(first.IsSuccess, first.Error?.Message);

            var stale = await CreateSubscriptions(staleContext)
                .RenewAsync(seed.SubscriberId, "admin-two", 30, 10m);
            Assert.False(stale.IsSuccess);
            Assert.Equal("STALE_REQUEST", stale.Error?.Code);

            await using var verify = Open(connectionString);
            Assert.Equal(2, await verify.Subscriptions.CountAsync());
            Assert.Equal(1, await verify.PaymentIntents.CountAsync());
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Renewal_ExtendsFromLatestEndDateAndLinksPaymentIntent()
    {
        var template = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        if (string.IsNullOrWhiteSpace(template))
            return;

        var connectionString = NewDatabase(template);
        await using var context = await CreateMigratedContextAsync(connectionString);
        try
        {
            var seed = await SeedAsync(context);

            await using (var firstContext = Open(connectionString))
            {
                var first = await CreateSubscriptions(firstContext)
                    .RenewAsync(seed.SubscriberId, "admin-one", 30, 10m);
                Assert.True(first.IsSuccess, first.Error?.Message);
                Assert.Equal(seed.SubscriptionEndDate, first.Value!.StartDate);
                Assert.Equal(seed.SubscriptionEndDate.AddDays(30), first.Value.EndDate);
            }

            await using (var secondContext = Open(connectionString))
            {
                var second = await CreateSubscriptions(secondContext)
                    .RenewAsync(seed.SubscriberId, "admin-two", 15, 5m);
                Assert.True(second.IsSuccess, second.Error?.Message);
                Assert.Equal(seed.SubscriptionEndDate.AddDays(30), second.Value!.StartDate);
                Assert.Equal(seed.SubscriptionEndDate.AddDays(45), second.Value.EndDate);
            }

            await using var verify = Open(connectionString);

            var subscriptions = await verify.Subscriptions
                .Where(x => x.SubscriberId == seed.SubscriberId)
                .OrderBy(x => x.StartDate)
                .ToListAsync();
            Assert.Equal(3, subscriptions.Count);
            Assert.All(subscriptions.Skip(1), x => Assert.NotNull(x.RenewalPaymentIntentId));

            var paymentIntents = await verify.PaymentIntents
                .Where(x => x.SubscriberId == seed.SubscriberId)
                .ToListAsync();
            Assert.Equal(2, paymentIntents.Count);
            Assert.All(paymentIntents, x =>
            {
                Assert.Equal("Manual", x.Provider);
                Assert.Equal("Succeeded", x.Status);
            });
            Assert.Equal(
                subscriptions.Skip(1).Select(x => x.RenewalPaymentIntentId).OrderBy(x => x),
                paymentIntents.Select(x => (Guid?)x.Id).OrderBy(x => x));

            var subscriber = await verify.Subscribers.SingleAsync(x => x.Id == seed.SubscriberId);
            Assert.NotNull(subscriber.LastRenewalOn);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }

    private static string NewDatabase(string template)
    {
        var builder = new SqlConnectionStringBuilder(template)
        {
            InitialCatalog = $"BookifyRenewalTx_{Guid.NewGuid():N}"
        };
        return builder.ConnectionString;
    }

    private static FreeBookDbContext Open(string connectionString) =>
        new(new DbContextOptionsBuilder<FreeBookDbContext>()
            .UseSqlServer(connectionString)
            .Options);

    private static async Task<FreeBookDbContext> CreateMigratedContextAsync(string connectionString)
    {
        var context = Open(connectionString);
        await context.Database.MigrateAsync();
        return context;
    }

    private static ServicesSubscription CreateSubscriptions(FreeBookDbContext context) =>
        new(context, Mock.Of<ILogger<ServicesSubscription>>());

    private static async Task<RenewalSeed> SeedAsync(FreeBookDbContext context)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var now = DateTime.UtcNow;
        var governorateId = Guid.NewGuid();
        var areaId = Guid.NewGuid();
        var subscriberId = Guid.NewGuid();
        var subscriptionEndDate = now.AddDays(10);

        context.AddRange(
            new Governorate { Id = governorateId, Name = $"Renewal Gov {suffix}" },
            new Area { Id = areaId, Name = $"Renewal Area {suffix}", GovernorateId = governorateId },
            new Subscriber
            {
                Id = subscriberId,
                FirstName = "Renewal",
                LastName = suffix,
                DateOfBirth = now.AddYears(-30),
                NationalId = $"34{suffix}",
                MobileNumber = $"011{suffix}",
                Email = $"renewal-{suffix}@test.local",
                GovernorateId = governorateId,
                AreaId = areaId
            },
            new Subscription
            {
                Id = Guid.NewGuid(),
                SubscriberId = subscriberId,
                StartDate = now.AddDays(-1),
                EndDate = subscriptionEndDate
            });
        await context.SaveChangesAsync();

        return new RenewalSeed(subscriberId, subscriptionEndDate);
    }

    private sealed record RenewalSeed(Guid SubscriberId, DateTime SubscriptionEndDate);
}
