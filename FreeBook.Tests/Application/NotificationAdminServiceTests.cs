using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Moq;

namespace FreeBook.Tests;

/// <summary>
/// Covers the notifications page contract: a failed load returns an empty list plus
/// the banner flag, and the mark/delete actions stay silent like the original
/// controller.
/// </summary>
public class NotificationAdminServiceTests
{
    [Fact]
    public async Task GetPageAsync_WhenTheQuerySucceeds_ReturnsTheRows()
    {
        var (service, notifications) = Create();
        var rows = new List<NotificationDto> { new(), new() };
        notifications.Setup(x => x.GetRecentAsync(100))
            .ReturnsAsync(Result.Success(rows));

        var page = await service.GetPageAsync(100);

        Assert.False(page.LoadFailed);
        Assert.Same(rows, page.Items);
        Assert.Null(page.ErrorMessage);
    }

    [Fact]
    public async Task GetPageAsync_WhenTheQueryFails_ReturnsAnEmptyListAndTheError()
    {
        var (service, notifications) = Create();
        notifications.Setup(x => x.GetRecentAsync(It.IsAny<int>()))
            .ReturnsAsync(Result.Failure<List<NotificationDto>>(ErrorCodes.FindError, "boom"));

        var page = await service.GetPageAsync();

        Assert.True(page.LoadFailed);
        Assert.Empty(page.Items);
        Assert.Equal("boom", page.ErrorMessage);
    }

    [Fact]
    public async Task MarkReadAsync_DelegatesToTheRepository()
    {
        var (service, notifications) = Create();
        var id = Guid.NewGuid();
        notifications.Setup(x => x.MarkReadAsync(id)).ReturnsAsync(Result.Success(true));

        await service.MarkReadAsync(id);

        notifications.Verify(x => x.MarkReadAsync(id), Times.Once);
    }

    [Fact]
    public async Task MarkAllReadAsync_DelegatesToTheRepository()
    {
        var (service, notifications) = Create();
        notifications.Setup(x => x.MarkAllReadAsync()).ReturnsAsync(Result.Success(3));

        await service.MarkAllReadAsync();

        notifications.Verify(x => x.MarkAllReadAsync(), Times.Once);
    }

    [Fact]
    public async Task DeleteReadAsync_DelegatesToTheRepository()
    {
        var (service, notifications) = Create();
        notifications.Setup(x => x.DeleteReadAsync()).ReturnsAsync(Result.Success(2));

        await service.DeleteReadAsync();

        notifications.Verify(x => x.DeleteReadAsync(), Times.Once);
    }

    private static (NotificationAdminService Service, Mock<INotificationRepository> Notifications) Create()
    {
        var notifications = new Mock<INotificationRepository>();
        return (new NotificationAdminService(notifications.Object), notifications);
    }
}
