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
/// Covers the admin subscription form split between create and update, and the
/// renewal path that turns the repository result into a day count for the flash.
/// </summary>
public class SubscriptionAdminServiceTests
{
    [Fact]
    public async Task SaveAsync_WithoutInput_ReturnsInvalidRequest()
    {
        var (service, _, _) = Create();

        var result = await service.SaveAsync(null!, "admin");

        Assert.Equal(ErrorCodes.InvalidRequest, result.Error?.Code);
    }

    [Fact]
    public async Task SaveAsync_WhenCreating_StampsTheSignedInAdmin()
    {
        var (service, subscriptions, _) = Create();
        SubscriptionCommand? saved = null;
        subscriptions.Setup(x => x.SaveAsync(It.IsAny<SubscriptionCommand>(), null))
            .Callback<SubscriptionCommand, Guid?>((command, _) => saved = command)
            .ReturnsAsync(Result.Success(true));

        var result = await service.SaveAsync(new NewSubscription
        {
            SubscriberId = Guid.NewGuid(),
            StartDate = DateTime.UtcNow,
            EndDate = DateTime.UtcNow.AddDays(30)
        }, "admin-7");

        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
        Assert.Equal("admin-7", saved!.CreatedById);
    }

    [Fact]
    public async Task SaveAsync_WhenCreatingFails_PropagatesTheError()
    {
        var (service, subscriptions, _) = Create();
        subscriptions.Setup(x => x.SaveAsync(It.IsAny<SubscriptionCommand>(), null))
            .ReturnsAsync(Result.Failure<bool>(ErrorCodes.InvalidDateRange, "bad range"));

        var result = await service.SaveAsync(new NewSubscription(), "admin");

        Assert.Equal(ErrorCodes.InvalidDateRange, result.Error?.Code);
    }

    [Fact]
    public async Task SaveAsync_WithMalformedId_ReturnsInvalidRequest()
    {
        var (service, subscriptions, _) = Create();

        var result = await service.SaveAsync(new NewSubscription
        {
            SubscriptionId = "not-a-guid"
        }, "admin");

        Assert.Equal(ErrorCodes.InvalidRequest, result.Error?.Code);
        subscriptions.Verify(x => x.SaveAsync(
            It.IsAny<SubscriptionCommand>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_WhenUpdatingAMissingSubscription_ReturnsNotFound()
    {
        var (service, subscriptions, _) = Create();
        subscriptions.Setup(x => x.FindByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success<SubscriptionDto?>(null));

        var result = await service.SaveAsync(new NewSubscription
        {
            SubscriptionId = Guid.NewGuid().ToString()
        }, "admin");

        Assert.Equal(ErrorCodes.NotFound, result.Error?.Code);
    }

    [Fact]
    public async Task SaveAsync_WhenUpdating_ReturnsFalseAndTargetsTheExistingId()
    {
        var (service, subscriptions, _) = Create();
        var id = Guid.NewGuid();
        subscriptions.Setup(x => x.FindByIdAsync(id))
            .ReturnsAsync(Result.Success<SubscriptionDto?>(new SubscriptionDto { Id = id }));
        subscriptions.Setup(x => x.SaveAsync(It.IsAny<SubscriptionCommand>(), id))
            .ReturnsAsync(Result.Success(true));

        var result = await service.SaveAsync(new NewSubscription
        {
            SubscriptionId = id.ToString()
        }, "admin");

        Assert.True(result.IsSuccess);
        Assert.False(result.Value);
    }

    [Fact]
    public async Task RenewAsync_WithoutAdmin_ReturnsUserRequired()
    {
        var (service, _, _) = Create();

        var result = await service.RenewAsync(Guid.NewGuid(), "  ", "en");

        Assert.Equal(ErrorCodes.UserRequired, result.Error?.Code);
    }

    [Fact]
    public async Task RenewAsync_ReturnsTheNumberOfDaysAdded()
    {
        var (service, subscriptions, subscribers) = Create();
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

        var result = await service.RenewAsync(subscriberId, "admin", "en");

        Assert.True(result.IsSuccess);
        Assert.Equal(30, result.Value);
    }

    [Fact]
    public async Task RenewAsync_PropagatesTheRepositoryError()
    {
        var (service, subscriptions, _) = Create();
        subscriptions.Setup(x => x.RenewAsync(
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<int>(),
                It.IsAny<decimal>(),
                It.IsAny<string>(),
                It.IsAny<string>()))
            .ReturnsAsync(Result.Failure<SubscriptionDto>(ErrorCodes.StaleRequest, "concurrent renewal"));

        var result = await service.RenewAsync(Guid.NewGuid(), "admin", "en");

        Assert.Equal(ErrorCodes.StaleRequest, result.Error?.Code);
    }

    [Fact]
    public async Task GetPageAsync_ReturnsEmptyListsWhenQueriesFail()
    {
        var (service, subscriptions, subscribers) = Create();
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
        Mock<IServiceRepository<SubscriberDto, SubscriberCommand>> Subscribers) Create()
    {
        var subscriptions = new Mock<ISubscriptionRepository>();
        var subscribers = new Mock<IServiceRepository<SubscriberDto, SubscriberCommand>>();

        var renewal = new SubscriptionRenewalService(
            subscriptions.Object,
            subscribers.Object,
            Mock.Of<IEmailService>(),
            NullLogger<SubscriptionRenewalService>.Instance,
            Options.Create(new SubscriptionSettings()));

        return (
            new SubscriptionAdminService(subscriptions.Object, subscribers.Object, renewal),
            subscriptions,
            subscribers);
    }
}
