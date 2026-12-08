using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FreeBook.Services;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.Common.Configuration;
using Infrastructure.Common.Interfaces;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace FreeBook.Tests;

/// <summary>
/// Covers the member portal orchestration: request ownership is enforced by the
/// repositories, so these tests focus on input validation, the date format the
/// extend form posts, and the membership-link checks that happen before any write.
/// </summary>
public class MemberPortalServiceTests
{
    private const string UserId = "member-1";

    [Fact]
    public async Task RequestBookAsync_WithoutBook_ReturnsBookNotFound()
    {
        var (service, requests, _, _, _, _) = Create();

        var result = await service.RequestBookAsync(UserId, new MemberOrderCommand());

        Assert.Equal(ErrorCodes.BookNotFound, result.Error?.Code);
        requests.Verify(x => x.CreateForUserAsync(
            It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task CancelRequestAsync_WithoutRequest_ReturnsInvalidRequest()
    {
        var (service, requests, _, _, _, _) = Create();

        var result = await service.CancelRequestAsync(UserId, new MemberRequestAction());

        Assert.Equal(ErrorCodes.InvalidRequest, result.Error?.Code);
        requests.Verify(x => x.CancelAsync(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ExtendCopyAsync_WithMalformedDate_ReturnsInvalidDateFormat()
    {
        var (service, _, rentals, _, _, _) = Create();

        var result = await service.ExtendCopyAsync(UserId, new MemberRentalAction
        {
            RentalId = Guid.NewGuid(),
            BookCopyId = Guid.NewGuid(),
            NewEndDate = "04/03/2026"
        });

        Assert.Equal(ErrorCodes.InvalidDateFormat, result.Error?.Code);
        rentals.Verify(x => x.ExtendCopyForUserAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<DateTime?>()),
            Times.Never);
    }

    [Fact]
    public async Task ExtendCopyAsync_WithValidDate_SendsTheEndOfThatDayInUtc()
    {
        var (service, _, rentals, _, _, _) = Create();
        DateTime? captured = null;
        rentals.Setup(x => x.ExtendCopyForUserAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), UserId, It.IsAny<DateTime?>()))
            .Callback<Guid, Guid, string, DateTime?>((_, _, _, end) => captured = end)
            .ReturnsAsync(Result.Success(true));

        var result = await service.ExtendCopyAsync(UserId, new MemberRentalAction
        {
            RentalId = Guid.NewGuid(),
            BookCopyId = Guid.NewGuid(),
            NewEndDate = "2026-03-04"
        });

        Assert.True(result.IsSuccess);
        Assert.NotNull(captured);
        Assert.Equal(DateTimeKind.Utc, captured!.Value.Kind);
        Assert.Equal(new DateTime(2026, 3, 4), captured.Value.Date);
        Assert.Equal(TimeSpan.FromDays(1).Ticks - 1, captured.Value.TimeOfDay.Ticks);
    }

    [Fact]
    public async Task ExtendCopyAsync_WithoutDate_LeavesTheDefaultWindowToTheRepository()
    {
        var (service, _, rentals, _, _, _) = Create();
        DateTime? captured = DateTime.UnixEpoch;
        rentals.Setup(x => x.ExtendCopyForUserAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), UserId, It.IsAny<DateTime?>()))
            .Callback<Guid, Guid, string, DateTime?>((_, _, _, end) => captured = end)
            .ReturnsAsync(Result.Success(true));

        var result = await service.ExtendCopyAsync(UserId, new MemberRentalAction
        {
            RentalId = Guid.NewGuid(),
            BookCopyId = Guid.NewGuid(),
            NewEndDate = "  "
        });

        Assert.True(result.IsSuccess);
        Assert.Null(captured);
    }

    [Fact]
    public async Task GetSubscriptionsAsync_WhenUserIsNotLinked_ReturnsSubscriberNotLinked()
    {
        var (service, _, _, subscribers, _, _) = Create();
        subscribers.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Success(new List<SubscriberDto>()));

        var result = await service.GetSubscriptionsAsync(UserId);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.SubscriberNotLinked, result.Error?.Code);
    }

    [Fact]
    public async Task GetSubscriptionsAsync_WhenLinked_ReturnsHistoryAndConfiguredPeriod()
    {
        var (service, _, _, subscribers, subscriptions, _) = Create(renewalPeriodDays: 45);
        var subscriber = LinkedSubscriber();
        subscribers.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Success(new List<SubscriberDto> { subscriber }));
        subscriptions.Setup(x => x.GetBySubscriberAsync(subscriber.Id))
            .ReturnsAsync(Result.Success(new List<SubscriptionDto>
            {
                new() { Id = Guid.NewGuid(), SubscriberId = subscriber.Id }
            }));

        var result = await service.GetSubscriptionsAsync(UserId);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Single(result.Value!.Subscriptions);
        Assert.Equal(subscriber.Id, result.Value.Subscriber!.Id);
        Assert.Equal(45, result.Value.RenewalPeriodDays);
    }

    [Fact]
    public async Task GetSubscriptionsAsync_FallsBackToThirtyDaysWhenTheSettingIsUnset()
    {
        var (service, _, _, subscribers, subscriptions, _) = Create(renewalPeriodDays: 0);
        var subscriber = LinkedSubscriber();
        subscribers.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Success(new List<SubscriberDto> { subscriber }));
        subscriptions.Setup(x => x.GetBySubscriberAsync(subscriber.Id))
            .ReturnsAsync(Result.Success(new List<SubscriptionDto>()));

        var result = await service.GetSubscriptionsAsync(UserId);

        Assert.Equal(30, result.Value!.RenewalPeriodDays);
    }

    [Fact]
    public async Task RenewAsync_WhenUserIsNotLinked_ReturnsSubscriberNotLinked()
    {
        var (service, _, _, subscribers, _, _) = Create();
        subscribers.Setup(x => x.GetAllAsync())
            .ReturnsAsync(Result.Failure<List<SubscriberDto>>(ErrorCodes.FindError, "boom"));

        var result = await service.RenewAsync(UserId, "en");

        Assert.Equal(ErrorCodes.SubscriberNotLinked, result.Error?.Code);
    }

    [Fact]
    public async Task GetOrdersAsync_ReturnsEmptyListsWhenQueriesFail()
    {
        var (service, requests, _, _, _, publicHome) = Create();
        publicHome.Setup(x => x.GetAvailableBooksAsync(24))
            .ReturnsAsync(Result.Failure<List<AvailableBookCardDto>>(ErrorCodes.NotFound, "boom"));
        requests.Setup(x => x.GetByApplicationUserIdAsync(UserId))
            .ReturnsAsync(Result.Failure<List<RentalRequestDto>>(ErrorCodes.NotFound, "boom"));
        var selected = Guid.NewGuid();

        var model = await service.GetOrdersAsync(UserId, selected);

        Assert.Empty(model.AvailableBooks);
        Assert.Empty(model.Requests);
        Assert.Equal(selected, model.SelectedBookId);
    }

    [Fact]
    public async Task GetRentalsAsync_ReturnsEmptyListWhenRepositoryFails()
    {
        var (service, _, rentals, _, _, _) = Create();
        rentals.Setup(x => x.GetByApplicationUserIdAsync(UserId))
            .ReturnsAsync(Result.Failure<List<RentalDto>>(ErrorCodes.NotFound, "boom"));

        var model = await service.GetRentalsAsync(UserId);

        Assert.Empty(model.Rentals);
    }

    private static SubscriberDto LinkedSubscriber() => new()
    {
        Id = Guid.NewGuid(),
        FirstName = "Linked",
        LastName = "Member",
        ApplicationUserId = UserId
    };

    private static (
        MemberPortalService Service,
        Mock<IRentalRequestRepository> Requests,
        Mock<IRentalRepository> Rentals,
        Mock<IServiceRepository<SubscriberDto, SubscriberCommand>> Subscribers,
        Mock<ISubscriptionRepository> Subscriptions,
        Mock<IPublicHomeQueryService> PublicHome) Create(int renewalPeriodDays = 30)
    {
        var requests = new Mock<IRentalRequestRepository>();
        var rentals = new Mock<IRentalRepository>();
        var subscribers = new Mock<IServiceRepository<SubscriberDto, SubscriberCommand>>();
        var subscriptions = new Mock<ISubscriptionRepository>();
        var publicHome = new Mock<IPublicHomeQueryService>();

        var renewal = new SubscriptionRenewalService(
            subscriptions.Object,
            subscribers.Object,
            Mock.Of<IEmailService>(),
            NullLogger<SubscriptionRenewalService>.Instance,
            Options.Create(new SubscriptionSettings
            {
                RenewalPeriodDays = renewalPeriodDays
            }));

        var service = new MemberPortalService(
            publicHome.Object,
            requests.Object,
            rentals.Object,
            subscriptions.Object,
            subscribers.Object,
            renewal,
            Options.Create(new SubscriptionSettings
            {
                RenewalPeriodDays = renewalPeriodDays
            }));

        return (service, requests, rentals, subscribers, subscriptions, publicHome);
    }
}
