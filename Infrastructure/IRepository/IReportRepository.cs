using Infrastructure.Common;
using Infrastructure.ViewModel;

namespace Infrastructure.IRepository
{
    public interface IReportRepository
    {
        Task<Result<List<OverdueBookReport>>> GetOverdueBooksAsync();
        Task<Result<PopularBooksReportData>> GetPopularBooksAsync(PopularBooksReportFilter filter);
        Task<Result<List<ActiveSubscriberReport>>> GetActiveSubscribersAsync();
        Task<Result<ExpiringSubscriptionsData>> GetExpiringSubscriptionsAsync(int days);
        Task<Result<RentalHistoryData>> GetRentalHistoryAsync(Guid? subscriberId);
        Task<Result<List<BooksByCategoryReport>>> GetBooksByCategoryAsync();
        Task<Result<List<BooksByAuthorReport>>> GetBooksByAuthorAsync();
        Task<Result<BookInventoryReportData>> GetBooksAsync(BookInventoryQuery query);
        Task<Result<FinesReportData>> GetFinesAsync(FineReportFilter filter);
        Task<Result<List<ReportFilterOption>>> GetFineSubscribersAsync();
        Task<Result<List<ReportFilterOption>>> GetPopularBooksCategoriesAsync();
        Task<Result<List<ReportFilterOption>>> GetPopularBooksAuthorsAsync();
    }
}
