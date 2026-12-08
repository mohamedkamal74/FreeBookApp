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
    /// binds input, calls one method here and reports the result; validation order
    /// and the messages each failure maps to stay unchanged.
    /// </summary>
    public sealed class RentalAdminService
    {
        private readonly IRentalRepository _rentals;
        private readonly IRentalRequestRepository _rentalRequests;
        private readonly IServiceRepository<SubscriberDto, SubscriberCommand> _subscribers;
        private readonly IServiceRepository<BookCopyDto, BookCopyCommand> _bookCopies;

        public RentalAdminService(
            IRentalRepository rentals,
            IRentalRequestRepository rentalRequests,
            IServiceRepository<SubscriberDto, SubscriberCommand> subscribers,
            IServiceRepository<BookCopyDto, BookCopyCommand> bookCopies)
        {
            _rentals = rentals;
            _rentalRequests = rentalRequests;
            _subscribers = subscribers;
            _bookCopies = bookCopies;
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

        public async Task<Result> DeleteAsync(Guid rentalId) =>
            await _rentals.DeleteAsync(rentalId);

        public async Task<Result> CreateAsync(RentalViewModel model)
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

        public async Task<Result> ReturnAsync(Guid rentalId, Guid copyId)
        {
            if (rentalId == Guid.Empty || copyId == Guid.Empty)
                return Result.Failure(ErrorCodes.InvalidCopy, "Invalid rental copy");

            return await _rentals.ReturnCopyAsync(rentalId, copyId, returnedOnUtc: DateTime.UtcNow);
        }

        public async Task<Result> ExtendAsync(Guid rentalId, Guid copyId, DateTime newEndDate)
        {
            if (rentalId == Guid.Empty || copyId == Guid.Empty)
                return Result.Failure(ErrorCodes.InvalidCopy, "Invalid rental copy");

            var requestedEndDate = DateTime.SpecifyKind(
                newEndDate.Date.AddDays(1).AddTicks(-1),
                DateTimeKind.Utc);
            return await _rentals.ExtendCopyAsync(rentalId, copyId, requestedEndDate);
        }

        public async Task<Result> PayPenaltyAsync(Guid rentalId) =>
            await _rentals.PayPenaltyAsync(rentalId);

        public async Task<Result> ApproveAsync(Guid requestId, Guid[]? copyIds, string? adminUserId)
        {
            if (requestId == Guid.Empty || copyIds is null || copyIds.Length == 0)
                return Result.Failure(ErrorCodes.RequestSelectCopy, "Select at least one copy");

            return await _rentalRequests.ApproveAsync(requestId, copyIds, adminUserId);
        }

        public async Task<Result> RejectAsync(Guid requestId, string? adminUserId, string? reason)
        {
            if (requestId == Guid.Empty)
                return Result.Failure(ErrorCodes.NotFound, "Rental request not found");

            return await _rentalRequests.RejectAsync(requestId, adminUserId, reason);
        }
    }
}
