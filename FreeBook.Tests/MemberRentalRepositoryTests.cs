using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Data;
using Infrastructure.IRepository.ServiceRepository;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;

namespace FreeBook.Tests;

public class MemberRentalRepositoryTests
{
    [Fact]
    public async Task GetByApplicationUserIdAsync_ReturnsOnlyRentalsOwnedByUser()
    {
        using var context = CreateContext();
        var first = await SeedAsync(context);
        var second = await SeedAsync(context);
        var repository = CreateRepository(context);

        var result = await repository.GetByApplicationUserIdAsync(first.UserId);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var rental = Assert.Single(result.Value!);
        Assert.Equal(first.RentalId, rental.Id);
        Assert.Equal(first.BookTitle, rental.RentalCopies.Single().BookCopy?.Book?.Name);
        Assert.DoesNotContain(second.RentalId, result.Value!.Select(x => x.Id));
    }

    [Fact]
    public async Task ReturnCopyForUserAsync_RequiresOwnerAndMarksCopyAvailable()
    {
        using var context = CreateContext();
        var seed = await SeedAsync(context);
        var repository = CreateRepository(context);

        var wrongOwner = await repository.ReturnCopyForUserAsync(seed.RentalId, seed.CopyId, $"other-{seed.UserId}");
        Assert.False(wrongOwner.IsSuccess);
        Assert.Equal("NOT_FOUND", wrongOwner.Error?.Code);

        var returned = await repository.ReturnCopyForUserAsync(seed.RentalId, seed.CopyId, seed.UserId);
        Assert.True(returned.IsSuccess, returned.Error?.Message);

        var rentalCopy = await context.RentalCopies.SingleAsync(x => x.BookCopyId == seed.CopyId);
        Assert.NotNull(rentalCopy.ReturnDate);
        Assert.True((await context.BookCopies.SingleAsync(x => x.Id == seed.CopyId)).IsAvailableForRental);

        var again = await repository.ReturnCopyForUserAsync(seed.RentalId, seed.CopyId, seed.UserId);
        Assert.False(again.IsSuccess);
        Assert.Equal("ALREADY_RETURNED", again.Error?.Code);
    }

    [Fact]
    public async Task ExtendCopyForUserAsync_CapsAtMaximumAndRejectsReturnedCopies()
    {
        using var context = CreateContext();
        var seed = await SeedAsync(context);
        var repository = CreateRepository(context);

        var extended = await repository.ExtendCopyForUserAsync(
            seed.RentalId,
            seed.CopyId,
            seed.UserId,
            seed.RentalDate.AddDays(30));

        Assert.True(extended.IsSuccess, extended.Error?.Message);
        var rentalCopy = await context.RentalCopies.SingleAsync(x => x.BookCopyId == seed.CopyId);
        Assert.Equal(seed.RentalDate.AddDays((int)RentalsConfigurations.MaxRentalDuration), rentalCopy.EndDate);
        Assert.NotNull(rentalCopy.ExtendedOn);

        Assert.True((await repository.ReturnCopyForUserAsync(seed.RentalId, seed.CopyId, seed.UserId)).IsSuccess);
        var afterReturn = await repository.ExtendCopyForUserAsync(seed.RentalId, seed.CopyId, seed.UserId);
        Assert.False(afterReturn.IsSuccess);
        Assert.Equal("ALREADY_RETURNED", afterReturn.Error?.Code);
    }

    [Fact]
    public async Task DeleteAsync_BlocksActiveCopies_AndDeletesFullyReturnedRentals()
    {
        using var context = CreateContext();
        var seed = await SeedAsync(context);
        var repository = CreateRepository(context);

        var blocked = await repository.DeleteAsync(seed.RentalId);
        Assert.False(blocked.IsSuccess);
        Assert.Equal("ACTIVE_COPIES", blocked.Error?.Code);
        Assert.NotNull(await context.Rentals.FindAsync(seed.RentalId));

        Assert.True((await repository.ReturnCopyAsync(
            seed.RentalId,
            seed.CopyId,
            seed.UserId)).IsSuccess);

        var deleted = await repository.DeleteAsync(seed.RentalId);
        Assert.True(deleted.IsSuccess, deleted.Error?.Message);
        Assert.Empty(await context.Rentals.ToListAsync());
    }

