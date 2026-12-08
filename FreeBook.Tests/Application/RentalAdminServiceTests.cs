using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Domin.Entity;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Moq;

namespace FreeBook.Tests;

/// <summary>
/// Covers the validation order and the error codes the admin rentals screen relies
/// on. The controller only reports these codes, so a silent change here changes the
/// message an administrator sees.
/// </summary>
public class RentalAdminServiceTests
{
    [Fact]
    public async Task CreateAsync_WithoutSubscriber_ReturnsSubscriberRequired()
    {
        var (service, rentals, _, subscribers, _) = Create();

        var result = await service.CreateAsync(new RentalViewModel());

        Assert.Equal(ErrorCodes.SubscriberRequired, result.Error?.Code);
        subscribers.Verify(x => x.FindByIdAsync(It.IsAny<Guid>()), Times.Never);
        rentals.Verify(x => x.CreateForAdminAsync(It.IsAny<RentalCommand>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_WithoutCopies_ReturnsRuleErrorBeforeLoadingAnything()
    {
        var (service, _, _, subscribers, copies) = Create();
        var model = new RentalViewModel
        {
            NewRental = new NewRental { SubscriberId = Guid.NewGuid() }
        };

        var result = await service.CreateAsync(model);

        Assert.Equal($"{ErrorCodes.RulePrefix}{RentalRuleError.NoCopiesSelected}", result.Error?.Code);
        subscribers.Verify(x => x.FindByIdAsync(It.IsAny<Guid>()), Times.Never);
        copies.Verify(x => x.GetAllAsync(), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_WithTooManyCopies_ReturnsTooManyCopies()
    {
        var (service, rentals, _, _, _) = Create();
        var copyIds = new Guid[(int)RentalsConfigurations.MaxAllowedCopies + 1];
        for (var index = 0; index < copyIds.Length; index++)
            copyIds[index] = Guid.NewGuid();

        var result = await service.CreateAsync(new RentalViewModel
        {
            NewRental = new NewRental { SubscriberId = Guid.NewGuid() },
            SelectedCopyIds = copyIds
        });

        Assert.Equal(ErrorCodes.TooManyCopies, result.Error?.Code);
        rentals.Verify(x => x.CreateForAdminAsync(It.IsAny<RentalCommand>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_WhenSubscriberIsMissing_ReturnsSubscriberUnavailable()
    {
        var (service, _, _, subscribers, _) = Create();
        subscribers.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<SubscriberDto?>(null));

        var result = await service.CreateAsync(new RentalViewModel
        {
            NewRental = new NewRental { SubscriberId = Guid.NewGuid() },
            SelectedCopyIds = new[] { Guid.NewGuid() }
        });

        Assert.Equal(ErrorCodes.SubscriberUnavailable, result.Error?.Code);
    }

    [Fact]
    public async Task CreateAsync_WhenCopyLoadFails_ReturnsCopiesLoadFailed()
    {
        var (service, _, _, subscribers, copies) = Create();
        subscribers.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<SubscriberDto?>(ActiveSubscriber()));
        copies.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Failure<List<BookCopyDto>>(ErrorCodes.FindError, "boom"));

        var result = await service.CreateAsync(new RentalViewModel
        {
            NewRental = new NewRental { SubscriberId = Guid.NewGuid() },
            SelectedCopyIds = new[] { Guid.NewGuid() }
        });

        Assert.Equal(ErrorCodes.CopiesLoadFailed, result.Error?.Code);
    }

    [Fact]
    public async Task CreateAsync_WhenRentalRuleRejects_ReturnsPrefixedRuleError()
    {
        var (service, rentals, _, subscribers, copies) = Create();
        var copy = new BookCopyDto { Id = Guid.NewGuid(), IsAvailableForRental = true };
        subscribers.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<SubscriberDto?>(new SubscriberDto
            {
                Id = Guid.NewGuid(),
                FirstName = "Expired",
                LastName = "Member"
            }));
        copies.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Success(new List<BookCopyDto> { copy }));

        var result = await service.CreateAsync(new RentalViewModel
        {
            NewRental = new NewRental { SubscriberId = Guid.NewGuid() },
            SelectedCopyIds = new[] { copy.Id }
        });

        Assert.Equal(
            $"{ErrorCodes.RulePrefix}{RentalRuleError.NoActiveSubscription}",
            result.Error?.Code);
        rentals.Verify(x => x.CreateForAdminAsync(It.IsAny<RentalCommand>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_WhenRepositoryFails_PropagatesTheError()
    {
        var (service, rentals, _, subscribers, copies) = Create();
        var copy = new BookCopyDto { Id = Guid.NewGuid(), IsAvailableForRental = true };
        subscribers.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<SubscriberDto?>(ActiveSubscriber()));
        copies.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Success(new List<BookCopyDto> { copy }));
        rentals.Setup(x => x.CreateForAdminAsync(It.IsAny<RentalCommand>()))
            .ReturnsAsync(Result.Failure<Guid>(ErrorCodes.BookUnavailable, "no longer available"));

        var result = await service.CreateAsync(new RentalViewModel
        {
            NewRental = new NewRental { SubscriberId = Guid.NewGuid() },
            SelectedCopyIds = new[] { copy.Id }
        });

        Assert.Equal(ErrorCodes.BookUnavailable, result.Error?.Code);
    }

    [Fact]
    public async Task CreateAsync_WhenEverythingIsValid_SavesTheCommand()
    {
        var (service, rentals, _, subscribers, copies) = Create();
        var copy = new BookCopyDto { Id = Guid.NewGuid(), IsAvailableForRental = true };
        RentalCommand? saved = null;
        subscribers.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<SubscriberDto?>(ActiveSubscriber()));
        copies.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Success(new List<BookCopyDto> { copy }));
        rentals.Setup(x => x.CreateForAdminAsync(It.IsAny<RentalCommand>()))
            .Callback<RentalCommand>(command => saved = command)
            .ReturnsAsync(Result.Success(Guid.NewGuid()));

        var result = await service.CreateAsync(new RentalViewModel
        {
            NewRental = new NewRental { SubscriberId = Guid.NewGuid() },
            SelectedCopyIds = new[] { copy.Id }
        });

        Assert.True(result.IsSuccess);
        Assert.NotNull(saved);
        Assert.Single(saved!.RentalCopies);
    }

    [Fact]
    public async Task ReturnAsync_WithoutIds_ReturnsInvalidCopy()
    {
        var (service, rentals, _, _, _) = Create();

        var result = await service.ReturnAsync(Guid.Empty, Guid.NewGuid());

        Assert.Equal(ErrorCodes.InvalidCopy, result.Error?.Code);
        rentals.Verify(x => x.ReturnCopyAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<DateTime?>()),
            Times.Never);
    }

    [Fact]
    public async Task ExtendAsync_SendsTheEndOfTheSelectedDayInUtc()
    {
        var (service, rentals, _, _, _) = Create();
        var rentalId = Guid.NewGuid();
        var copyId = Guid.NewGuid();
        DateTime? captured = null;
        rentals.Setup(x => x.ExtendCopyAsync(
                rentalId,
                copyId,
                It.IsAny<DateTime?>(),
                It.IsAny<string?>()))
            .Callback<Guid, Guid, DateTime?, string?>((_, _, end, _) => captured = end)
            .ReturnsAsync(Result.Success(true));

        var result = await service.ExtendAsync(rentalId, copyId, new DateTime(2026, 3, 4));

        Assert.True(result.IsSuccess);
        Assert.NotNull(captured);
        Assert.Equal(DateTimeKind.Utc, captured!.Value.Kind);
        Assert.Equal(new DateTime(2026, 3, 4), captured.Value.Date);
        Assert.Equal(TimeSpan.FromDays(1).Ticks - 1, captured.Value.TimeOfDay.Ticks);
    }

    [Fact]
    public async Task ApproveAsync_WithoutCopies_ReturnsRequestSelectCopy()
    {
        var (service, _, requests, _, _) = Create();

        var result = await service.ApproveAsync(Guid.NewGuid(), Array.Empty<Guid>(), "admin");

        Assert.Equal(ErrorCodes.RequestSelectCopy, result.Error?.Code);
        requests.Verify(x => x.ApproveAsync(
            It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<string?>()),
            Times.Never);
    }

    [Fact]
    public async Task RejectAsync_WithoutRequest_ReturnsNotFound()
    {
        var (service, _, requests, _, _) = Create();

        var result = await service.RejectAsync(Guid.Empty, "admin", "reason");

        Assert.Equal(ErrorCodes.NotFound, result.Error?.Code);
        requests.Verify(x => x.RejectAsync(
            It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string?>()),
            Times.Never);
    }

    [Fact]
    public async Task GetPageAsync_ReturnsEmptyListsWhenEveryQueryFails()
    {
        var (service, rentals, requests, subscribers, copies) = Create();
        rentals.Setup(x => x.GetFilteredAsync(It.IsAny<string?>()))
            .ReturnsAsync(Result.Failure<List<RentalDto>>(ErrorCodes.FindError, "boom"));
        subscribers.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Failure<List<SubscriberDto>>(ErrorCodes.FindError, "boom"));
        copies.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Failure<List<BookCopyDto>>(ErrorCodes.FindError, "boom"));
        requests.Setup(x => x.GetPendingAsync())
            .ReturnsAsync(Result.Failure<List<RentalRequestDto>>(ErrorCodes.FindError, "boom"));

