using System;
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
    public class RentalsController : Controller
    {
        private const string FailureFallbackKey = "msgRentalCreateFailed";

        private readonly RentalAdminService _rentals;
        private readonly RentalErrorMessageLocalizer _messages;
        private readonly FlashPresenter _feedback;
        private readonly UserManager<ApplicationUser> _userManager;

        public RentalsController(
            RentalAdminService rentals,
            RentalErrorMessageLocalizer messages,
            FlashPresenter feedback,
            UserManager<ApplicationUser> userManager)
        {
            _rentals = rentals;
            _messages = messages;
            _feedback = feedback;
            _userManager = userManager;
        }

        public async Task<IActionResult> Rentals(string? filter = null) =>
            View(await _rentals.GetPageAsync(filter));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteRental(Guid Id)
        {
            var result = await _rentals.DeleteAsync(Id);
            _feedback.Report(
                result,
                "lbUpdate",
                "msgRentalDeleted",
                "lbNotUpdate",
                ActionError);
            return RedirectToAction(nameof(Rentals));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateRental(RentalViewModel model)
        {
            var result = await _rentals.CreateAsync(model);
            _feedback.Report(
                result,
                "lbSave",
                "msgRentalCreated",
                "lbNotSave",
                ActionError);
            return RedirectToAction(nameof(Rentals));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReturnBook(RentalViewModel model)
        {
            var result = await _rentals.ReturnAsync(model.RentalId, model.RentalCopyId);
            _feedback.Report(
                result,
                "lbSave",
                "msgRentalReturned",
                "lbNotSave",
                ActionError);
            return RedirectToAction(nameof(Rentals));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExtendRental(RentalViewModel model)
        {
            var result = await _rentals.ExtendAsync(
                model.RentalId,
                model.RentalCopyId,
                model.NewEndDate);
            _feedback.Report(
                result,
                "lbSave",
                "msgRentalExtended",
                "lbNotSave",
                ActionError);
            return RedirectToAction(nameof(Rentals));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PayPenalty(Guid rentalId)
        {
            var result = await _rentals.PayPenaltyAsync(rentalId);
            _feedback.Report(
                result,
                "lbSave",
                "msgRentalPenaltyPaid",
                "lbNotSave",
                ActionError);
            return RedirectToAction(nameof(Rentals));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveRequest(RentalRequestViewModel model)
        {
            var result = await _rentals.ApproveAsync(
                model.RequestId,
                model.SelectedCopyIds,
                _userManager.GetUserId(User));
            _feedback.Report(
                result,
                "lbSave",
                "msgRentalRequestApproved",
                "lbNotSave",
                _messages.AdminRequest);
            return RedirectToAction(nameof(Rentals));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectRequest(RentalRequestViewModel model)
        {
            var result = await _rentals.RejectAsync(
                model.RequestId,
                _userManager.GetUserId(User),
                model.RejectionReason);
            _feedback.Report(
                result,
                "lbUpdate",
                "msgRentalRequestRejected",
                "lbNotUpdate",
                _messages.AdminRequest);
            return RedirectToAction(nameof(Rentals));
        }

        private string ActionError(string? code) => _messages.Action(code, FailureFallbackKey);
    }
}
