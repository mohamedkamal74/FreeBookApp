using System;
using System.Globalization;
using System.Threading.Tasks;
using Domin.Entity;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.Controllers
{
    /// <summary>
    /// Self-service ordering, rental management, and subscription renewal. Every
    /// mutation is scoped to the signed-in Identity user; the application service
    /// performs the use-case work and the repositories enforce the membership link.
    /// </summary>
    [Authorize(Roles = "User")]
    public sealed class MemberController : Controller
    {
        private const string ActionFallbackKey = "msgOrderFailed";

        private readonly MemberPortalService _portal;
        private readonly MemberNotificationInboxService _inbox;
        private readonly MembershipService _membership;
        private readonly MembershipErrorMessageLocalizer _membershipMessages;
        private readonly RentalErrorMessageLocalizer _rentalMessages;
        private readonly SubscriptionErrorMessageLocalizer _subscriptionMessages;
        private readonly FlashPresenter _feedback;
        private readonly UserManager<ApplicationUser> _userManager;

        public MemberController(
            MemberPortalService portal,
            MemberNotificationInboxService inbox,
            MembershipService membership,
            MembershipErrorMessageLocalizer membershipMessages,
            RentalErrorMessageLocalizer rentalMessages,
            SubscriptionErrorMessageLocalizer subscriptionMessages,
            FlashPresenter feedback,
            UserManager<ApplicationUser> userManager)
        {
            _portal = portal;
            _inbox = inbox;
            _membership = membership;
            _membershipMessages = membershipMessages;
            _rentalMessages = rentalMessages;
            _subscriptionMessages = subscriptionMessages;
            _feedback = feedback;
            _userManager = userManager;
        }

        public async Task<IActionResult> Orders(Guid? bookId = null, [FromQuery] CatalogQuery? query = null)
        {
            var userId = CurrentUserId();
            return userId is null
                ? LoginRedirect()
                : View(await _portal.GetOrdersAsync(userId, bookId, query));
        }

        public async Task<IActionResult> Membership()
        {
            var userId = CurrentUserId();
            if (userId is null)
                return LoginRedirect();

            var model = await _membership.GetMemberPageAsync(userId);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Membership(
            [Bind(Prefix = "Request")] MembershipRequestForm model)
        {
            var userId = CurrentUserId();
            if (userId is null)
                return LoginRedirect();

            if (!ModelState.IsValid)
            {
                var invalidPage = await _membership.GetMemberPageAsync(userId);
                invalidPage.Request = model;
                return View(invalidPage);
            }

            var result = await _membership.SubmitAsync(userId, model);
            if (!result.IsSuccess)
            {
                _feedback.Failure(
                    result,
                    "lbNotSave",
                    _membershipMessages.Submit);
                var page = await _membership.GetMemberPageAsync(userId);
                page.Request = model;
                return View(page);
            }

            _feedback.Success("lbSave", "msgMembershipSubmitted");
            return RedirectToAction(nameof(Membership));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestBook(MemberOrderCommand command)
        {
            var userId = CurrentUserId();
            if (userId is null)
                return LoginRedirect();

            var result = await _portal.RequestBookAsync(userId, command);
            _feedback.Report(
                result,
                "lbSave",
                "msgOrderCreated",
                "lbNotSave",
                _rentalMessages.MemberRequest);
            return RedirectToAction(nameof(Orders));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelRequest(MemberRequestAction command)
        {
            var userId = CurrentUserId();
            if (userId is null)
                return LoginRedirect();

            var result = await _portal.CancelRequestAsync(userId, command);
            _feedback.Report(
                result,
                "lbUpdate",
                "msgOrderCancelled",
                "lbNotUpdate",
                _rentalMessages.MemberRequest);
            return RedirectToAction(nameof(Orders));
        }

        public async Task<IActionResult> MyRentals()
        {
            var userId = CurrentUserId();
            return userId is null
                ? LoginRedirect()
                : View(await _portal.GetRentalsAsync(userId));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReturnCopy(MemberRentalAction command)
        {
            var userId = CurrentUserId();
            if (userId is null)
                return LoginRedirect();

            var result = await _portal.ReturnCopyAsync(userId, command);
            _feedback.Report(
                result,
                "lbSave",
                "msgRentalReturned",
                "lbNotSave",
                ActionError);
            return RedirectToAction(nameof(MyRentals));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExtendCopy(MemberRentalAction command)
        {
            var userId = CurrentUserId();
            if (userId is null)
                return LoginRedirect();

            var result = await _portal.ExtendCopyAsync(userId, command);
            _feedback.Report(
                result,
                "lbUpdate",
                "msgRentalExtended",
                "lbNotUpdate",
                ActionError);
            return RedirectToAction(nameof(MyRentals));
        }

        public async Task<IActionResult> Subscriptions()
        {
            var userId = CurrentUserId();
            if (userId is null)
                return LoginRedirect();

            var result = await _portal.GetSubscriptionsAsync(userId);
            if (!result.IsSuccess || result.Value is null)
            {
                _feedback.Failure(result, "lbNotSave", _rentalMessages.MemberRequest);
                return RedirectToAction(nameof(Orders));
            }

            return View(result.Value);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RenewSubscription()
        {
            var userId = CurrentUserId();
            if (userId is null)
                return LoginRedirect();

            var result = await _portal.RenewAsync(
                userId,
                CultureInfo.CurrentUICulture.Name);

            if (result.IsSuccess && result.Value is not null)
            {
                var renewedDays = Math.Max(
                    1,
                    (int)Math.Round((result.Value.EndDate - result.Value.StartDate).TotalDays));
                _feedback.SuccessMessage(
                    "lbRenewSubscription",
                    _subscriptionMessages.RenewalConfirmation(renewedDays));
            }
            else
            {
                _feedback.Failure(result, "lbNotSave", _subscriptionMessages.Renewal);
            }

            return RedirectToAction(nameof(Subscriptions));
        }

        public async Task<IActionResult> Notifications()
        {
            var userId = CurrentUserId();
            return userId is null
                ? LoginRedirect()
                : View(await _inbox.GetAsync(userId));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkNotificationRead(Guid id)
        {
            var userId = CurrentUserId();
            if (userId is null)
                return LoginRedirect();

            await _inbox.MarkReadAsync(id, userId);
            return RedirectToAction(nameof(Notifications));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllNotificationsRead()
        {
            var userId = CurrentUserId();
            if (userId is null)
                return LoginRedirect();

            await _inbox.MarkAllReadAsync(userId);
            return RedirectToAction(nameof(Notifications));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteReadNotifications()
        {
            var userId = CurrentUserId();
            if (userId is null)
                return LoginRedirect();

            await _inbox.DeleteReadAsync(userId);
            return RedirectToAction(nameof(Notifications));
        }

        private string? CurrentUserId() => _userManager.GetUserId(User);

        private string ActionError(string? code) => _rentalMessages.Action(code, ActionFallbackKey);

        private IActionResult LoginRedirect() =>
            RedirectToAction("Login", "Accounts", new { area = Helper.Admin });
    }
}
