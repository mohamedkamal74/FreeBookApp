using System;
using System.Globalization;
using System.Threading.Tasks;
using Domin.Entity;
using FreeBook.Services.Application;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.Areas.Admin.Controllers
{
    [Area(Domin.Entity.Helper.Admin)]
    [Authorize(Roles = "Admin")]
    public class SubscriptionsController : Controller
    {
        private readonly SubscriptionAdminService _subscriptions;
        private readonly SubscriptionErrorMessageLocalizer _messages;
        private readonly FlashPresenter _feedback;
        private readonly UserManager<ApplicationUser> _userManager;

        public SubscriptionsController(
            SubscriptionAdminService subscriptions,
            SubscriptionErrorMessageLocalizer messages,
            FlashPresenter feedback,
            UserManager<ApplicationUser> userManager)
        {
            _subscriptions = subscriptions;
            _messages = messages;
            _feedback = feedback;
            _userManager = userManager;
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
            var userId = _userManager.GetUserId(User);
            if (userId is null)
                return RedirectToAction(nameof(Subscriptions));

            var input = model.NewSubscription;
            var isUpdate = IsUpdate(input.SubscriptionId);
            var result = await _subscriptions.SaveAsync(input, userId);

            if (result.IsSuccess)
            {
                _feedback.Success(
                    isUpdate ? "lbUpdate" : "lbSave",
                    isUpdate ? "lbMsgUpdatedOk" : "lbMsgSavedOk");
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

            return RedirectToAction(nameof(Subscriptions));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Renew(Guid subscriberId)
        {
            var userId = _userManager.GetUserId(User);
            if (userId is null)
                return RedirectToAction(nameof(Subscriptions));

            var result = await _subscriptions.RenewAsync(
                subscriberId,
                userId,
                CultureInfo.CurrentUICulture.Name);

            if (result.IsSuccess)
            {
                _feedback.SuccessMessage(
                    "lbRenewSubscription",
                    _messages.RenewalConfirmation(result.Value));
            }
            else
            {
                _feedback.Failure(result, "lbNotSave", _messages.Renewal);
            }

            return RedirectToAction(nameof(Subscriptions));
        }

        private static bool IsUpdate(string? id) =>
            !string.IsNullOrWhiteSpace(id) && id != Guid.Empty.ToString();
    }
}
