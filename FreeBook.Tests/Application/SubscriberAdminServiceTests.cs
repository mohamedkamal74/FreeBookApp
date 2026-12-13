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
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace FreeBook.Tests;

/// <summary>
/// Covers the subscriber screen rules that are not about persistence: the Identity
/// link must be an eligible member, update targets the stored id, the flash wording
/// follows the create/update split, and the blacklist toggle flips the current value
/// instead of trusting the posted form.
/// </summary>
public class SubscriberAdminServiceTests
{
    [Fact]
    public async Task SaveAsync_WhenLinkedUserIsNotEligible_ReportsInvalidUserBeforeSaving()
    {
        var (service, subscribers, users, flash) = Create();
        users.Setup(x => x.GetUsersInRoleAsync("User"))
            .ReturnsAsync(new List<ApplicationUser>());

        await service.SaveAsync(new NewSubscriber
        {
            FirstName = "Test",
            LastName = "Member",
            ApplicationUserId = "someone-else"
        });

        flash.Verify(x => x.Error("lbNotSave", "msgSubscriberUserInvalid"), Times.Once);
        subscribers.Verify(x => x.SaveAsync(
            It.IsAny<SubscriberCommand>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WithEligibleUser_CreatesAndReportsSave()
    {
        var (service, subscribers, users, flash) = Create();
        users.Setup(x => x.GetUsersInRoleAsync("User"))
            .ReturnsAsync(new List<ApplicationUser> { new() { Id = "member-1" } });
        subscribers.Setup(x => x.SaveAsync(It.IsAny<SubscriberCommand>(), It.IsAny<Guid?>()))
            .ReturnsAsync(Result.Success(true));

        await service.SaveAsync(new NewSubscriber
        {
            FirstName = "Test",
            LastName = "Member",
            ApplicationUserId = "member-1"
        });

        flash.Verify(x => x.Success("lbSave", "lbMsgSavedOk"), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_WithMalformedId_ReportsInvalidRequestWithoutSaving()
    {
        var (service, subscribers, _, flash) = Create();

        await service.SaveAsync(new NewSubscriber
        {
            SubscriberId = "not-a-guid"
        });

        flash.Verify(x => x.Error("lbNotUpdate", "lbMsgNotUpdatedOk"), Times.Once);
        subscribers.Verify(x => x.SaveAsync(
            It.IsAny<SubscriberCommand>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WhenUpdatingAMissingSubscriber_ReportsNotFound()
    {
        var (service, subscribers, _, flash) = Create();
        subscribers.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<SubscriberDto?>(null));

        await service.SaveAsync(new NewSubscriber
        {
            SubscriberId = Guid.NewGuid().ToString()
        });

        flash.Verify(x => x.Error("lbNotUpdate", "lbMsgNotUpdatedOk"), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_WhenUpdating_TargetsTheStoredIdAndReportsUpdate()
    {
        var (service, subscribers, _, flash) = Create();
        var id = Guid.NewGuid();
        subscribers.Setup(x => x.FindByIdAsync(id))
            .ReturnsAsync(Result.Success<SubscriberDto?>(new SubscriberDto { Id = id }));
        subscribers.Setup(x => x.SaveAsync(It.IsAny<SubscriberCommand>(), id))
            .ReturnsAsync(Result.Success(true));

        await service.SaveAsync(new NewSubscriber
        {
            SubscriberId = id.ToString()
        });

        flash.Verify(x => x.Success("lbUpdate", "lbMsgUpdatedOk"), Times.Once);
    }

    [Fact]
    public async Task ToggleBlacklistAsync_FlipsTheStoredValue()
    {
        var (service, subscribers, _, _) = Create();
        var id = Guid.NewGuid();
        SubscriberCommand? saved = null;
        subscribers.Setup(x => x.FindByIdAsync(id))
            .ReturnsAsync(Result.Success<SubscriberDto?>(new SubscriberDto
            {
                Id = id,
                FirstName = "Blocked",
                LastName = "Member",
                IsBlackListed = false
            }));
        subscribers.Setup(x => x.SaveAsync(It.IsAny<SubscriberCommand>(), id))
            .Callback<SubscriberCommand, Guid?>((command, _) => saved = command)
            .ReturnsAsync(Result.Success(true));

        var result = await service.ToggleBlacklistAsync(id);

        Assert.True(result.IsSuccess);
        Assert.True(saved!.IsBlackListed);
    }

    [Fact]
    public async Task ToggleBlacklistAsync_WhenMissing_ReturnsNotFound()
    {
        var (service, subscribers, _, _) = Create();
        subscribers.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<SubscriberDto?>(null));

        var result = await service.ToggleBlacklistAsync(Guid.NewGuid());

        Assert.Equal(ErrorCodes.NotFound, result.Error?.Code);
    }

    [Fact]
    public async Task PopulateAsync_KeepsTheBoundFormValues()
    {
        var (service, subscribers, users, _) = Create();
        subscribers.Setup(x => x.GetFilteredAsync(It.IsAny<string?>()))
            .ReturnsAsync(Result.Success(new List<SubscriberDto>()));
        users.Setup(x => x.GetUsersInRoleAsync("User"))
            .ReturnsAsync(new List<ApplicationUser> { new() { Id = "member-1", Name = "Member One" } });
        var model = new SubscriberViewModel
        {
            NewSubscriber = new NewSubscriber { FirstName = "Typed", LastName = "ByUser" }
        };

        await service.PopulateAsync(model, "filter");

        Assert.Equal("Typed", model.NewSubscriber.FirstName);
        Assert.Equal("ByUser", model.NewSubscriber.LastName);
        Assert.Single(model.ApplicationUsers);
    }

    [Fact]
    public async Task PopulateAsync_ReturnsEmptyListsWhenRepositoriesFail()
    {
        var (service, subscribers, users, _) = Create();
        subscribers.Setup(x => x.GetFilteredAsync(It.IsAny<string?>()))
            .ReturnsAsync(Result.Failure<List<SubscriberDto>>(ErrorCodes.FindError, "boom"));
        users.Setup(x => x.GetUsersInRoleAsync("User"))
            .ReturnsAsync(new List<ApplicationUser>());

        var model = new SubscriberViewModel();
        await service.PopulateAsync(model);

        Assert.Empty(model.Subscribers);
        Assert.Empty(model.Areas);
        Assert.Empty(model.Governorates);
    }

    private static (
        SubscriberAdminService Service,
        Mock<ISubscriberRepository> Subscribers,
        Mock<UserManager<ApplicationUser>> Users,
        Mock<IFlashMessageService> Flash) Create()
    {
        var subscribers = new Mock<ISubscriberRepository>();
        var areas = new Mock<IServiceRepository<AreaDto, AreaCommand>>();
        var governorates = new Mock<IServiceRepository<GovernorateDto, GovernorateCommand>>();
        var users = new Mock<UserManager<ApplicationUser>>(
            Mock.Of<IUserStore<ApplicationUser>>(),
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!);

        var memberNotifications = new Mock<IMemberNotificationService>();

        subscribers.Setup(x => x.FindByEmailAsync(It.IsAny<string>()))
            .ReturnsAsync(Result.Success<SubscriberDto?>(null));
        memberNotifications.Setup(x => x.WelcomeAsync(It.IsAny<SubscriberDto>()))
            .Returns(Task.CompletedTask);

        areas.Setup(x => x.GetAllAsync()).ReturnsAsync(Result.Success(new List<AreaDto>()));
        governorates.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Success(new List<GovernorateDto>()));

        var flash = new Mock<IFlashMessageService>();
        var localizer = new KeyLocalizer();
        var presenter = new FlashPresenter(flash.Object, localizer);
        var messages = new SubscriberErrorMessageLocalizer(localizer);

        return (
            new SubscriberAdminService(
                subscribers.Object,
                areas.Object,
                governorates.Object,
                users.Object,
                memberNotifications.Object,
                presenter,
                messages),
            subscribers,
            users,
            flash);
    }

    private sealed class KeyLocalizer : IStringLocalizer<ResourceWeb>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => new(name, name);
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => Array.Empty<LocalizedString>();
    }
}
