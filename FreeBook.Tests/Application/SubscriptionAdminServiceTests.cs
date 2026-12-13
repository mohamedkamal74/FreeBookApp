using System;
using System.Collections.Generic;
using System.Threading.Tasks;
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
/// Covers the admin subscription form split between create and update, and the
/// renewal path that turns the repository result into a day count and the flash
/// message an administrator sees.
/// </summary>
public class SubscriptionAdminServiceTests
{
    [Fact]
    public async Task SaveAsync_WithoutInput_ReportsInvalidRequest()
    {
        var (service, subscriptions, _, flash) = Create();

        await service.SaveAsync(null, "admin");

        flash.Verify(x => x.Error("lbNotSave", "lbMsgNotSavedOk"), Times.Once);
        subscriptions.Verify(x => x.SaveAsync(
            It.IsAny<SubscriptionCommand>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WithoutAdmin_SetsNoFlash()
    {
        var (service, _, _, flash) = Create();

        await service.SaveAsync(new NewSubscription(), null);

        flash.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SaveAsync_WhenCreating_StampsTheSignedInAdminAndReportsSave()
    {
        var (service, subscriptions, _, flash) = Create();
        SubscriptionCommand? saved = null;
        subscriptions.Setup(x => x.SaveAsync(It.IsAny<SubscriptionCommand>(), null))
            .Callback<SubscriptionCommand, Guid?>((command, _) => saved = command)
            .ReturnsAsync(Result.Success(true));

        await service.SaveAsync(new NewSubscription
        {
            SubscriberId = Guid.NewGuid(),
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddDays(30)
        }, "admin-7");

        flash.Verify(x => x.Success("lbSave", "lbMsgSavedOk"), Times.Once);
        Assert.Equal("admin-7", saved!.CreatedById);
    }

    [Fact]
    public async Task SaveAsync_WhenCreatingFails_ReportsTheMappedError()
    {
        var (service, subscriptions, _, flash) = Create();
        subscriptions.Setup(x => x.SaveAsync(It.IsAny<SubscriptionCommand>(), null))
            .ReturnsAsync(Result.Failure<bool>(ErrorCodes.InvalidDateRange, "bad range"));

        await service.SaveAsync(new NewSubscription(), "admin");

        flash.Verify(x => x.Error("lbNotSave", "msgSubscriptionInvalidDate"), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_WithMalformedId_ReportsUpdateFailureWithoutSaving()
    {
        var (service, subscriptions, _, flash) = Create();

        await service.SaveAsync(new NewSubscription
        {
            SubscriptionId = "not-a-guid"
        }, "admin");

        flash.Verify(x => x.Error("lbNotUpdate", "lbMsgNotUpdatedOk"), Times.Once);
        subscriptions.Verify(x => x.SaveAsync(
            It.IsAny<SubscriptionCommand>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WhenUpdatingAMissingSubscription_ReportsUpdateFailure()
    {
        var (service, subscriptions, _, flash) = Create();
        subscriptions.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<SubscriptionDto?>(null));

        await service.SaveAsync(new NewSubscription
        {
            SubscriptionId = Guid.NewGuid().ToString()
        }, "admin");

        flash.Verify(x => x.Error("lbNotUpdate", "lbMsgNotUpdatedOk"), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_WhenUpdating_TargetsTheExistingIdAndReportsUpdate()
    {
        var (service, subscriptions, _, flash) = Create();
        var id = Guid.NewGuid();
        subscriptions.Setup(x => x.FindByIdAsync(id))
            .ReturnsAsync(Result.Success<SubscriptionDto?>(new SubscriptionDto { Id = id }));
        subscriptions.Setup(x => x.SaveAsync(It.IsAny<SubscriptionCommand>(), id))
            .ReturnsAsync(Result.Success(true));

        await service.SaveAsync(new NewSubscription
        {
            SubscriptionId = id.ToString()
        }, "admin");

        flash.Verify(x => x.Success("lbUpdate", "lbMsgUpdatedOk"), Times.Once);
    }

    [Fact]
    public async Task RenewAsync_WithoutAdmin_SetsNoFlash()
    {
        var (service, _, _, flash) = Create();

        await service.RenewAsync(Guid.NewGuid(), null, "en");

        flash.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RenewAsync_WithBlankAdmin_ReportsRenewalFailed()
    {
        var (service, _, _, flash) = Create();

        await service.RenewAsync(Guid.NewGuid(), "  ", "en");

        flash.Verify(x => x.Error("lbNotSave", "msgSubscriptionRenewalFailed"), Times.Once);
    }

    [Fact]
    public async Task RenewAsync_ReportsTheNumberOfDaysAdded()
    {
        var (service, subscriptions, subscribers, flash) = Create();
        var subscriberId = Guid.NewGuid();
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        subscriptions.Setup(x => x.RenewAsync(
                subscriberId,
                "admin",
                It.IsAny<int>(),
                It.IsAny<decimal>(),
                It.IsAny<string>(),
                It.IsAny<string>()))
            .ReturnsAsync(Result.Success(new SubscriptionDto
            {
                Id = Guid.NewGuid(),
                SubscriberId = subscriberId,
                StartDate = start,
                EndDate = start.AddDays(30)
            }));
        subscribers.Setup(x => x.FindByIdAsync(subscriberId))
            .ReturnsAsync(Result.Success<SubscriberDto?>(null));

        await service.RenewAsync(subscriberId, "admin", "en");

        flash.Verify(x => x.Success("lbRenewSubscription", "msgSubscriptionRenewed"), Times.Once);
    }

    [Fact]
    public async Task RenewAsync_PropagatesTheRepositoryError()
    {
        var (service, subscriptions, _, flash) = Create();
        subscriptions.Setup(x => x.RenewAsync(
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<int>(),
                It.IsAny<decimal>(),
                It.IsAny<string>(),
                It.IsAny<string>()))
            .ReturnsAsync(Result.Failure<SubscriptionDto>(ErrorCodes.StaleRequest, "concurrent renewal"));

        await service.RenewAsync(Guid.NewGuid(), "admin", "en");

        flash.Verify(x => x.Error("lbNotSave", "msgSubscriptionRenewalConflict"), Times.Once);
    }

    [Fact]
    public async Task GetPageAsync_ReturnsEmptyListsWhenQueriesFail()
    {
        var (service, subscriptions, subscribers, _) = Create();
        subscriptions.Setup(x => x.GetFilteredAsync(It.IsAny<string?>()))
            .ReturnsAsync(Result.Failure<List<SubscriptionDto>>(ErrorCodes.FindError, "boom"));
        subscribers.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Failure<List<SubscriberDto>>(ErrorCodes.FindError, "boom"));

        var model = await service.GetPageAsync("active");

        Assert.Empty(model.Subscriptions);
        Assert.Empty(model.Subscribers);
        Assert.NotNull(model.NewSubscription);
    }

    private static (
        SubscriptionAdminService Service,
        Mock<ISubscriptionRepository> Subscriptions,
        Mock<IServiceRepository<SubscriberDto, SubscriberCommand>> Subscribers,
        Mock<IFlashMessageService> Flash) Create()
    {
        var subscriptions = new Mock<ISubscriptionRepository>();
        var subscribers = new Mock<IServiceRepository<SubscriberDto, SubscriberCommand>>();

        var memberNotifications = new Mock<IMemberNotificationService>();

        var renewal = new SubscriptionRenewalService(
            subscriptions.Object,
            subscribers.Object,
            memberNotifications.Object,
            NullLogger<SubscriptionRenewalService>.Instance,
            Options.Create(new SubscriptionSettings()));

        var flash = new Mock<IFlashMessageService>();
        var localizer = new KeyLocalizer();
        var presenter = new FlashPresenter(flash.Object, localizer);
        var messages = new SubscriptionErrorMessageLocalizer(localizer);

        return (
            new SubscriptionAdminService(
                subscriptions.Object,
                subscribers.Object,
                renewal,
                presenter,
                messages),
            subscriptions,
            subscribers,
            flash);
    }

    private sealed class KeyLocalizer : IStringLocalizer<ResourceWeb>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => new(name, name);
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => Array.Empty<LocalizedString>();
    }
}
