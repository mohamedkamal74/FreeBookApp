using System;
using System.Collections.Generic;
using System.Linq;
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
        private readonly IMemberNotificationService _notifications;
        private readonly FlashPresenter _feedback;
        private readonly RentalErrorMessageLocalizer _messages;

        public RentalAdminService(
            IRentalRepository rentals,
            IRentalRequestRepository rentalRequests,
            IServiceRepository<SubscriberDto, SubscriberCommand> subscribers,
            IServiceRepository<BookCopyDto, BookCopyCommand> bookCopies,
            IMemberNotificationService notifications,
            FlashPresenter feedback,
            RentalErrorMessageLocalizer messages)
        {
            _rentals = rentals;
            _rentalRequests = rentalRequests;
            _subscribers = subscribers;
            _bookCopies = bookCopies;
            _notifications = notifications;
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

            if (result.IsSuccess && result.Value != Guid.Empty)
                await NotifyRentalAsync(result.Value, approved: false);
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

            if (result.IsSuccess && rentalId != Guid.Empty && copyId != Guid.Empty)
                await NotifyReturnedAsync(rentalId, copyId);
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

            if (result.IsSuccess && rentalId != Guid.Empty && copyId != Guid.Empty)
            {
                var requestedEndDate = DateTime.SpecifyKind(
                    newEndDate.Date.AddDays(1).AddTicks(-1),
                    DateTimeKind.Utc);
                await NotifyExtendedAsync(rentalId, copyId, requestedEndDate);
            }
        }

        public async Task PayPenaltyAsync(Guid rentalId)
        {
            var result = await _rentals.PayPenaltyAsync(rentalId);
            _feedback.Report(result, "lbSave", "msgRentalPenaltyPaid", "lbNotSave", ActionError);
        }

        public async Task ApproveAsync(Guid requestId, Guid[]? copyIds, string? adminUserId)
        {
            Result<Guid?> result;
            if (requestId == Guid.Empty || copyIds is null || copyIds.Length == 0)
            {
                result = Result.Failure<Guid?>(ErrorCodes.RequestSelectCopy, "Select at least one copy");
            }
            else
            {
                result = await _rentalRequests.ApproveAsync(requestId, copyIds, adminUserId);
            }

            _feedback.Report(result, "lbSave", "msgRentalRequestApproved", "lbNotSave", AdminError);

            if (result.IsSuccess && result.Value is Guid rentalId && rentalId != Guid.Empty)
                await NotifyRentalAsync(rentalId, approved: true);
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

            if (result.IsSuccess && requestId != Guid.Empty)
                await NotifyRejectedAsync(requestId);
        }

        private async Task<Result<Guid>> EvaluateCreateAsync(RentalViewModel model)
        {
            var input = model?.NewRental ?? new NewRental();
            var selectedCopyIds = model?.SelectedCopyIds ?? Array.Empty<Guid>();

            if (input.SubscriberId == Guid.Empty)
                return Result.Failure<Guid>(ErrorCodes.SubscriberRequired, "Select a subscriber");

            if (selectedCopyIds.Length == 0)
                return Result.Failure<Guid>(
                    $"{ErrorCodes.RulePrefix}{RentalRuleError.NoCopiesSelected}",
                    "Select at least one copy");

            if (selectedCopyIds.Length > (int)RentalsConfigurations.MaxAllowedCopies)
                return Result.Failure<Guid>(ErrorCodes.TooManyCopies, "Too many copies selected");

            var subscriberResult = await _subscribers.FindByIdAsync(input.SubscriberId);
            if (!subscriberResult.IsSuccess || subscriberResult.Value is null)
                return Result.Failure<Guid>(ErrorCodes.SubscriberUnavailable, "Subscriber is unavailable");

            var copiesResult = await _bookCopies.GetAllAsync();
            if (!copiesResult.IsSuccess)
                return Result.Failure<Guid>(ErrorCodes.CopiesLoadFailed, "Failed to load book copies");

            var rule = RentalRules.BuildCommand(
                subscriberResult.Value,
                selectedCopyIds,
                copiesResult.Value ?? new List<BookCopyDto>());
            if (!rule.IsSuccess)
                return Result.Failure<Guid>(
                    $"{ErrorCodes.RulePrefix}{rule.Error}",
                    rule.Error.ToString());

            var createResult = await _rentals.CreateForAdminAsync(rule.Command!);
            return createResult.IsSuccess
                ? Result.Success(createResult.Value)
                : Result.Failure<Guid>(createResult.Error!);
        }

        /// <summary>
        /// Reloads the rental with its copies so the member is told the exact copy and
        /// due date the database actually stored, not the dates the form proposed.
        /// </summary>
        private async Task NotifyRentalAsync(Guid rentalId, bool approved)
        {
            var rental = await _rentals.FindByIdAsync(rentalId);
            if (!rental.IsSuccess || rental.Value is null)
                return;

            var subscriber = await FindSubscriberAsync(rental.Value.SubscriberId);
            if (subscriber is null)
                return;

            foreach (var copy in rental.Value.RentalCopies)
            {
                var bookTitle = copy.BookCopy?.Book?.Name ?? string.Empty;
                var serial = copy.BookCopy?.SerialNumber ?? 0;

                if (approved)
                {
                    await _notifications.RentalApprovedAsync(
                        subscriber, rentalId, copy.BookCopyId, bookTitle, serial, copy.EndDate);
                }
                else
                {
                    await _notifications.RentalCreatedAsync(
                        subscriber, rentalId, copy.BookCopyId, bookTitle, serial, copy.EndDate);
                }
            }
        }

        private async Task NotifyReturnedAsync(Guid rentalId, Guid copyId)
        {
            var rental = await _rentals.FindByIdAsync(rentalId);
            if (!rental.IsSuccess || rental.Value is null)
                return;

            var copy = rental.Value.RentalCopies.FirstOrDefault(x => x.BookCopyId == copyId);
            if (copy is null)
                return;

            var subscriber = await FindSubscriberAsync(rental.Value.SubscriberId);
            if (subscriber is null)
                return;

            await _notifications.RentalReturnedAsync(
                subscriber,
                rentalId,
                copyId,
                copy.BookCopy?.Book?.Name ?? string.Empty,
                copy.ReturnDate ?? DateTime.UtcNow,
                rental.Value.TotalFine ?? 0m);
        }

        private async Task NotifyExtendedAsync(Guid rentalId, Guid copyId, DateTime newEndDate)
        {
            var rental = await _rentals.FindByIdAsync(rentalId);
            if (!rental.IsSuccess || rental.Value is null)
                return;

            var copy = rental.Value.RentalCopies.FirstOrDefault(x => x.BookCopyId == copyId);
            if (copy is null)
                return;

            var subscriber = await FindSubscriberAsync(rental.Value.SubscriberId);
            if (subscriber is null)
                return;

            await _notifications.RentalExtendedAsync(
                subscriber,
                rentalId,
                copyId,
                copy.BookCopy?.Book?.Name ?? string.Empty,
                copy.EndDate > newEndDate ? copy.EndDate : newEndDate);
        }

        private async Task NotifyRejectedAsync(Guid requestId)
        {
            var request = await _rentalRequests.FindByIdAsync(requestId);
            if (!request.IsSuccess || request.Value is null)
                return;

            var subscriber = await FindSubscriberAsync(request.Value.SubscriberId);
            if (subscriber is null)
                return;

            await _notifications.RentalRejectedAsync(
                subscriber, requestId, request.Value.BookTitle, request.Value.RejectionReason);
        }

        private async Task<SubscriberDto?> FindSubscriberAsync(Guid subscriberId)
        {
            var result = await _subscribers.FindByIdAsync(subscriberId);
            return result.IsSuccess ? result.Value : null;
        }

        private string ActionError(string? code) => _messages.Action(code, FailureFallbackKey);

        private string AdminError(string? code) => _messages.AdminRequest(code);
    }
}
