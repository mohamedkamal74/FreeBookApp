using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FreeBook.Services;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.Common.Configuration;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace FreeBook.Tests;

public class MemberPortalServiceTests
{
    private const string UserId = "user-1";

    private static (MemberPortalService Service,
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

        var memberNotifications = new Mock<IMemberNotificationService>();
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
        var membership = new MembershipService(
            Mock.Of<IMembershipRequestRepository>(),
            Mock.Of<IServiceRepository<SubscriberDto, SubscriberCommand>>(),
            Mock.Of<ISubscriptionRepository>(),
            Mock.Of<IServiceRepository<AreaDto, AreaCommand>>(),
            Mock.Of<IServiceRepository<GovernorateDto, GovernorateCommand>>(),
            users.Object,
            memberNotifications.Object);

        var renewal = new SubscriptionRenewalService(
            subscriptions.Object,
            subscribers.Object,
            memberNotifications.Object,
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
            memberNotifications.Object,
            membership,
            Options.Create(new SubscriptionSettings
            {
                RenewalPeriodDays = renewalPeriodDays
            }));

        return (service, requests, rentals, subscribers, subscriptions, publicHome);
    }

    [Fact]
    public async Task RequestBookAsync_ValidInput_CallsCreateForUserAsync()
    {
        var (service, requests, _, _, _, _) = Create();

        var command = new MemberOrderCommand { BookId = Guid.NewGuid() };

        await service.RequestBookAsync(UserId, command);

        requests.Verify(x => x.CreateForUserAsync(UserId, command.BookId, command.BookCopyId), Times.Once);
    }

