using FreeBook.Services.Application;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.Areas.Admin.Controllers
{
    [Area(Domin.Entity.Helper.Admin)]
    [Authorize(Roles = "Admin")]
    public class NotificationsController : Controller
    {
        private readonly NotificationAdminService _notificationAdmin;

        public NotificationsController(NotificationAdminService notificationAdmin)
        {
            _notificationAdmin = notificationAdmin;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var model = await _notificationAdmin.GetRecentAsync(100);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkRead(Guid id)
        {
            await _notificationAdmin.MarkReadAsync(id);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllRead()
        {
            await _notificationAdmin.MarkAllReadAsync();
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteRead()
        {
            await _notificationAdmin.DeleteReadAsync();
            return RedirectToAction(nameof(Index));
        }
    }
}
