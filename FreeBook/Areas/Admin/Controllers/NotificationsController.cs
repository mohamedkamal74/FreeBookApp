using System;
using System.Threading.Tasks;
using FreeBook.Services.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.Areas.Admin.Controllers
{
    [Area(Domin.Entity.Helper.Admin)]
    [Authorize(Roles = "Admin")]
    public class NotificationsController : Controller
    {
        private readonly NotificationAdminService _notifications;

        public NotificationsController(NotificationAdminService notifications)
        {
            _notifications = notifications;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var page = await _notifications.GetPageAsync(100);
            if (page.LoadFailed)
                TempData["NotificationError"] = page.ErrorMessage;

            return View(page.Items);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkRead(Guid id)
        {
            await _notifications.MarkReadAsync(id);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllRead()
        {
            await _notifications.MarkAllReadAsync();
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteRead()
        {
            await _notifications.DeleteReadAsync();
            return RedirectToAction(nameof(Index));
        }
    }
}
