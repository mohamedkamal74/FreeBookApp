using System;
using System.Threading.Tasks;
using FreeBook.Services.Application;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.Areas.Admin.Controllers
{
    /// <summary>
    /// Admin review queue for self-service membership applications. Approval creates
    /// the linked subscriber and its first subscription in one write.
    /// </summary>
    [Area(Domin.Entity.Helper.Admin)]
    [Authorize(Roles = "Admin")]
    public class MembershipRequestsController : Controller
    {
        private readonly MembershipService _membership;
        private readonly MembershipErrorMessageLocalizer _messages;
        private readonly FlashPresenter _feedback;

        public MembershipRequestsController(
            MembershipService membership,
            MembershipErrorMessageLocalizer messages,
            FlashPresenter feedback)
        {
            _membership = membership;
            _messages = messages;
            _feedback = feedback;
        }

        public async Task<IActionResult> MembershipRequests(string? status = null)
        {
            var selected = status is not null && Enum.TryParse<MembershipRequestStatusDto>(status, out var parsed)
                ? (MembershipRequestStatusDto?)parsed
                : null;
            return View(await _membership.GetAdminPageAsync(selected));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Approve(Guid requestId, MembershipApprovalCommand command)
        {
            if (!ModelState.IsValid)
            {
                var page = await _membership.GetAdminPageAsync();
                page.Approval = command;
                return View("MembershipRequests", page);
            }

            var userId = CurrentUserId;
            var result = await _membership.ApproveAsync(requestId, command, userId);
            if (!result.IsSuccess)
            {
                _feedback.Failure(result, "lbNotSave", _messages.Review);
            }
            else
            {
                _feedback.Success("lbSave", "msgMembershipApproved");
            }

            return RedirectToAction(nameof(MembershipRequests));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reject(Guid requestId, MembershipRejectionCommand command)
        {
            if (!ModelState.IsValid)
            {
                var page = await _membership.GetAdminPageAsync();
                return View("MembershipRequests", page);
            }

            var userId = CurrentUserId;
            var result = await _membership.RejectAsync(requestId, command, userId);
            if (!result.IsSuccess)
            {
                _feedback.Failure(result, "lbNotSave", _messages.Review);
            }
            else
            {
                _feedback.Success("lbSave", "msgMembershipRejected");
            }

            return RedirectToAction(nameof(MembershipRequests));
        }

        private string? CurrentUserId =>
            User.FindFirst("sub")?.Value ??
            User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
    }
}
