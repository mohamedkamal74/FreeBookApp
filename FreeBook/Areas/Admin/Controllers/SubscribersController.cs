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
        private readonly SubscriberErrorMessageLocalizer _messages;
        private readonly FlashPresenter _feedback;

        public SubscribersController(
            SubscriberAdminService subscribers,
            SubscriberErrorMessageLocalizer messages,
            FlashPresenter feedback)
        {
            _subscribers = subscribers;
            _messages = messages;
            _feedback = feedback;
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

            var isUpdate = IsUpdate(model.NewSubscriber.SubscriberId);
            var result = await _subscribers.SaveAsync(model.NewSubscriber);

            if (result.IsSuccess)
            {
                var created = result.Value;
                _feedback.Success(
                    created ? "lbSave" : "lbUpdate",
                    created ? "lbMsgSavedOk" : "lbMsgUpdatedOk");
            }
            else
            {
                _feedback.Failure(
                    result,
                    isUpdate ? "lbNotUpdate" : "lbNotSave",
                    code => _messages.Save(
                        code,
                        isUpdate ? "lbMsgNotUpdatedOk" : "lbMsgNotSavedOk"));
            }

            return RedirectToAction(nameof(Subscribers));
        }

        private static bool IsUpdate(string? id) =>
            !string.IsNullOrWhiteSpace(id) && id != Guid.Empty.ToString();
    }
}
