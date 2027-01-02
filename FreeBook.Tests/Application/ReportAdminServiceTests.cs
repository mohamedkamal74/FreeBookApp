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
/// Covers the report read models: every list query falls back to an empty report and
/// the parameterised reports keep the requested filter when the repository fails.
/// </summary>
public class ReportAdminServiceTests
{
    [Fact]
    public async Task GetOverdueBooksAsync_WhenTheQueryFails_ReturnsAnEmptyList()
    {
        var (service, reports) = Create();
        reports.Setup(x => x.GetOverdueBooksAsync())
            .ReturnsAsync(Result.Failure<List<OverdueBookReport>>(ErrorCodes.FindError, "boom"));

        var model = await service.GetOverdueBooksAsync();

        Assert.Empty(model);
    }

    [Fact]
    public async Task GetPopularBooksAsync_ReturnsTheRepositoryRows()
    {
        var (service, reports) = Create();
        var rows = new List<PopularBookReport> { new() };
        var filter = new PopularBooksReportFilter();
        reports.Setup(x => x.GetPopularBooksAsync(filter))
            .ReturnsAsync(Result.Success(new PopularBooksReportData { Rows = rows }));

        var model = await service.GetPopularBooksAsync(filter);

        Assert.Equal(rows, model.Rows);
    }

    [Fact]
    public async Task GetActiveSubscribersAsync_WhenTheQueryFails_ReturnsAnEmptyList()
    {
        var (service, reports) = Create();
        reports.Setup(x => x.GetActiveSubscribersAsync())
            .ReturnsAsync(Result.Failure<List<ActiveSubscriberReport>>(ErrorCodes.FindError, "boom"));

        var model = await service.GetActiveSubscribersAsync();

        Assert.Empty(model);
    }

    [Fact]
    public async Task GetExpiringSubscriptionsAsync_ForwardsTheWindowAndKeepsItOnFailure()
    {
        var (service, reports) = Create();
        reports.Setup(x => x.GetExpiringSubscriptionsAsync(14))
            .ReturnsAsync(Result.Failure<ExpiringSubscriptionsData>(ErrorCodes.FindError, "boom"));

        var model = await service.GetExpiringSubscriptionsAsync(14);

        Assert.Equal(14, model.Days);
    }

    [Fact]
    public async Task GetRentalHistoryAsync_ForwardsTheSubscriberAndKeepsItOnFailure()
    {
        var (service, reports) = Create();
        var subscriberId = Guid.NewGuid();
        reports.Setup(x => x.GetRentalHistoryAsync(subscriberId))
            .ReturnsAsync(Result.Failure<RentalHistoryData>(ErrorCodes.FindError, "boom"));

        var model = await service.GetRentalHistoryAsync(subscriberId);

        Assert.Equal(subscriberId, model.SelectedSubscriberId);
    }

    [Fact]
    public async Task GetBooksByCategoryAsync_WhenTheQueryFails_ReturnsAnEmptyList()
    {
        var (service, reports) = Create();
        reports.Setup(x => x.GetBooksByCategoryAsync())
            .ReturnsAsync(Result.Failure<List<BooksByCategoryReport>>(ErrorCodes.FindError, "boom"));

        var model = await service.GetBooksByCategoryAsync();

        Assert.Empty(model);
    }

    [Fact]
    public async Task GetBooksByAuthorAsync_WhenTheQueryFails_ReturnsAnEmptyList()
    {
        var (service, reports) = Create();
        reports.Setup(x => x.GetBooksByAuthorAsync())
            .ReturnsAsync(Result.Failure<List<BooksByAuthorReport>>(ErrorCodes.FindError, "boom"));

        var model = await service.GetBooksByAuthorAsync();

        Assert.Empty(model);
    }

    [Fact]
    public async Task GetBooksAsync_ForwardsTheInventoryQuery()
    {
        var (service, reports) = Create();
        BookInventoryQuery? forwarded = null;
        var expected = new BookInventoryReportData();
        reports.Setup(x => x.GetBooksAsync(It.IsAny<BookInventoryQuery>()))
            .Callback<BookInventoryQuery>(query => forwarded = query)
            .ReturnsAsync(Result.Success(expected));

        var authorId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();
        var model = await service.GetBooksAsync(new BookInventoryQuery
        {
            AuthorId = authorId,
            CategoryId = categoryId,
            AvailableOnly = true
        });

        Assert.Same(expected, model);
        Assert.NotNull(forwarded);
        Assert.Equal(authorId, forwarded!.AuthorId);
        Assert.Equal(categoryId, forwarded.CategoryId);
        Assert.True(forwarded.AvailableOnly);
    }

    private static (ReportAdminService Service, Mock<IReportRepository> Reports) Create()
    {
        var reports = new Mock<IReportRepository>();
        return (new ReportAdminService(reports.Object), reports);
    }
}
