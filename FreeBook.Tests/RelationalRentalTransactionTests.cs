using Domin.Entity;
using Infrastructure.Data;
using Infrastructure.IRepository.ServiceRepository;
using Infrastructure.ViewModel;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;

namespace FreeBook.Tests;

/// <summary>
/// Relational coverage for the rental invariants that EF InMemory cannot enforce:
/// rowversion concurrency, filtered unique indexes and transaction rollback.
/// Set BOOKIFY_TEST_SQL_CONNECTION to run these tests against SQL Server.
/// </summary>
public sealed class RelationalRentalTransactionTests
{
    private const string ConnectionStringVariable = "BOOKIFY_TEST_SQL_CONNECTION";

    [Fact]
    public async Task ConcurrentApprovalOfSameRequest_CreatesOnlyOneRental()
    {
        var template = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        if (string.IsNullOrWhiteSpace(template))
            return;

        var connectionString = NewDatabase(template);
        await using var context = await CreateMigratedContextAsync(connectionString);
        try
        {
            var seed = await SeedAsync(context);
            var requests = CreateRequests(context);
            var requestId = (await requests.CreateForUserAsync(seed.FirstUserId, seed.BookId, seed.FirstCopyId)).Value;

            await using var firstContext = Open(connectionString);
            await using var secondContext = Open(connectionString);
            var results = await Task.WhenAll(
                CreateRequests(firstContext).ApproveAsync(requestId, new[] { seed.FirstCopyId }, "admin-one"),
                CreateRequests(secondContext).ApproveAsync(requestId, new[] { seed.FirstCopyId }, "admin-two"));

            Assert.Single(results, x => x.IsSuccess);
            var failed = Assert.Single(results, x => !x.IsSuccess);
            Assert.Contains(failed.Error?.Code, new[] { "STALE_REQUEST", "COPY_CHANGED", "INVALID_STATUS" });

            await using var verify = Open(connectionString);
            Assert.Equal(1, await verify.Rentals.CountAsync());
            Assert.Equal(
                RentalRequestStatus.Approved,
                await verify.RentalRequests.Select(x => x.Status).SingleAsync());
            Assert.False((await verify.BookCopies.SingleAsync(x => x.Id == seed.FirstCopyId)).IsAvailableForRental);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task ConcurrentApprovalOfSameCopy_OnlyOneRequestSucceeds()
    {
        var template = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        if (string.IsNullOrWhiteSpace(template))
            return;

        var connectionString = NewDatabase(template);
        await using var context = await CreateMigratedContextAsync(connectionString);
        try
        {
            var seed = await SeedAsync(context);
            var requests = CreateRequests(context);
            var firstRequestId = (await requests.CreateForUserAsync(seed.FirstUserId, seed.BookId, seed.FirstCopyId)).Value;
            var secondRequestId = (await requests.CreateForUserAsync(seed.SecondUserId, seed.BookId)).Value;

            await using var firstContext = Open(connectionString);
            await using var secondContext = Open(connectionString);
            var results = await Task.WhenAll(
                CreateRequests(firstContext).ApproveAsync(firstRequestId, new[] { seed.FirstCopyId }, "admin-one"),
                CreateRequests(secondContext).ApproveAsync(secondRequestId, new[] { seed.FirstCopyId }, "admin-two"));

            Assert.Single(results, x => x.IsSuccess);
            var failed = Assert.Single(results, x => !x.IsSuccess);
            Assert.Contains(failed.Error?.Code, new[] { "COPY_CHANGED", "STALE_REQUEST", "RULE_CopyUnavailable" });

            await using var verify = Open(connectionString);
            Assert.Equal(1, await verify.RentalCopies.CountAsync(x => x.BookCopyId == seed.FirstCopyId && x.ReturnDate == null));
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task ConcurrentPendingRequestsForSameBook_OnlyOneIsCreated()
    {
        var template = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        if (string.IsNullOrWhiteSpace(template))
            return;

        var connectionString = NewDatabase(template);
        await using var context = await CreateMigratedContextAsync(connectionString);
        try
        {
            var seed = await SeedAsync(context);

            await using var firstContext = Open(connectionString);
            await using var secondContext = Open(connectionString);
            var results = await Task.WhenAll(
                CreateRequests(firstContext).CreateForUserAsync(seed.FirstUserId, seed.BookId),
                CreateRequests(secondContext).CreateForUserAsync(seed.FirstUserId, seed.BookId));

            Assert.Single(results, x => x.IsSuccess);
            var failed = Assert.Single(results, x => !x.IsSuccess);
            Assert.Equal("DUPLICATE_PENDING", failed.Error?.Code);

            await using var verify = Open(connectionString);
            Assert.Equal(1, await verify.RentalRequests.CountAsync(x => x.Status == RentalRequestStatus.Pending));
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task DeleteAsync_BlocksActiveCopies_AndDeletesFullyReturnedRentals()
    {
        var template = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        if (string.IsNullOrWhiteSpace(template))
            return;

        var connectionString = NewDatabase(template);
        await using var context = await CreateMigratedContextAsync(connectionString);
        try
        {
            var seed = await SeedAsync(context);
            var rentals = CreateRentals(context);
            var requestId = (await CreateRequests(context)
                .CreateForUserAsync(seed.FirstUserId, seed.BookId, seed.FirstCopyId)).Value;
            var approved = await CreateRequests(context)
                .ApproveAsync(requestId, new[] { seed.FirstCopyId }, "admin");
            Assert.True(approved.IsSuccess, approved.Error?.Message);

            var blocked = await rentals.DeleteAsync(approved.Value!.Value);
            Assert.False(blocked.IsSuccess);
            Assert.Equal("ACTIVE_COPIES", blocked.Error?.Code);
            Assert.Equal(1, await context.Rentals.CountAsync());

            Assert.True((await rentals.ReturnCopyAsync(
                approved.Value.Value,
                seed.FirstCopyId)).IsSuccess);
            Assert.True((await rentals.DeleteAsync(approved.Value.Value)).IsSuccess);
            Assert.Empty(await context.Rentals.ToListAsync());
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task CreateForAdminAsync_UniqueViolationRollsBackCopyAvailability()
    {
        var template = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        if (string.IsNullOrWhiteSpace(template))
            return;

        var connectionString = NewDatabase(template);
        await using var context = await CreateMigratedContextAsync(connectionString);
        try
        {
            var seed = await SeedAsync(context);
            var now = DateTime.UtcNow;
            context.Rentals.Add(new Rental
            {
                Id = Guid.NewGuid(),
                SubscriberId = seed.FirstSubscriberId,
                StartDate = now,
                RentalCopies = new List<RentalCopy>
                {
                    new()
                    {
                        BookCopyId = seed.FirstCopyId,
                        RentalDate = now,
                        EndDate = now.AddDays(7)
                    }
                }
            });
            var copy = await context.BookCopies.SingleAsync(x => x.Id == seed.FirstCopyId);
            copy.IsAvailableForRental = true;
            await context.SaveChangesAsync();

            var result = await CreateRentals(context).CreateForAdminAsync(new RentalCommand
            {
                SubscriberId = seed.FirstSubscriberId,
                RentalCopies = new List<RentalCopyCommand>
                {
                    new()
                    {
                        BookCopyId = seed.FirstCopyId,
                        RentalDate = now,
                        EndDate = now.AddDays(7)
                    }
                }
            });

            Assert.False(result.IsSuccess);
            Assert.Equal("COPY_CHANGED", result.Error?.Code);

            await using var verify = Open(connectionString);
            Assert.Equal(1, await verify.RentalCopies.CountAsync(x => x.BookCopyId == seed.FirstCopyId));
            Assert.True((await verify.BookCopies.SingleAsync(x => x.Id == seed.FirstCopyId)).IsAvailableForRental);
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
            InitialCatalog = $"BookifyRentalTx_{Guid.NewGuid():N}"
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

    private static ServicesRentalRequest CreateRequests(FreeBookDbContext context) =>
        new(context, Mock.Of<ILogger<ServicesRentalRequest>>());

    private static ServicesRental CreateRentals(FreeBookDbContext context) =>
        new(context, Mock.Of<ILogger<ServicesRental>>());

    private static async Task<SeedData> SeedAsync(FreeBookDbContext context)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var now = DateTime.UtcNow;
        var authorId = Guid.NewGuid();
        var governorateId = Guid.NewGuid();
        var areaId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var firstCopyId = Guid.NewGuid();
        var secondCopyId = Guid.NewGuid();
        var firstUserId = $"tx-user-one-{suffix}";
        var secondUserId = $"tx-user-two-{suffix}";
        var firstSubscriberId = Guid.NewGuid();
        var secondSubscriberId = Guid.NewGuid();

        context.AddRange(
            new Author { Id = authorId, Name = $"Transaction Author {suffix}" },
            new Governorate { Id = governorateId, Name = $"Transaction Gov {suffix}" },
            new Area { Id = areaId, Name = $"Transaction Area {suffix}", GovernorateId = governorateId },
            new Book
            {
                Id = bookId,
                Name = $"Transaction Book {suffix}",
                AuthorId = authorId,
                IsAvailableForRental = true,
                CurrentState = (int)Helper.ECurrentState.Active
            },
            new BookCopy
            {
                Id = firstCopyId,
                BookId = bookId,
                EditionNumber = 1,
                SerialNumber = 1,
                IsAvailableForRental = true
            },
            new BookCopy
            {
                Id = secondCopyId,
                BookId = bookId,
                EditionNumber = 1,
                SerialNumber = 2,
                IsAvailableForRental = true
            },
            CreateUser(firstUserId),
            CreateUser(secondUserId),
            CreateSubscriber(firstSubscriberId, firstUserId, governorateId, areaId, "11111111", $"91{suffix}"),
            CreateSubscriber(secondSubscriberId, secondUserId, governorateId, areaId, "22222222", $"92{suffix}"));

        context.AddRange(
            new Subscription
            {
                Id = Guid.NewGuid(),
                SubscriberId = firstSubscriberId,
                StartDate = now.AddDays(-1),
                EndDate = now.AddDays(10)
            },
            new Subscription
            {
                Id = Guid.NewGuid(),
                SubscriberId = secondSubscriberId,
                StartDate = now.AddDays(-1),
                EndDate = now.AddDays(10)
            });
        await context.SaveChangesAsync();

        return new SeedData(
            firstUserId,
            secondUserId,
            firstSubscriberId,
            bookId,
            firstCopyId,
            secondCopyId);
    }

    private static ApplicationUser CreateUser(string id) => new()
    {
        Id = id,
        UserName = $"{id}@test.local",
        NormalizedUserName = $"{id}@test.local".ToUpperInvariant(),
        Email = $"{id}@test.local",
        NormalizedEmail = $"{id}@test.local".ToUpperInvariant(),
        EmailConfirmed = true,
        ActiveUser = true
    };

    private static Subscriber CreateSubscriber(
        Guid id,
        string userId,
        Guid governorateId,
        Guid areaId,
        string mobile,
        string nationalIdSuffix) => new()
        {
            Id = id,
            FirstName = "Transaction",
            LastName = "Member",
            DateOfBirth = DateTime.UtcNow.AddYears(-30),
            NationalId = nationalIdSuffix,
            MobileNumber = mobile,
            Email = $"subscriber-{userId}@test.local",
            GovernorateId = governorateId,
            AreaId = areaId,
            ApplicationUserId = userId
        };

    private sealed record SeedData(
        string FirstUserId,
        string SecondUserId,
        Guid FirstSubscriberId,
        Guid BookId,
        Guid FirstCopyId,
        Guid SecondCopyId);
}
