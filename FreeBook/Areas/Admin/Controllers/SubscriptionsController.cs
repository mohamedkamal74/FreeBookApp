using System.Globalization;
using FreeBook.Resources;
using FreeBook.Services;
using Infrastructure.Common;
using Infrastructure.Common.Interfaces;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace FreeBook.Areas.Admin.Controllers
{
    [Area(Domin.Entity.Helper.Admin)]
    [Authorize(Roles = "Admin")]
    public class SubscriptionsController : Controller
    {
        private readonly ISubscriptionRepository _serviceSubscription;
        private readonly IServiceRepository<SubscriberDto, SubscriberCommand> _serviceSubscriber;
        private readonly SubscriptionRenewalService _renewalService;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IStringLocalizer<ResourceWeb> _localizer;
        private IFlashMessageService Flash { get; }

        public SubscriptionsController(
            ISubscriptionRepository serviceSubscription,
            IServiceRepository<SubscriberDto, SubscriberCommand> serviceSubscriber,
            SubscriptionRenewalService renewalService,
            UserManager<ApplicationUser> userManager,
            IStringLocalizer<ResourceWeb> localizer,
            IFlashMessageService flash)
        {
            _serviceSubscription = serviceSubscription;
            _serviceSubscriber = serviceSubscriber;
            _renewalService = renewalService;
            _userManager = userManager;
            _localizer = localizer;
            Flash = flash;
        }

        public async Task<IActionResult> Subscriptions(SubscriptionViewModel model, string? filter = null)
        {
            var subsResult = await _serviceSubscription.GetFilteredAsync(filter);
            var subsResult2 = await _serviceSubscriber.GetAllAsync();
            return View(new SubscriptionViewModel
            {
                Subscriptions = subsResult.IsSuccess ? subsResult.Value ?? new List<SubscriptionDto>() : new List<SubscriptionDto>(),
                Subscribers = subsResult2.IsSuccess ? subsResult2.Value ?? new List<SubscriberDto>() : new List<SubscriberDto>(),
                NewSubscription = new NewSubscription()
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteSubscription(Guid Id)
        {
            var result = await _serviceSubscription.DeleteAsync(Id);
            if (result.IsSuccess)
                return RedirectToAction(nameof(Subscriptions));
            return RedirectToAction(nameof(Subscriptions));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(SubscriptionViewModel model)
        {
            var userId = _userManager.GetUserId(User);
            if (userId is null)
                return RedirectToAction(nameof(Subscriptions));

            if (model.NewSubscription.SubscriptionId == null || model.NewSubscription.SubscriptionId == Guid.Empty.ToString())
            {
                // create
                var command = new SubscriptionCommand
                {
                    SubscriberId = model.NewSubscription.SubscriberId,
                    StartDate = model.NewSubscription.StartDate,
                    EndDate = model.NewSubscription.EndDate,
                    CreatedById = userId
                };
                var saveResult = await _serviceSubscription.SaveAsync(command);
                if (saveResult.IsSuccess)
                    Flash.Success(Resources.ResourceWeb.lbSave, Resources.ResourceWeb.lbMsgSavedOk);
                else
                    Flash.Error(Resources.ResourceWeb.lbNotSave, LocalizeSaveError(saveResult.Error?.Code));
            }
            else
            {
                // update
                var existingResult = await _serviceSubscription.FindByIdAsync(Guid.Parse(model.NewSubscription.SubscriptionId));
                if (existingResult.IsSuccess && existingResult.Value is not null)
                {
                    var command = new SubscriptionCommand
                    {
                        SubscriberId = model.NewSubscription.SubscriberId,
                        StartDate = model.NewSubscription.StartDate,
                        EndDate = model.NewSubscription.EndDate,
                        CreatedById = userId
                    };
                    var saveResult = await _serviceSubscription.SaveAsync(command, existingResult.Value.Id);
                    if (saveResult.IsSuccess)
                        Flash.Success(Resources.ResourceWeb.lbUpdate, Resources.ResourceWeb.lbMsgUpdatedOk);
                    else
                        Flash.Error(Resources.ResourceWeb.lbNotUpdate, LocalizeSaveError(saveResult.Error?.Code));
                }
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

            var result = await _renewalService.RenewAsync(
                subscriberId,
                userId,
                CultureInfo.CurrentUICulture.Name);

            if (result.IsSuccess && result.Value is not null)
            {
                var renewedDays = Math.Max(
                    1,
                    (int)Math.Round((result.Value.EndDate - result.Value.StartDate).TotalDays));
                Flash.Success(
                    Resources.ResourceWeb.lbRenewSubscription,
                    string.Format(Resources.ResourceWeb.msgSubscriptionRenewed, renewedDays));
            }
            else
            {
                var errorMsg = result.Error?.Code == "STALE_REQUEST"
                    ? Resources.ResourceWeb.msgSubscriptionRenewalConflict
                    : Resources.ResourceWeb.msgSubscriptionRenewalFailed;
                Flash.Error(Resources.ResourceWeb.lbNotSave, errorMsg);
            }

            return RedirectToAction(nameof(Subscriptions));
        }

        private string LocalizeSaveError(string? code) => code switch
        {
            "INVALID_SUBSCRIBER" or "SUBSCRIBER_NOT_FOUND" =>
                _localizer["msgSubscriptionSubscriberMissing"].Value,
            "INVALID_DATE_RANGE" => _localizer["msgSubscriptionInvalidDate"].Value,
            _ => Resources.ResourceWeb.lbMsgNotSavedOk
        };
    }
}
