using FreeBook.Resources;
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
    public class RentalsController : Controller
    {
        private readonly IRentalRepository _serviceRental;
        private readonly IRentalRequestRepository _serviceRentalRequest;
        private readonly IServiceRepository<SubscriberDto, SubscriberCommand> _serviceSubscriber;
        private readonly IServiceRepository<BookCopyDto, BookCopyCommand> _serviceBookCopy;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IStringLocalizer<ResourceWeb> _localizer;
        private IFlashMessageService Flash { get; }

        public RentalsController(
            IRentalRepository serviceRental,
            IRentalRequestRepository serviceRentalRequest,
            IServiceRepository<SubscriberDto, SubscriberCommand> serviceSubscriber,
            IServiceRepository<BookCopyDto, BookCopyCommand> serviceBookCopy,
            UserManager<ApplicationUser> userManager,
            IStringLocalizer<ResourceWeb> localizer,
            IFlashMessageService flash)
        {
            _serviceRental = serviceRental;
            _serviceRentalRequest = serviceRentalRequest;
            _serviceSubscriber = serviceSubscriber;
            _serviceBookCopy = serviceBookCopy;
            _userManager = userManager;
            _localizer = localizer;
            Flash = flash;
        }

        public async Task<IActionResult> Rentals(RentalViewModel model, string? filter = null)
        {
            var rentalsResult = await _serviceRental.GetFilteredAsync(filter);
            var subsResult = await _serviceSubscriber.GetAllAsync();
            var copiesResult = await _serviceBookCopy.GetAllAsync();
            var pendingResult = await _serviceRentalRequest.GetPendingAsync();
            return View(new RentalViewModel
            {
                Rentals = rentalsResult.IsSuccess ? rentalsResult.Value ?? new List<RentalDto>() : new List<RentalDto>(),
                Subscribers = subsResult.IsSuccess ? subsResult.Value ?? new List<SubscriberDto>() : new List<SubscriberDto>(),
                AvailableCopies = copiesResult.IsSuccess ? copiesResult.Value ?? new List<BookCopyDto>() : new List<BookCopyDto>(),
                PendingRequests = pendingResult.IsSuccess ? pendingResult.Value ?? new List<RentalRequestDto>() : new List<RentalRequestDto>(),
                NewRental = new NewRental()
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteRental(Guid Id)
        {
            var result = await _serviceRental.DeleteAsync(Id);
            if (result.IsSuccess)
                Flash.Success(Resources.ResourceWeb.lbUpdate, _localizer["msgRentalDeleted"]);
            else
                Flash.Error(Resources.ResourceWeb.lbNotUpdate, LocalizeRentalActionError(result.Error?.Code));

            return RedirectToAction(nameof(Rentals));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateRental(RentalViewModel model)
        {
            var userId = _userManager.GetUserId(User);
            if (userId is null)
                return RedirectToAction(nameof(Rentals));

            if (model.NewRental.SubscriberId == Guid.Empty)
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgRentalSelectSubscriber"]);
                return RedirectToAction(nameof(Rentals));
            }

            if (model.SelectedCopyIds == null || model.SelectedCopyIds.Length == 0)
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgRentalSelectCopy"]);
                return RedirectToAction(nameof(Rentals));
            }

            if (model.SelectedCopyIds.Length > (int)Domin.Entity.RentalsConfigurations.MaxAllowedCopies)
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, string.Format(_localizer["msgRentalMaxCopies"], (int)Domin.Entity.RentalsConfigurations.MaxAllowedCopies));
                return RedirectToAction(nameof(Rentals));
            }

            var subscriberResult = await _serviceSubscriber.FindByIdAsync(model.NewRental.SubscriberId);
            if (!subscriberResult.IsSuccess || subscriberResult.Value is null)
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgRentalSubscriberUnavailable"]);
                return RedirectToAction(nameof(Rentals));
            }

            // Check available copies
            var copiesResult = await _serviceBookCopy.GetAllAsync();
            if (!copiesResult.IsSuccess)
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgRentalCopiesLoadFailed"]);
                return RedirectToAction(nameof(Rentals));
            }

            var availableCopies = copiesResult.Value ?? new List<BookCopyDto>();
            var rule = RentalRules.BuildCommand(subscriberResult.Value, model.SelectedCopyIds, availableCopies);
            if (!rule.IsSuccess)
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, LocalizeRentalRule(rule.Error));
                return RedirectToAction(nameof(Rentals));
            }

            var createResult = await _serviceRental.CreateForAdminAsync(rule.Command!);
            if (createResult.IsSuccess)
                Flash.Success(Resources.ResourceWeb.lbSave, _localizer["msgRentalCreated"]);
            else
                Flash.Error(Resources.ResourceWeb.lbNotSave, LocalizeRentalActionError(createResult.Error?.Code));

            return RedirectToAction(nameof(Rentals));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReturnBook(RentalViewModel model)
        {
            if (model.RentalId == Guid.Empty || model.RentalCopyId == Guid.Empty)
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgRentalInvalidCopy"]);
                return RedirectToAction(nameof(Rentals));
            }

            var result = await _serviceRental.ReturnCopyAsync(
                model.RentalId,
                model.RentalCopyId,
                returnedOnUtc: DateTime.UtcNow);
            if (result.IsSuccess)
                Flash.Success(Resources.ResourceWeb.lbSave, _localizer["msgRentalReturned"]);
            else
                Flash.Error(Resources.ResourceWeb.lbNotSave, LocalizeRentalActionError(result.Error?.Code));

            return RedirectToAction(nameof(Rentals));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExtendRental(RentalViewModel model)
        {
            if (model.RentalId == Guid.Empty || model.RentalCopyId == Guid.Empty)
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgRentalInvalidCopy"]);
                return RedirectToAction(nameof(Rentals));
            }

            var requestedEndDate = DateTime.SpecifyKind(
                model.NewEndDate.Date.AddDays(1).AddTicks(-1),
                DateTimeKind.Utc);
            var result = await _serviceRental.ExtendCopyAsync(
                model.RentalId,
                model.RentalCopyId,
                requestedEndDate);
            if (result.IsSuccess)
                Flash.Success(Resources.ResourceWeb.lbSave, _localizer["msgRentalExtended"]);
            else
                Flash.Error(Resources.ResourceWeb.lbNotSave, LocalizeRentalActionError(result.Error?.Code));

            return RedirectToAction(nameof(Rentals));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PayPenalty(Guid rentalId)
        {
            var result = await _serviceRental.PayPenaltyAsync(rentalId);
            if (result.IsSuccess)
                Flash.Success(Resources.ResourceWeb.lbSave, _localizer["msgRentalPenaltyPaid"]);
            else
                Flash.Error(Resources.ResourceWeb.lbNotSave, LocalizeRentalActionError(result.Error?.Code));

            return RedirectToAction(nameof(Rentals));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveRequest(RentalRequestViewModel model)
        {
            if (model.RequestId == Guid.Empty || model.SelectedCopyIds is null || model.SelectedCopyIds.Length == 0)
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgRentalRequestSelectCopy"]);
                return RedirectToAction(nameof(Rentals));
            }

            var result = await _serviceRentalRequest.ApproveAsync(
                model.RequestId,
                model.SelectedCopyIds,
                _userManager.GetUserId(User));
            if (result.IsSuccess)
                Flash.Success(Resources.ResourceWeb.lbSave, _localizer["msgRentalRequestApproved"]);
            else
                Flash.Error(Resources.ResourceWeb.lbNotSave, LocalizeRequestError(result.Error?.Code));

            return RedirectToAction(nameof(Rentals));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectRequest(RentalRequestViewModel model)
        {
            if (model.RequestId == Guid.Empty)
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgRentalRequestNotFound"]);
                return RedirectToAction(nameof(Rentals));
            }

            var result = await _serviceRentalRequest.RejectAsync(
                model.RequestId,
                _userManager.GetUserId(User),
                model.RejectionReason);
            if (result.IsSuccess)
                Flash.Success(Resources.ResourceWeb.lbUpdate, _localizer["msgRentalRequestRejected"]);
            else
                Flash.Error(Resources.ResourceWeb.lbNotUpdate, LocalizeRequestError(result.Error?.Code));

            return RedirectToAction(nameof(Rentals));
        }

        private string LocalizeRentalRule(RentalRuleError error) => error switch
        {
            RentalRuleError.SubscriberNotFound or RentalRuleError.SubscriberBlacklisted =>
                _localizer["msgRentalSubscriberUnavailable"].Value,
            RentalRuleError.NoActiveSubscription => _localizer["msgRentalNoActiveSubscription"].Value,
            RentalRuleError.NoCopiesSelected => _localizer["msgRentalSelectCopy"].Value,
            RentalRuleError.TooManyCopies => string.Format(
                _localizer["msgRentalMaxCopies"].Value,
                (int)Domin.Entity.RentalsConfigurations.MaxAllowedCopies),
            RentalRuleError.CopyUnavailable => _localizer["msgRentalCopyUnavailable"].Value,
            RentalRuleError.DurationExceeded => string.Format(
                _localizer["msgRentalMaxDuration"].Value,
                (int)Domin.Entity.RentalsConfigurations.MaxRentalDuration),
            _ => _localizer["msgRentalCreateFailed"].Value
        };

        private string LocalizeRequestError(string? code)
        {
            if (code?.StartsWith("RULE_", StringComparison.Ordinal) == true &&
                Enum.TryParse<RentalRuleError>(code["RULE_".Length..], out var ruleError))
            {
                return LocalizeRentalRule(ruleError);
            }

            return code switch
            {
                "NOT_FOUND" or "INVALID_REQUEST" or "INVALID_STATUS" => _localizer["msgRentalRequestNotFound"].Value,
                "COPY_BOOK_MISMATCH" or "COPY_UNAVAILABLE" => _localizer["msgRentalCopyUnavailable"].Value,
                "COPY_CHANGED" => _localizer["msgRentalCopyChanged"].Value,
                "STALE_REQUEST" => _localizer["msgRentalStaleRequest"].Value,
                "BOOK_UNAVAILABLE" => _localizer["msgRentalBookUnavailable"].Value,
                "SUBSCRIBER_UNLINKED" or "SUBSCRIBER_NOT_FOUND" =>
                    _localizer["msgRentalSubscriberUnlinked"].Value,
                "ACTIVE_COPIES" => _localizer["msgRentalActiveCopies"].Value,
                "DUPLICATE_PENDING" => _localizer["msgRentalRequestDuplicate"].Value,
                _ => _localizer["msgRentalRequestApproveFailed"].Value
            };
        }

        private string LocalizeRentalActionError(string? code)
        {
            if (code?.StartsWith("RULE_", StringComparison.Ordinal) == true &&
                Enum.TryParse<RentalRuleError>(code["RULE_".Length..], out var ruleError))
            {
                return LocalizeRentalRule(ruleError);
            }

            return code switch
            {
                "INVALID_COPY" or "COPY_NOT_FOUND" => _localizer["msgRentalInvalidCopy"].Value,
                "ALREADY_RETURNED" => _localizer["msgRentalCopyAlreadyReturned"].Value,
                "COPY_CHANGED" => _localizer["msgRentalCopyChanged"].Value,
                "STALE_REQUEST" => _localizer["msgRentalStaleRequest"].Value,
                "BOOK_UNAVAILABLE" => _localizer["msgRentalBookUnavailable"].Value,
                "SUBSCRIBER_UNLINKED" or "SUBSCRIBER_NOT_FOUND" =>
                    _localizer["msgRentalSubscriberUnlinked"].Value,
                "ACTIVE_COPIES" => _localizer["msgRentalActiveCopies"].Value,
                "MAX_DURATION_REACHED" => _localizer["msgRentalMaxDurationReached"].Value,
                "INVALID_END_DATE" => _localizer["msgRentalEndDateInvalid"].Value,
                "OVERDUE" => _localizer["msgRentalOverdue"].Value,
                "NO_PENALTY" => _localizer["msgRentalNoPenalty"].Value,
                "NOT_FOUND" => _localizer["msgRentalNotFound"].Value,
                "USER_REQUIRED" => _localizer["msgOrderNotLinked"].Value,
                _ => _localizer["msgRentalCreateFailed"].Value
            };
        }
    }
}
