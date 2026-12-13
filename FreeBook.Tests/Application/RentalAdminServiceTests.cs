using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Domin.Entity;
using FreeBook.Resources;
using FreeBook.Services;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.Common.Configuration;
using Infrastructure.Common.Interfaces;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace FreeBook.Tests;

/// <summary>
/// Covers the validation order, the error-code mapping and the flash message the
/// admin rentals screen produces. The controller only redirects, so a silent
/// change here changes what an administrator sees after each action.
/// </summary>
public class RentalAdminServiceTests
{
    [Fact]
    public async Task CreateAsync_WithoutSubscriber_ReportsSubscriberRequired()
    {
        var (service, rentals, _, subscribers, _, flash) = Create();

        await service.CreateAsync(new RentalViewModel());

        flash.Verify(x => x.Error("lbNotSave", "msgRentalSelectSubscriber"), Times.Once);
        subscribers.Verify(x => x.FindByIdAsync(It.IsAny<Guid>()), Times.Never);
        rentals.Verify(x => x.CreateForAdminAsync(It.IsAny<RentalCommand>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_WithoutCopies_ReportsRuleErrorBeforeLoadingAnything()
    {
        var (service, _, _, subscribers, copies, flash) = Create();
        var model = new RentalViewModel
        {
            NewRental = new NewRental { SubscriberId = Guid.NewGuid() }
        };

        await service.CreateAsync(model);

        flash.Verify(x => x.Error("lbNotSave", "msgRentalSelectCopy"), Times.Once);
        subscribers.Verify(x => x.FindByIdAsync(It.IsAny<Guid>()), Times.Never);
        copies.Verify(x => x.GetAllAsync(), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_WithTooManyCopies_ReportsTooManyCopies()
    {
        var (service, rentals, _, _, _, flash) = Create();
        var copyIds = new Guid[(int)RentalsConfigurations.MaxAllowedCopies + 1];
        for (var index = 0; index < copyIds.Length; index++)
            copyIds[index] = Guid.NewGuid();

        await service.CreateAsync(new RentalViewModel
        {
            NewRental = new NewRental { SubscriberId = Guid.NewGuid() },
            SelectedCopyIds = copyIds
        });

        flash.Verify(x => x.Error("lbNotSave", "msgRentalMaxCopies"), Times.Once);
        rentals.Verify(x => x.CreateForAdminAsync(It.IsAny<RentalCommand>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_WhenSubscriberIsMissing_ReportsSubscriberUnavailable()
    {
        var (service, _, _, subscribers, _, flash) = Create();
        subscribers.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<SubscriberDto?>(null));

        await service.CreateAsync(new RentalViewModel
        {
            NewRental = new NewRental { SubscriberId = Guid.NewGuid() },
            SelectedCopyIds = new[] { Guid.NewGuid() }
        });

        flash.Verify(x => x.Error("lbNotSave", "msgRentalSubscriberUnavailable"), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WhenCopyLoadFails_ReportsCopiesLoadFailed()
    {
        var (service, _, _, subscribers, copies, flash) = Create();
        subscribers.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<SubscriberDto?>(ActiveSubscriber()));
        copies.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Failure<List<BookCopyDto>>(ErrorCodes.FindError, "boom"));

        await service.CreateAsync(new RentalViewModel
        {
            NewRental = new NewRental { SubscriberId = Guid.NewGuid() },
            SelectedCopyIds = new[] { Guid.NewGuid() }
        });

        flash.Verify(x => x.Error("lbNotSave", "msgRentalCopiesLoadFailed"), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WhenRentalRuleRejects_ReportsTheMappedRuleMessage()
    {
        var (service, rentals, _, subscribers, copies, flash) = Create();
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

        await service.CreateAsync(new RentalViewModel
        {
            NewRental = new NewRental { SubscriberId = Guid.NewGuid() },
            SelectedCopyIds = new[] { copy.Id }
        });

        flash.Verify(x => x.Error("lbNotSave", "msgRentalNoActiveSubscription"), Times.Once);
        rentals.Verify(x => x.CreateForAdminAsync(It.IsAny<RentalCommand>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_WhenRepositoryFails_ReportsTheRepositoryError()
    {
        var (service, rentals, _, subscribers, copies, flash) = Create();
        var copy = new BookCopyDto { Id = Guid.NewGuid(), IsAvailableForRental = true };
        subscribers.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<SubscriberDto?>(ActiveSubscriber()));
        copies.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Success(new List<BookCopyDto> { copy }));
        rentals.Setup(x => x.CreateForAdminAsync(It.IsAny<RentalCommand>()))
            .ReturnsAsync(Result.Failure<Guid>(ErrorCodes.BookUnavailable, "no longer available"));

        await service.CreateAsync(new RentalViewModel
        {
            NewRental = new NewRental { SubscriberId = Guid.NewGuid() },
            SelectedCopyIds = new[] { copy.Id }
        });

        flash.Verify(x => x.Error("lbNotSave", "msgRentalBookUnavailable"), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WhenEverythingIsValid_SavesTheCommandAndReportsSuccess()
    {
        var (service, rentals, _, subscribers, copies, flash) = Create();
        var copy = new BookCopyDto { Id = Guid.NewGuid(), IsAvailableForRental = true, Book = new BookDto { Name = "Test Book" }, EditionNumber = 1, SerialNumber = 1 };
        var returnedRentalId = Guid.NewGuid();
        RentalCommand? saved = null;
        subscribers.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<SubscriberDto?>(ActiveSubscriber()));
        copies.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Success(new List<BookCopyDto> { copy }));
        rentals.Setup(x => x.CreateForAdminAsync(It.IsAny<RentalCommand>()))
            .Callback<RentalCommand>(command => saved = command)
            .ReturnsAsync(Result.Success(returnedRentalId));
        // NotifyRentalAsync reloads the rental
        rentals.Setup(x => x.FindByIdAsync(returnedRentalId))
            .ReturnsAsync(Result.Success<RentalDto?>(new RentalDto
            {
                Id = returnedRentalId,
                SubscriberId = ActiveSubscriber().Id,
                RentalCopies = new List<RentalCopyDto>
                {
                    new() { BookCopyId = copy.Id, EndDate = DateTime.UtcNow.AddDays(7), BookCopy = copy }
                }
            }));

        await service.CreateAsync(new RentalViewModel
        {
            NewRental = new NewRental { SubscriberId = Guid.NewGuid() },
            SelectedCopyIds = new[] { copy.Id }
        });

        flash.Verify(x => x.Success("lbSave", "msgRentalCreated"), Times.Once);
        Assert.NotNull(saved);
        Assert.Single(saved!.RentalCopies);
    }

    [Fact]
    public async Task ReturnAsync_WithoutIds_ReportsInvalidCopy()
    {
        var (service, rentals, _, _, _, flash) = Create();

        await service.ReturnAsync(Guid.Empty, Guid.NewGuid());

        flash.Verify(x => x.Error("lbNotSave", "msgRentalInvalidCopy"), Times.Once);
        rentals.Verify(x => x.ReturnCopyAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<DateTime?>()),
            Times.Never);
    }

    [Fact]
    public async Task ExtendAsync_SendsTheEndOfTheSelectedDayInUtc()
    {
        var (service, rentals, _, subscribers, _, flash) = Create();
        var rentalId = Guid.NewGuid();
        var copyId = Guid.NewGuid();
        var subscriberId = Guid.NewGuid();
        DateTime? captured = null;
        rentals.Setup(x => x.ExtendCopyAsync(
                rentalId,
                copyId,
                It.IsAny<DateTime?>(),
                It.IsAny<string?>()))
            .Callback<Guid, Guid, DateTime?, string?>((_, _, end, _) => captured = end)
            .ReturnsAsync(Result.Success(true));
        // NotifyExtendedAsync reloads the rental
        rentals.Setup(x => x.FindByIdAsync(rentalId))
            .ReturnsAsync(Result.Success<RentalDto?>(new RentalDto
            {
                Id = rentalId,
                SubscriberId = subscriberId,
                RentalCopies = new List<RentalCopyDto>
                {
                    new() { BookCopyId = copyId, EndDate = new DateTime(2026, 3, 4, 23, 59, 59, DateTimeKind.Utc), BookCopy = new BookCopyDto { Book = new BookDto { Name = "Test Book" } } }
                }
            }));
        subscribers.Setup(x => x.FindByIdAsync(subscriberId))
            .ReturnsAsync(Result.Success<SubscriberDto?>(new SubscriberDto { Id = subscriberId, FirstName = "Test", LastName = "User", Email = "test@test.com" }));

        await service.ExtendAsync(rentalId, copyId, new DateTime(2026, 3, 4));

        flash.Verify(x => x.Success("lbSave", "msgRentalExtended"), Times.Once);
        Assert.NotNull(captured);
        Assert.Equal(DateTimeKind.Utc, captured!.Value.Kind);
        Assert.Equal(new DateTime(2026, 3, 4), captured.Value.Date);
        Assert.Equal(TimeSpan.FromDays(1).Ticks - 1, captured.Value.TimeOfDay.Ticks);
    }

    [Fact]
    public async Task ApproveAsync_WithoutCopies_ReportsRequestSelectCopy()
    {
        var (service, _, requests, _, _, flash) = Create();

        await service.ApproveAsync(Guid.NewGuid(), Array.Empty<Guid>(), "admin");

        flash.Verify(x => x.Error("lbNotSave", "msgRentalRequestSelectCopy"), Times.Once);
        requests.Verify(x => x.ApproveAsync(
            It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<string?>()),
            Times.Never);
    }

    [Fact]
    public async Task RejectAsync_WithoutRequest_ReportsRequestNotFound()
    {
        var (service, _, requests, _, _, flash) = Create();

        await service.RejectAsync(Guid.Empty, "admin", "reason");

        flash.Verify(x => x.Error("lbNotUpdate", "msgRentalRequestNotFound"), Times.Once);
        requests.Verify(x => x.RejectAsync(
            It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string?>()),
            Times.Never);
    }

    [Fact]
    public async Task DeleteAsync_ReportsTheStoredOutcome()
    {
        var (service, rentals, _, _, _, flash) = Create();
        rentals.Setup(x => x.DeleteAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success(true));

        await service.DeleteAsync(Guid.NewGuid());

        flash.Verify(x => x.Success("lbUpdate", "msgRentalDeleted"), Times.Once);
    }

    [Fact]
    public async Task GetPageAsync_ReturnsEmptyListsWhenEveryQueryFails()
    {
        var (service, rentals, requests, subscribers, copies, _) = Create();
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
        Mock<IServiceRepository<BookCopyDto, BookCopyCommand>> Copies,
        Mock<IFlashMessageService> Flash) Create()
    {
        var rentals = new Mock<IRentalRepository>();
        var requests = new Mock<IRentalRequestRepository>();
        var subscribers = new Mock<IServiceRepository<SubscriberDto, SubscriberCommand>>();
        var copies = new Mock<IServiceRepository<BookCopyDto, BookCopyCommand>>();
        var flash = new Mock<IFlashMessageService>();
        var localizer = new KeyLocalizer();
        var presenter = new FlashPresenter(flash.Object, localizer);
        var messages = new RentalErrorMessageLocalizer(localizer);

        var memberNotifications = new Mock<IMemberNotificationService>();

        return (
            new RentalAdminService(
                rentals.Object,
                requests.Object,
                subscribers.Object,
                copies.Object,
                memberNotifications.Object,
                presenter,
                messages),
            rentals,
            requests,
            subscribers,
            copies,
            flash);
    }

    private sealed class KeyLocalizer : IStringLocalizer<ResourceWeb>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => new(name, name);
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => Array.Empty<LocalizedString>();
    }
}
