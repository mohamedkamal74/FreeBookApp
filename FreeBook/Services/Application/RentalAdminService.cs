using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Common;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Use-case orchestration for the admin rentals screen. The controller only
    /// binds input and redirects; validation order, error-code mapping and the
    /// flash message each outcome produces live here.
    /// </summary>
    public sealed class RentalAdminService
    {
        private const string FailureFallbackKey = "msgRentalCreateFailed";

        private readonly IRentalRepository _rentals;
        private readonly IRentalRequestRepository _rentalRequests;
        private readonly IServiceRepository<SubscriberDto, SubscriberCommand> _subscribers;
        private readonly IServiceRepository<BookCopyDto, BookCopyCommand> _bookCopies;
        private readonly FlashPresenter _feedback;
        private readonly RentalErrorMessageLocalizer _messages;

        public RentalAdminService(
            IRentalRepository rentals,
            IRentalRequestRepository rentalRequests,
            IServiceRepository<SubscriberDto, SubscriberCommand> subscribers,
            IServiceRepository<BookCopyDto, BookCopyCommand> bookCopies,
            FlashPresenter feedback,
            RentalErrorMessageLocalizer messages)
        {
            _rentals = rentals;
            _rentalRequests = rentalRequests;
            _subscribers = subscribers;
            _bookCopies = bookCopies;
            _feedback = feedback;
            _messages = messages;
        }

        public async Task<RentalViewModel> GetPageAsync(string? filter = null)
        {
            var rentalsResult = await _rentals.GetFilteredAsync(filter);
            var subscribersResult = await _subscribers.GetAllAsync();
            var copiesResult = await _bookCopies.GetAllAsync();
            var pendingResult = await _rentalRequests.GetPendingAsync();

            return new RentalViewModel
            {
                Rentals = rentalsResult.IsSuccess
                    ? rentalsResult.Value ?? new List<RentalDto>()
                    : new List<RentalDto>(),
                Subscribers = subscribersResult.IsSuccess
                    ? subscribersResult.Value ?? new List<SubscriberDto>()
                    : new List<SubscriberDto>(),
                AvailableCopies = copiesResult.IsSuccess
                    ? copiesResult.Value ?? new List<BookCopyDto>()
                    : new List<BookCopyDto>(),
                PendingRequests = pendingResult.IsSuccess
                    ? pendingResult.Value ?? new List<RentalRequestDto>()
                    : new List<RentalRequestDto>(),
                NewRental = new NewRental()
            };
        }

        public async Task DeleteAsync(Guid rentalId)
        {
            var result = await _rentals.DeleteAsync(rentalId);
            _feedback.Report(result, "lbUpdate", "msgRentalDeleted", "lbNotUpdate", ActionError);
        }

        public async Task CreateAsync(RentalViewModel model)
        {
            var result = await EvaluateCreateAsync(model);
            _feedback.Report(result, "lbSave", "msgRentalCreated", "lbNotSave", ActionError);
        }

        public async Task ReturnAsync(Guid rentalId, Guid copyId)
        {
            Result result;
            if (rentalId == Guid.Empty || copyId == Guid.Empty)
            {
                result = Result.Failure(ErrorCodes.InvalidCopy, "Invalid rental copy");
            }
            else
            {
                result = await _rentals.ReturnCopyAsync(rentalId, copyId, returnedOnUtc: DateTime.UtcNow);
            }

            _feedback.Report(result, "lbSave", "msgRentalReturned", "lbNotSave", ActionError);
        }

        public async Task ExtendAsync(Guid rentalId, Guid copyId, DateTime newEndDate)
        {
            Result result;
            if (rentalId == Guid.Empty || copyId == Guid.Empty)
            {
                result = Result.Failure(ErrorCodes.InvalidCopy, "Invalid rental copy");
            }
            else
            {
                var requestedEndDate = DateTime.SpecifyKind(
                    newEndDate.Date.AddDays(1).AddTicks(-1),
                    DateTimeKind.Utc);
                result = await _rentals.ExtendCopyAsync(rentalId, copyId, requestedEndDate);
            }

            _feedback.Report(result, "lbSave", "msgRentalExtended", "lbNotSave", ActionError);
        }

        public async Task PayPenaltyAsync(Guid rentalId)
        {
            var result = await _rentals.PayPenaltyAsync(rentalId);
            _feedback.Report(result, "lbSave", "msgRentalPenaltyPaid", "lbNotSave", ActionError);
        }

        public async Task ApproveAsync(Guid requestId, Guid[]? copyIds, string? adminUserId)
        {
            Result result;
            if (requestId == Guid.Empty || copyIds is null || copyIds.Length == 0)
            {
                result = Result.Failure(ErrorCodes.RequestSelectCopy, "Select at least one copy");
            }
            else
            {
                result = await _rentalRequests.ApproveAsync(requestId, copyIds, adminUserId);
            }

            _feedback.Report(result, "lbSave", "msgRentalRequestApproved", "lbNotSave", AdminError);
        }

        public async Task RejectAsync(Guid requestId, string? adminUserId, string? reason)
        {
            Result result;
            if (requestId == Guid.Empty)
            {
                result = Result.Failure(ErrorCodes.NotFound, "Rental request not found");
            }
            else
            {
                result = await _rentalRequests.RejectAsync(requestId, adminUserId, reason);
            }

            _feedback.Report(result, "lbUpdate", "msgRentalRequestRejected", "lbNotUpdate", AdminError);
        }

        private async Task<Result> EvaluateCreateAsync(RentalViewModel model)
        {
            var input = model?.NewRental ?? new NewRental();
            var selectedCopyIds = model?.SelectedCopyIds ?? Array.Empty<Guid>();

            if (input.SubscriberId == Guid.Empty)
                return Result.Failure(ErrorCodes.SubscriberRequired, "Select a subscriber");

            if (selectedCopyIds.Length == 0)
                return Result.Failure(
                    $"{ErrorCodes.RulePrefix}{RentalRuleError.NoCopiesSelected}",
                    "Select at least one copy");

            if (selectedCopyIds.Length > (int)RentalsConfigurations.MaxAllowedCopies)
                return Result.Failure(ErrorCodes.TooManyCopies, "Too many copies selected");

            var subscriberResult = await _subscribers.FindByIdAsync(input.SubscriberId);
            if (!subscriberResult.IsSuccess || subscriberResult.Value is null)
                return Result.Failure(ErrorCodes.SubscriberUnavailable, "Subscriber is unavailable");

            var copiesResult = await _bookCopies.GetAllAsync();
            if (!copiesResult.IsSuccess)
                return Result.Failure(ErrorCodes.CopiesLoadFailed, "Failed to load book copies");

            var rule = RentalRules.BuildCommand(
                subscriberResult.Value,
                selectedCopyIds,
                copiesResult.Value ?? new List<BookCopyDto>());
            if (!rule.IsSuccess)
                return Result.Failure(
                    $"{ErrorCodes.RulePrefix}{rule.Error}",
                    rule.Error.ToString());

            var createResult = await _rentals.CreateForAdminAsync(rule.Command!);
            return createResult.IsSuccess
                ? Result.Success()
                : Result.Failure(createResult.Error!);
        }

        private string ActionError(string? code) => _messages.Action(code, FailureFallbackKey);

        private string AdminError(string? code) => _messages.AdminRequest(code);
    }
}
