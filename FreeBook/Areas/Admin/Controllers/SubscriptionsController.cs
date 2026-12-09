using System.Globalization;
using System.Threading.Tasks;
using FreeBook.Services.Application;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.Areas.Admin.Controllers
{
    [Area(Domin.Entity.Helper.Admin)]
    [Authorize(Roles = "Admin")]
    public class SubscriptionsController : Controller
    {
        private readonly SubscriptionAdminService _subscriptions;

        public SubscriptionsController(SubscriptionAdminService subscriptions)
        {
            _subscriptions = subscriptions;
        }

        public async Task<IActionResult> Subscriptions(string? filter = null) =>
            View(await _subscriptions.GetPageAsync(filter));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteSubscription(Guid Id)
        {
            await _subscriptions.DeleteAsync(Id);
            return RedirectToAction(nameof(Subscriptions));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(SubscriptionViewModel model)
        {
            await _subscriptions.SaveAsync(model.NewSubscription, CurrentUserId);
            return RedirectToAction(nameof(Subscriptions));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Renew(Guid subscriberId)
        {
            await _subscriptions.RenewAsync(
                subscriberId,
                CurrentUserId,
                CultureInfo.CurrentUICulture.Name);
            return RedirectToAction(nameof(Subscriptions));
        }

        private string? CurrentUserId =>
            User.FindFirst("sub")?.Value ??
            User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
    }
}