    [Fact]
    public async Task CreateForAdminAsync_CreatesRentalAndMarksCopiesUnavailable()
    {
        using var context = CreateContext();
        var seed = await SeedAsync(context);
        var repository = CreateRepository(context);
        var availableCopy = await context.BookCopies.SingleAsync(x => x.Id == seed.CopyId);
        availableCopy.IsAvailableForRental = true;
        await context.SaveChangesAsync();

        var result = await repository.CreateForAdminAsync(new RentalCommand
        {
            SubscriberId = seed.SubscriberId,
            RentalCopies = new List<RentalCopyCommand>
            {
                new()
                {
                    BookCopyId = seed.CopyId,
                    RentalDate = DateTime.UtcNow,
                    EndDate = DateTime.UtcNow.AddDays(7)
                }
            }
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.False((await context.BookCopies.SingleAsync(x => x.Id == seed.CopyId)).IsAvailableForRental);
        Assert.Equal(2, await context.RentalCopies.CountAsync());
    }

    [Fact]
    public async Task GetRentalsWithOutstandingFinesAsync_IncludesOpenAndLateReturned_ExcludesOnTimeAndPaid()
    {
        using var context = CreateContext();
        var seed = await SeedAsync(context);
        var repository = CreateRepository(context);

        Assert.Empty((await repository.GetRentalsWithOutstandingFinesAsync()).Value!);

        var rentalCopy = await context.RentalCopies.SingleAsync(x => x.BookCopyId == seed.CopyId);
        rentalCopy.EndDate = DateTime.UtcNow.AddDays(-3);
        await context.SaveChangesAsync();

        var overdue = await repository.GetRentalsWithOutstandingFinesAsync();
        var overdueRental = Assert.Single(overdue.Value!);
        Assert.Equal(seed.RentalId, overdueRental.Id);

        rentalCopy.ReturnDate = rentalCopy.EndDate.AddDays(2);
        await context.SaveChangesAsync();

        Assert.Single((await repository.GetRentalsWithOutstandingFinesAsync()).Value!);

        rentalCopy.ReturnDate = rentalCopy.EndDate.AddDays(-1);
        await context.SaveChangesAsync();

        Assert.Empty((await repository.GetRentalsWithOutstandingFinesAsync()).Value!);

        rentalCopy.ReturnDate = rentalCopy.EndDate.AddDays(2);
        var rental = await context.Rentals.SingleAsync(x => x.Id == seed.RentalId);
        rental.PenaltyPaid = true;
        await context.SaveChangesAsync();

        Assert.Empty((await repository.GetRentalsWithOutstandingFinesAsync()).Value!);
    }

    [Fact]
    public async Task PayPenaltyAsync_RequiresReturnedCopiesAndOutstandingFine()
    {
        using var context = CreateContext();
        var seed = await SeedAsync(context);
        var repository = CreateRepository(context);

        var blocked = await repository.PayPenaltyAsync(seed.RentalId);
        Assert.False(blocked.IsSuccess);
        Assert.Equal("ACTIVE_COPIES", blocked.Error?.Code);

        var returned = await repository.ReturnCopyForUserAsync(seed.RentalId, seed.CopyId, seed.UserId);
        Assert.True(returned.IsSuccess, returned.Error?.Message);

        var noFine = await repository.PayPenaltyAsync(seed.RentalId);
        Assert.False(noFine.IsSuccess);
        Assert.Equal("NO_PENALTY", noFine.Error?.Code);

        var rental = await context.Rentals.SingleAsync(x => x.Id == seed.RentalId);
        rental.TotalFine = 5m;
        await context.SaveChangesAsync();

        var paid = await repository.PayPenaltyAsync(seed.RentalId);
        Assert.True(paid.IsSuccess, paid.Error?.Message);
        var paidRental = await context.Rentals.SingleAsync(x => x.Id == seed.RentalId);
        Assert.True(paidRental.PenaltyPaid);
        Assert.NotNull(paidRental.PenaltyPaidOn);

        var paidAgain = await repository.PayPenaltyAsync(seed.RentalId);
        Assert.True(paidAgain.IsSuccess, paidAgain.Error?.Message);
    }

    [Fact]
    public async Task ExtendCopyAsync_RejectsOverdueCopies()
    {
        using var context = CreateContext();
        var seed = await SeedAsync(context);
        var repository = CreateRepository(context);

        var rentalCopy = await context.RentalCopies.SingleAsync(x => x.BookCopyId == seed.CopyId);
        rentalCopy.EndDate = DateTime.UtcNow.AddDays(-1);
        await context.SaveChangesAsync();

        var result = await repository.ExtendCopyForUserAsync(seed.RentalId, seed.CopyId, seed.UserId);

        Assert.False(result.IsSuccess);
        Assert.Equal("OVERDUE", result.Error?.Code);
    }

    [Fact]
    public async Task CreateForAdminAsync_EnforcesCopyLimitAcrossOpenRentals()
    {
        using var context = CreateContext();
        var seed = await SeedAsync(context);
        var repository = CreateRepository(context);

        var extraCopies = Enumerable.Range(2, 3).Select(serial => new BookCopy
        {
            Id = Guid.NewGuid(),
            BookId = seed.BookId,
            EditionNumber = 1,
            SerialNumber = serial,
            IsAvailableForRental = true
        }).ToList();
        context.BookCopies.AddRange(extraCopies);
        await context.SaveChangesAsync();

        var blocked = await repository.CreateForAdminAsync(
            BuildCommand(seed.SubscriberId, extraCopies.Select(x => x.Id)));

        Assert.False(blocked.IsSuccess);
        Assert.Equal("RULE_TooManyCopies", blocked.Error?.Code);
        Assert.Single(await context.Rentals.ToListAsync());

        var allowed = await repository.CreateForAdminAsync(
            BuildCommand(seed.SubscriberId, extraCopies.Take(2).Select(x => x.Id)));

        Assert.True(allowed.IsSuccess, allowed.Error?.Message);
        Assert.Equal(3, await context.RentalCopies.CountAsync(x => x.ReturnDate == null));
    }

    private static RentalCommand BuildCommand(Guid subscriberId, IEnumerable<Guid> copyIds)
    {
        var now = DateTime.UtcNow;
        return new RentalCommand
        {
            SubscriberId = subscriberId,
            RentalCopies = copyIds.Select(id => new RentalCopyCommand
            {
                BookCopyId = id,
                RentalDate = now,
                EndDate = now.AddDays(7)
            }).ToList()
        };
    }

    [Fact]
    public async Task ExtendCopyAsync_RejectsEndDateThatDoesNotExtend()
    {
        using var context = CreateContext();
        var seed = await SeedAsync(context);
        var repository = CreateRepository(context);
        var rentalCopy = await context.RentalCopies.SingleAsync(x => x.BookCopyId == seed.CopyId);

        var result = await repository.ExtendCopyForUserAsync(
            seed.RentalId,
            seed.CopyId,
            seed.UserId,
            rentalCopy.EndDate);

        Assert.False(result.IsSuccess);
        Assert.Equal("INVALID_END_DATE", result.Error?.Code);
        Assert.Equal(rentalCopy.EndDate,
            (await context.RentalCopies.SingleAsync(x => x.BookCopyId == seed.CopyId)).EndDate);
    }

    private static ServicesRental CreateRepository(FreeBookDbContext context) =>
        new(context, Mock.Of<ILogger<ServicesRental>>());

    private static FreeBookDbContext CreateContext() => new(new DbContextOptionsBuilder<FreeBookDbContext>()
        .UseInMemoryDatabase($"MemberRentalTests_{Guid.NewGuid():N}")
        .Options);

    private static async Task<SeedData> SeedAsync(FreeBookDbContext context)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var userId = $"member-rental-{suffix}";
        var now = DateTime.UtcNow;
        var rentalDate = now.AddDays(-2);
        var governorate = new Governorate { Id = Guid.NewGuid(), Name = $"Member Gov {suffix}" };
        var area = new Area
        {
            Id = Guid.NewGuid(),
            Name = $"Member Area {suffix}",
            GovernorateId = governorate.Id
        };
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = $"{userId}@test.local",
            Email = $"{userId}@test.local",
            ActiveUser = true,
            EmailConfirmed = true
        };
        var subscriber = new Subscriber
        {
            Id = Guid.NewGuid(),
            FirstName = "Member",
            LastName = suffix,
            DateOfBirth = now.AddYears(-30),
            NationalId = $"45{suffix}",
            MobileNumber = $"012{suffix}",
            Email = $"subscriber-{suffix}@test.local",
            GovernorateId = governorate.Id,
            AreaId = area.Id,
            ApplicationUserId = userId
        };
        var rentalsBook = new Book
        {
            Id = Guid.NewGuid(),
            Name = $"Member Book {suffix}",
            AuthorId = Guid.NewGuid(),
            CurrentState = (int)Helper.ECurrentState.Active,
            IsAvailableForRental = true
        };
        var copy = new BookCopy
        {
            Id = Guid.NewGuid(),
            BookId = rentalsBook.Id,
            EditionNumber = 1,
            SerialNumber = 1,
            IsAvailableForRental = false
        };
        var subscription = new Subscription
        {
            Id = Guid.NewGuid(),
            SubscriberId = subscriber.Id,
            StartDate = now.AddDays(-1),
            EndDate = now.AddDays(10)
        };
        var rental = new Rental
        {
            Id = Guid.NewGuid(),
            SubscriberId = subscriber.Id,
            StartDate = rentalDate,
            RentalCopies = new System.Collections.Generic.List<RentalCopy>
            {
                new()
                {
                    BookCopyId = copy.Id,
                    RentalDate = rentalDate,
                    EndDate = rentalDate.AddDays((int)RentalsConfigurations.RentalDuration)
                }
            }
        };

        context.AddRange(governorate, area, user, subscriber, subscription, rentalsBook, copy, rental);
        await context.SaveChangesAsync();

        return new SeedData(userId, subscriber.Id, rentalsBook.Id, rental.Id, copy.Id, rentalDate, rentalsBook.Name);
    }

    private sealed record SeedData(
        string UserId,
        Guid SubscriberId,
        Guid BookId,
        Guid RentalId,
        Guid CopyId,
        DateTime RentalDate,
        string BookTitle);
}