    [Fact]
    public async Task RequestBookAsync_EmptyBookId_ReturnsError()
    {
        var (service, requests, _, _, _, _) = Create();

        var result = await service.RequestBookAsync(UserId, new MemberOrderCommand { BookId = Guid.Empty });

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.BookNotFound, result.Error?.Code);
        requests.Verify(x => x.CreateForUserAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task CancelRequestAsync_ValidInput_CallsCancelAsync()
    {
        var (service, requests, _, subscribers, _, _) = Create();

        var requestId = Guid.NewGuid();
        var subscriberId = Guid.NewGuid();
        requests.Setup(x => x.CancelAsync(requestId, UserId)).ReturnsAsync(Result.Success(true));
        requests.Setup(x => x.FindByIdAsync(requestId)).ReturnsAsync(Result.Success<RentalRequestDto?>(new RentalRequestDto
        {
            Id = requestId,
            SubscriberId = subscriberId,
            BookTitle = "Test Book"
        }));
        subscribers.Setup(x => x.FindByIdAsync(subscriberId)).ReturnsAsync(Result.Success<SubscriberDto?>(new SubscriberDto
        {
            Id = subscriberId,
            FirstName = "Test",
            LastName = "User",
            Email = "test@test.com"
        }));

        var result = await service.CancelRequestAsync(UserId, new MemberRequestAction { RequestId = requestId });

        Assert.True(result.IsSuccess);
        requests.Verify(x => x.CancelAsync(requestId, UserId), Times.Once);
    }

    [Fact]
    public async Task CancelRequestAsync_EmptyRequestId_ReturnsError()
    {
        var (service, requests, _, _, _, _) = Create();

        var result = await service.CancelRequestAsync(UserId, new MemberRequestAction { RequestId = Guid.Empty });

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.InvalidRequest, result.Error?.Code);
        requests.Verify(x => x.CancelAsync(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task CancelRequestAsync_RepositoryFails_ReturnsFailure()
    {
        var (service, requests, _, _, _, _) = Create();
        var requestId = Guid.NewGuid();
        requests.Setup(x => x.CancelAsync(requestId, UserId)).ReturnsAsync(Result.Failure<bool>(ErrorCodes.NotFound, "Not found"));

        var result = await service.CancelRequestAsync(UserId, new MemberRequestAction { RequestId = requestId });

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.NotFound, result.Error?.Code);
        requests.Verify(x => x.FindByIdAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task GetRentalsAsync_ReturnsRentals()
    {
        var (service, _, rentals, _, _, _) = Create();

        var expected = new List<RentalDto> { new() { Id = Guid.NewGuid() } };
        rentals.Setup(x => x.GetByApplicationUserIdAsync(UserId)).ReturnsAsync(Result.Success(expected));

        var result = await service.GetRentalsAsync(UserId);

        Assert.False(result.LoadFailed);
        Assert.Equal(expected, result.Rentals);
    }

    [Fact]
    public async Task GetRentalsAsync_RepositoryFails_SetsLoadFailedAndReturnsEmptyList()
    {
        var (service, _, rentals, _, _, _) = Create();
        rentals.Setup(x => x.GetByApplicationUserIdAsync(UserId))
            .ReturnsAsync(Result.Failure<List<RentalDto>>(ErrorCodes.GetUserRentalsError, "query failed"));

        var result = await service.GetRentalsAsync(UserId);

        Assert.True(result.LoadFailed);
        Assert.Empty(result.Rentals);
    }

    [Fact]
    public async Task GetOrdersAsync_BooksFailure_SetsBooksLoadFailed()
    {
        var (service, requests, _, _, _, publicHome) = Create();
        publicHome.Setup(x => x.GetCatalogAsync(It.IsAny<CatalogQuery>()))
            .ReturnsAsync(Result.Failure<CatalogPageDto>(ErrorCodes.PublicHomeError, "query failed"));
        requests.Setup(x => x.GetByApplicationUserIdAsync(UserId))
            .ReturnsAsync(Result.Success(new List<RentalRequestDto>()));

        var result = await service.GetOrdersAsync(UserId, null);

        Assert.True(result.BooksLoadFailed);
        Assert.False(result.RequestsLoadFailed);
        Assert.Empty(result.AvailableBooks);
    }

    [Fact]
    public async Task GetOrdersAsync_RequestsFailure_SetsRequestsLoadFailed()
    {
        var (service, requests, _, _, _, publicHome) = Create();
        publicHome.Setup(x => x.GetCatalogAsync(It.IsAny<CatalogQuery>()))
            .ReturnsAsync(Result.Success(new CatalogPageDto()));
        requests.Setup(x => x.GetByApplicationUserIdAsync(UserId))
            .ReturnsAsync(Result.Failure<List<RentalRequestDto>>(ErrorCodes.GetUserRentalsError, "query failed"));

        var result = await service.GetOrdersAsync(UserId, null);

        Assert.False(result.BooksLoadFailed);
        Assert.True(result.RequestsLoadFailed);
        Assert.Empty(result.Requests);
    }

    [Fact]
    public async Task ReturnCopyAsync_ValidInput_CallsReturnCopyForUserAsync()
    {
        var (service, _, rentals, subscribers, _, _) = Create();

        var rentalId = Guid.NewGuid();
        var copyId = Guid.NewGuid();
        var subscriberId = Guid.NewGuid();

        rentals.Setup(x => x.ReturnCopyForUserAsync(rentalId, copyId, UserId)).ReturnsAsync(Result.Success(true));
        rentals.Setup(x => x.FindByIdAsync(rentalId)).ReturnsAsync(Result.Success<RentalDto?>(new RentalDto
        {
            Id = rentalId,
            SubscriberId = subscriberId,
            TotalFine = 0m,
            RentalCopies = new List<RentalCopyDto>
            {
                new() { BookCopyId = copyId, ReturnDate = DateTime.UtcNow, BookCopy = new BookCopyDto { Book = new BookDto { Name = "Test Book" } } }
            }
        }));
        subscribers.Setup(x => x.GetAllAsync()).ReturnsAsync(Result.Success(new List<SubscriberDto>
        {
            new() { Id = subscriberId, ApplicationUserId = UserId, FirstName = "Test", LastName = "User", Email = "test@test.com" }
        }));
        subscribers.Setup(x => x.FindByIdAsync(subscriberId)).ReturnsAsync(Result.Success<SubscriberDto?>(new SubscriberDto
        {
            Id = subscriberId,
            FirstName = "Test",
            LastName = "User",
            Email = "test@test.com"
        }));

        var result = await service.ReturnCopyAsync(UserId, new MemberRentalAction { RentalId = rentalId, BookCopyId = copyId });

        Assert.True(result.IsSuccess);
        rentals.Verify(x => x.ReturnCopyForUserAsync(rentalId, copyId, UserId), Times.Once);
    }

    [Fact]
    public async Task ExtendCopyAsync_ValidInput_CallsExtendCopyForUserAsync()
    {
        var (service, _, rentals, subscribers, _, _) = Create();

        var rentalId = Guid.NewGuid();
        var copyId = Guid.NewGuid();
        var subscriberId = Guid.NewGuid();
        var newEndDate = DateTime.UtcNow.AddDays(10);

        rentals.Setup(x => x.ExtendCopyForUserAsync(rentalId, copyId, UserId, It.IsAny<DateTime?>())).ReturnsAsync(Result.Success(true));
        rentals.Setup(x => x.FindByIdAsync(rentalId)).ReturnsAsync(Result.Success<RentalDto?>(new RentalDto
        {
            Id = rentalId,
            SubscriberId = subscriberId,
            RentalCopies = new List<RentalCopyDto>
            {
                new() { BookCopyId = copyId, EndDate = DateTime.UtcNow.AddDays(5), BookCopy = new BookCopyDto { Book = new BookDto { Name = "Test Book" } } }
            }
        }));
        subscribers.Setup(x => x.GetAllAsync()).ReturnsAsync(Result.Success(new List<SubscriberDto>
        {
            new() { Id = subscriberId, ApplicationUserId = UserId, FirstName = "Test", LastName = "User", Email = "test@test.com" }
        }));
        subscribers.Setup(x => x.FindByIdAsync(subscriberId)).ReturnsAsync(Result.Success<SubscriberDto?>(new SubscriberDto
        {
            Id = subscriberId,
            FirstName = "Test",
            LastName = "User",
            Email = "test@test.com"
        }));

        var result = await service.ExtendCopyAsync(UserId, new MemberRentalAction
        {
            RentalId = rentalId,
            BookCopyId = copyId,
            NewEndDate = newEndDate.ToString("yyyy-MM-dd")
        });

        Assert.True(result.IsSuccess);
        rentals.Verify(x => x.ExtendCopyForUserAsync(rentalId, copyId, UserId, It.Is<DateTime?>(d => d.HasValue)), Times.Once);
    }

    [Fact]
    public async Task ExtendCopyAsync_InvalidDate_ReturnsError()
    {
        var (service, _, rentals, _, _, _) = Create();

        var result = await service.ExtendCopyAsync(UserId, new MemberRentalAction
        {
            RentalId = Guid.NewGuid(),
            BookCopyId = Guid.NewGuid(),
            NewEndDate = "not-a-date"
        });

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.InvalidDateFormat, result.Error?.Code);
    }

    [Fact]
    public async Task GetSubscriptionsAsync_UnlinkedUser_ReturnsError()
    {
        var (service, _, _, subscribers, _, _) = Create();
        subscribers.Setup(x => x.GetAllAsync()).ReturnsAsync(Result.Success(new List<SubscriberDto>()));

        var result = await service.GetSubscriptionsAsync(UserId);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.SubscriberNotLinked, result.Error?.Code);
    }

    [Fact]
    public async Task GetSubscriptionsAsync_LinkedUser_ReturnsSubscriptions()
    {
        var (service, _, _, subscribers, subscriptions, _) = Create();
        var subscriberId = Guid.NewGuid();
        var subscriber = new SubscriberDto { Id = subscriberId, ApplicationUserId = UserId, FirstName = "Test", LastName = "User" };
        subscribers.Setup(x => x.GetAllAsync()).ReturnsAsync(Result.Success(new List<SubscriberDto> { subscriber }));

        var expected = new List<SubscriptionDto> { new() { Id = Guid.NewGuid(), SubscriberId = subscriberId } };
        subscriptions.Setup(x => x.GetBySubscriberAsync(subscriberId)).ReturnsAsync(Result.Success(expected));

        var result = await service.GetSubscriptionsAsync(UserId);

        Assert.True(result.IsSuccess);
        Assert.Equal(expected, result.Value!.Subscriptions);
        Assert.Equal(subscriber, result.Value.Subscriber);
    }
}