        var model = await service.GetPageAsync("expired");

        Assert.Empty(model.Rentals);
        Assert.Empty(model.Subscribers);
        Assert.Empty(model.AvailableCopies);
        Assert.Empty(model.PendingRequests);
        Assert.NotNull(model.NewRental);
    }

    private static SubscriberDto ActiveSubscriber() => new()
    {
        Id = Guid.NewGuid(),
        FirstName = "Active",
        LastName = "Member",
        Subscriptions = new List<SubscriptionDto>
        {
            new()
            {
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(1)
            }
        }
    };

    private static (
        RentalAdminService Service,
        Mock<IRentalRepository> Rentals,
        Mock<IRentalRequestRepository> Requests,
        Mock<IServiceRepository<SubscriberDto, SubscriberCommand>> Subscribers,
        Mock<IServiceRepository<BookCopyDto, BookCopyCommand>> Copies) Create()
    {
        var rentals = new Mock<IRentalRepository>();
        var requests = new Mock<IRentalRequestRepository>();
        var subscribers = new Mock<IServiceRepository<SubscriberDto, SubscriberCommand>>();
        var copies = new Mock<IServiceRepository<BookCopyDto, BookCopyCommand>>();

        return (
            new RentalAdminService(rentals.Object, requests.Object, subscribers.Object, copies.Object),
            rentals,
            requests,
            subscribers,
            copies);
    }
}
