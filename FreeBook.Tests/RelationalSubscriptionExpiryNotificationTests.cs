using Domin.Entity;
using Infrastructure.Data;
using Infrastructure.IRepository.ServiceRepository;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;

namespace FreeBook.Tests;

/// <summary>
/// Relational coverage for the expiry reminder unique index, which EF InMemory does
/// not enforce. Set BOOKIFY_TEST_SQL_CONNECTION to run against SQL Server.
/// </summary>
public sealed class RelationalSubscriptionExpiryNotificationTests
{
    private const string ConnectionStringVariable = "BOOKIFY_TEST_SQL_CONNECTION";

    [Fact]
    public async Task ConcurrentRecordForSameStage_LeavesOneRow()
    {
        var template = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        if (string.IsNullOrWhiteSpace(template))
            return;

        var connectionString = NewDatabase(template);
        await using var context = await CreateMigratedContextAsync(connectionString);
        try
        {
            var subscriptionId = await SeedSubscriptionAsync(context);

            await using var firstContext = Open(connectionString);
            await using var secondContext = Open(connectionString);

            var results = await Task.WhenAll(
                CreateRepository(firstContext).RecordAsync(subscriptionId, 3, "member@test.local", culture: "ar"),
                CreateRepository(secondContext).RecordAsync(subscriptionId, 3, "member@test.local", culture: "ar"));

            Assert.Contains(results, x => x.IsSuccess && x.Value);
            Assert.Contains(results, x => x.IsSuccess && !x.Value);

            await using var verify = Open(connectionString);
            var stored = await verify.SubscriptionExpiryNotifications.SingleAsync();
            Assert.Equal(subscriptionId, stored.SubscriptionId);
            Assert.Equal(3, stored.StageDays);
            Assert.Equal("Email", stored.Channel);
            Assert.Equal("ar", stored.Culture);

            var keys = await CreateRepository(verify).GetNotifiedKeysAsync();
            Assert.True(keys.IsSuccess, keys.Error?.Message);
            var key = Assert.Single(keys.Value!);
            Assert.Equal($"{subscriptionId}:3", key);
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
            InitialCatalog = $"BookifyExpiryTx_{Guid.NewGuid():N}"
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

    private static ServicesSubscriptionExpiryNotification CreateRepository(FreeBookDbContext context) =>
        new(context, Mock.Of<ILogger<ServicesSubscriptionExpiryNotification>>());

    private static async Task<Guid> SeedSubscriptionAsync(FreeBookDbContext context)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var now = DateTime.UtcNow;
        var governorateId = Guid.NewGuid();
        var areaId = Guid.NewGuid();
        var subscriberId = Guid.NewGuid();
        var subscriptionId = Guid.NewGuid();

        context.AddRange(
            new Governorate { Id = governorateId, Name = $"Expiry Gov {suffix}" },
            new Area { Id = areaId, Name = $"Expiry Area {suffix}", GovernorateId = governorateId },
            new Subscriber
            {
                Id = subscriberId,
                FirstName = "Expiry",
                LastName = suffix,
                DateOfBirth = now.AddYears(-30),
                NationalId = $"35{suffix}",
                MobileNumber = $"012{suffix}",
                Email = $"expiry-{suffix}@test.local",
                GovernorateId = governorateId,
                AreaId = areaId
            },
            new Subscription
            {
                Id = subscriptionId,
                SubscriberId = subscriberId,
                StartDate = now.AddDays(-1),
                EndDate = now.AddDays(3)
            });
        await context.SaveChangesAsync();

        return subscriptionId;
    }
}
