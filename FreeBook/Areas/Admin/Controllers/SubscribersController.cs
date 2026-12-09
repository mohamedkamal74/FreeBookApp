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
    public class SubscribersController : Controller
    {
        private readonly SubscriberAdminService _subscribers;

        public SubscribersController(SubscriberAdminService subscribers)
        {
            _subscribers = subscribers;
        }

        public async Task<IActionResult> Subscribers(string? filter = null) =>
            View(await _subscribers.GetPageAsync(filter));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteSubscriber(Guid Id)
        {
            await _subscribers.DeleteAsync(Id);
            return RedirectToAction(nameof(Subscribers));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleBlacklist(Guid Id)
        {
            await _subscribers.ToggleBlacklistAsync(Id);
            return RedirectToAction(nameof(Subscribers));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(SubscriberViewModel model)
        {
            if (!ModelState.IsValid)
            {
                await _subscribers.PopulateAsync(model);
                return View("Subscribers", model);
            }

            await _subscribers.SaveAsync(model.NewSubscriber);
            return RedirectToAction(nameof(Subscribers));
        }
    }
}
