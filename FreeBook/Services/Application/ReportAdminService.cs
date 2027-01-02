using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Common;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Read models for the admin reports screens. Each query falls back to an empty
    /// report so a repository failure renders an empty page instead of throwing.
    /// </summary>
    public sealed class ReportAdminService
    {
        private readonly IReportRepository _reports;

        public ReportAdminService(IReportRepository reports)
        {
            _reports = reports;
        }

        public async Task<List<OverdueBookReport>> GetOverdueBooksAsync()
        {
            var result = await _reports.GetOverdueBooksAsync();
            return result.ValueOr(new List<OverdueBookReport>());
        }

        public async Task<PopularBooksReportData> GetPopularBooksAsync(PopularBooksReportFilter filter)
        {
            var result = await _reports.GetPopularBooksAsync(filter);
            return result.ValueOr(new PopularBooksReportData { Filter = filter });
        }

        public async Task<List<ActiveSubscriberReport>> GetActiveSubscribersAsync()
        {
            var result = await _reports.GetActiveSubscribersAsync();
            return result.ValueOr(new List<ActiveSubscriberReport>());
        }

        public async Task<ExpiringSubscriptionsData> GetExpiringSubscriptionsAsync(int days)
        {
            var result = await _reports.GetExpiringSubscriptionsAsync(days);
            return result.ValueOr(new ExpiringSubscriptionsData { Days = days });
        }

        public async Task<RentalHistoryData> GetRentalHistoryAsync(Guid? subscriberId = null)
        {
            var result = await _reports.GetRentalHistoryAsync(subscriberId);
            return result.ValueOr(new RentalHistoryData { SelectedSubscriberId = subscriberId });
        }

        public async Task<List<BooksByCategoryReport>> GetBooksByCategoryAsync()
        {
            var result = await _reports.GetBooksByCategoryAsync();
            return result.ValueOr(new List<BooksByCategoryReport>());
        }

        public async Task<List<BooksByAuthorReport>> GetBooksByAuthorAsync()
        {
            var result = await _reports.GetBooksByAuthorAsync();
            return result.ValueOr(new List<BooksByAuthorReport>());
        }

        public async Task<BookInventoryReportData> GetBooksAsync(BookInventoryQuery query)
        {
            var result = await _reports.GetBooksAsync(query);
            return result.ValueOr(new BookInventoryReportData());
        }

        public async Task<FinesReportData> GetFinesAsync(FineReportFilter filter)
        {
            var result = await _reports.GetFinesAsync(filter);
            return result.ValueOr(new FinesReportData { Filter = filter });
        }

        public async Task<List<ReportFilterOption>> GetFineSubscribersAsync()
        {
            var result = await _reports.GetFineSubscribersAsync();
            return result.ValueOr(new List<ReportFilterOption>());
        }

        public async Task<List<ReportFilterOption>> GetPopularBooksCategoriesAsync()
        {
            var result = await _reports.GetPopularBooksCategoriesAsync();
            return result.ValueOr(new List<ReportFilterOption>());
        }

        public async Task<List<ReportFilterOption>> GetPopularBooksAuthorsAsync()
        {
            var result = await _reports.GetPopularBooksAuthorsAsync();
            return result.ValueOr(new List<ReportFilterOption>());
        }
    }
}
