using System;
using System.Threading.Tasks;
using FreeBook.Services.Application;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.Areas.Admin.Controllers
{
    [Area(Domin.Entity.Helper.Admin)]
    [Authorize(Roles = "Admin")]
    public class ReportsController : Controller
    {
        private readonly ReportAdminService _reports;

        public ReportsController(ReportAdminService reports)
        {
            _reports = reports;
        }

        public IActionResult Index() => View();

        public async Task<IActionResult> OverdueBooks() =>
            View(await _reports.GetOverdueBooksAsync());

        public async Task<IActionResult> PopularBooks() =>
            View(await _reports.GetPopularBooksAsync());

        public async Task<IActionResult> ActiveSubscribers() =>
            View(await _reports.GetActiveSubscribersAsync());

        public async Task<IActionResult> ExpiringSubscriptions(
            int days = Domin.Entity.Helper.ExpiringSubscriptionWindowDays) =>
            View(await _reports.GetExpiringSubscriptionsAsync(days));

        public async Task<IActionResult> RentalHistory(Guid? subscriberId = null) =>
            View(await _reports.GetRentalHistoryAsync(subscriberId));

        public async Task<IActionResult> BooksByCategory() =>
            View(await _reports.GetBooksByCategoryAsync());

        public async Task<IActionResult> BooksByAuthor() =>
            View(await _reports.GetBooksByAuthorAsync());

        public async Task<IActionResult> Books(
            Guid? authorId = null,
            Guid? categoryId = null,
            bool availableOnly = false) =>
            View(await _reports.GetBooksAsync(new BookInventoryQuery
            {
                AuthorId = authorId,
                CategoryId = categoryId,
                AvailableOnly = availableOnly
            }));
    }
}
