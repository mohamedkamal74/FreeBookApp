using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Common;
using Infrastructure.Data;
using Infrastructure.ViewModel;
using Mapster;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Infrastructure.IRepository.ServiceRepository
{
    /// <summary>
    /// Write side of <see cref="ServicesRentalRequest"/>: save/delete plus the member
    /// request lifecycle (create, approve, reject, cancel). Uses
    /// <see cref="TransactionalOperation.RunAsync"/> for consistent error handling.
    /// Logs under its own category (<c>RentalRequestWriteOperations</c>).
    /// </summary>
    internal sealed class RentalRequestWriteOperations
    {
        private readonly FreeBookDbContext _context;
        private readonly ILogger _logger;

        public RentalRequestWriteOperations(FreeBookDbContext context, ILogger logger)
        {
            _context = context;
            _logger = logger;
        }

        public Task<Result<bool>> SaveAsync(RentalRequestCommand command, Guid? id = null)
            => TransactionalOperation.RunAsync(_context, _logger, async tx =>
            {
                if (!await _context.Subscribers.AnyAsync(x => x.Id == command.SubscriberId))
                    return Result.Failure<bool>(ErrorCodes.SubscriberNotFound, "Subscriber not found");
                if (!await _context.books.AnyAsync(x => x.Id == command.BookId))
                    return Result.Failure<bool>(ErrorCodes.BookNotFound, "Book not found");
                if (command.BookCopyId.HasValue &&
                    !await _context.BookCopies.AnyAsync(x => x.Id == command.BookCopyId.Value && x.BookId == command.BookId))
                    return Result.Failure<bool>(ErrorCodes.CopyNotFound, "Book copy not found for this book");

                if (id is null || id == Guid.Empty)
                {
                    var request = new RentalRequest
                    {
                        Id = Guid.NewGuid(),
                        SubscriberId = command.SubscriberId,
                        BookId = command.BookId,
                        BookCopyId = command.BookCopyId,
                        Status = command.Status.Adapt<RentalRequestStatus>(),
                        CreatedOn = DateTime.UtcNow,
                        ReviewedOn = command.ReviewedOn,
                        ReviewedById = command.ReviewedById,
                        RejectionReason = command.RejectionReason
                    };
                    _context.RentalRequests.Add(request);
                }
                else
                {
                    var request = await _context.RentalRequests.FirstOrDefaultAsync(x => x.Id == id.Value);
                    if (request is null)
                        return Result.Failure<bool>(ErrorCodes.NotFound, $"Rental request with id {id} not found");

                    request.SubscriberId = command.SubscriberId;
                    request.BookId = command.BookId;
                    request.BookCopyId = command.BookCopyId;
                    request.Status = command.Status.Adapt<RentalRequestStatus>();
                    request.ReviewedOn = command.ReviewedOn;
                    request.ReviewedById = command.ReviewedById;
                    request.RejectionReason = command.RejectionReason;
                }

                await _context.SaveChangesAsync();
                return Result.Success(true);
            }, "SaveRentalRequest");

        public Task<Result<bool>> DeleteAsync(Guid id)
            => TransactionalOperation.RunAsync(_context, _logger, async tx =>
            {
                var request = await _context.RentalRequests.FirstOrDefaultAsync(x => x.Id == id);
                if (request is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Rental request with id {id} not found");

                _context.RentalRequests.Remove(request);
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }, "DeleteRentalRequest");

        public Task<Result<Guid>> CreateForUserAsync(string applicationUserId, Guid bookId, Guid? bookCopyId = null)
        {
            if (string.IsNullOrWhiteSpace(applicationUserId))
                return Task.FromResult(Result.Failure<Guid>(ErrorCodes.UserRequired, "A linked user is required"));

            return TransactionalOperation.RunAsync(_context, _logger, async tx =>
            {
                var subscriber = await _context.Subscribers
                    .Include(x => x.Subscriptions)
                    .FirstOrDefaultAsync(x => x.ApplicationUserId == applicationUserId);
                if (subscriber is null)
                    return Result.Failure<Guid>(ErrorCodes.SubscriberNotLinked, "User is not linked to a subscriber");

                var ruleError = RentalRules.ValidateSubscriber(subscriber.Adapt<SubscriberDto>());
                if (ruleError != RentalRuleError.None)
                    return Result.Failure<Guid>($"RULE_{ruleError}", ruleError.ToString());

                var book = await _context.books
                    .FirstOrDefaultAsync(x => x.Id == bookId && x.CurrentState == (int)Helper.ECurrentState.Active);
                if (book is null)
                    return Result.Failure<Guid>(ErrorCodes.BookNotFound, "Book not found");

                if (bookCopyId.HasValue)
                {
                    var preferredCopy = await _context.BookCopies
                        .FirstOrDefaultAsync(x => x.Id == bookCopyId.Value && x.BookId == bookId);
                    if (preferredCopy is null || !preferredCopy.IsAvailableForRental)
                        return Result.Failure<Guid>(ErrorCodes.CopyUnavailable, "Requested copy is not available");
                }

                var hasAvailableCopy = await _context.BookCopies
                    .AnyAsync(x => x.BookId == bookId && x.IsAvailableForRental);
                if (!hasAvailableCopy)
                    return Result.Failure<Guid>(ErrorCodes.BookUnavailable, "No copy of this book is available for rental");

                var duplicate = await _context.RentalRequests.AnyAsync(x =>
                    x.SubscriberId == subscriber.Id && x.BookId == bookId && x.Status == RentalRequestStatus.Pending);
                if (duplicate)
                    return Result.Failure<Guid>(ErrorCodes.DuplicatePending, "A pending request already exists for this book");

                var request = new RentalRequest
                {
                    Id = Guid.NewGuid(),
                    SubscriberId = subscriber.Id,
                    BookId = bookId,
                    BookCopyId = bookCopyId,
                    Status = RentalRequestStatus.Pending,
                    CreatedOn = DateTime.UtcNow
                };
                _context.RentalRequests.Add(request);
                await _context.SaveChangesAsync();
                return Result.Success(request.Id);
            }, "CreateRentalRequestForUser", uniqueViolationErrorCode: ErrorCodes.DuplicatePending);
        }

        public Task<Result<Guid?>> ApproveAsync(
            Guid requestId,
            IReadOnlyCollection<Guid> selectedCopyIds,
            string? reviewedById)
        {
            if (requestId == Guid.Empty)
                return Task.FromResult(Result.Failure<Guid?>(ErrorCodes.InvalidRequest, "Invalid rental request"));

            return TransactionalOperation.RunAsync(_context, _logger, async tx =>
            {
                var request = await QueryWithDetails().FirstOrDefaultAsync(x => x.Id == requestId);
                if (request is null)
                    return Result.Failure<Guid?>(ErrorCodes.NotFound, $"Rental request with id {requestId} not found");
                if (request.Status != RentalRequestStatus.Pending)
                    return Result.Failure<Guid?>(ErrorCodes.InvalidStatus, "Rental request is not pending");
                if (request.Subscriber is null || string.IsNullOrWhiteSpace(request.Subscriber.ApplicationUserId))
                    return Result.Failure<Guid?>(ErrorCodes.SubscriberUnlinked, "Subscriber is no longer linked to a user");

                var book = await _context.books
                    .FirstOrDefaultAsync(x => x.Id == request.BookId &&
                        x.CurrentState == (int)Helper.ECurrentState.Active &&
                        x.IsAvailableForRental);
                if (book is null)
                    return Result.Failure<Guid?>(ErrorCodes.BookUnavailable, "Book is no longer available for rental");

                var ids = (selectedCopyIds ?? Array.Empty<Guid>()).Distinct().ToArray();
                var copies = await _context.BookCopies
                    .Where(x => ids.Contains(x.Id))
                    .ToListAsync();
                if (copies.Any(x => x.BookId != request.BookId))
                    return Result.Failure<Guid?>(ErrorCodes.CopyBookMismatch, "Selected copy does not belong to the requested book");

                var activeCopyCount = await _context.RentalCopies
                    .CountAsync(x => x.ReturnDate == null &&
                        x.Rental != null &&
                        x.Rental.SubscriberId == request.SubscriberId);

                var rule = RentalRules.BuildCommand(
                    request.Subscriber.Adapt<SubscriberDto>(),
                    ids,
                    copies.Select(c => c.Adapt<BookCopyDto>()).ToList(),
                    activeCopyCount: activeCopyCount);
                if (!rule.IsSuccess)
                    return Result.Failure<Guid?>($"RULE_{rule.Error}", rule.Error.ToString());

                var rental = RentalEntityFactory.Create(rule.Command!);
                _context.Rentals.Add(rental);
                foreach (var copy in copies)
                    copy.IsAvailableForRental = false;

                request.Status = RentalRequestStatus.Approved;
                request.ReviewedOn = DateTime.UtcNow;
                request.ReviewedById = reviewedById;
                request.RejectionReason = null;

                await _context.SaveChangesAsync();
                return Result.Success<Guid?>(rental.Id);
            }, "ApproveRentalRequest", concurrencyErrorCode: ErrorCodes.StaleRequest, uniqueViolationErrorCode: ErrorCodes.CopyChanged);
        }

        public Task<Result<bool>> RejectAsync(Guid requestId, string? reviewedById, string? reason = null)
            => TransactionalOperation.RunAsync(_context, _logger, async tx =>
            {
                var request = await _context.RentalRequests.FirstOrDefaultAsync(x => x.Id == requestId);
                if (request is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Rental request with id {requestId} not found");
                if (request.Status != RentalRequestStatus.Pending)
                    return Result.Failure<bool>(ErrorCodes.InvalidStatus, "Rental request is not pending");

                request.Status = RentalRequestStatus.Rejected;
                request.ReviewedOn = DateTime.UtcNow;
                request.ReviewedById = reviewedById;
                request.RejectionReason = reason;
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }, "RejectRentalRequest", concurrencyErrorCode: ErrorCodes.StaleRequest);

        public Task<Result<bool>> CancelAsync(Guid requestId, string applicationUserId)
        {
            if (string.IsNullOrWhiteSpace(applicationUserId))
                return Task.FromResult(Result.Failure<bool>(ErrorCodes.UserRequired, "A linked user is required"));

            return TransactionalOperation.RunAsync(_context, _logger, async tx =>
            {
                var request = await _context.RentalRequests
                    .Include(x => x.Subscriber)
                    .FirstOrDefaultAsync(x => x.Id == requestId);
                if (request is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Rental request with id {requestId} not found");
                if (request.Subscriber?.ApplicationUserId != applicationUserId)
                    return Result.Failure<bool>(ErrorCodes.Forbidden, "Request belongs to another user");
                if (request.Status != RentalRequestStatus.Pending)
                    return Result.Failure<bool>(ErrorCodes.InvalidStatus, "Rental request is not pending");

                request.Status = RentalRequestStatus.Cancelled;
                request.ReviewedOn = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }, "CancelRentalRequest", concurrencyErrorCode: ErrorCodes.StaleRequest);
        }

        private IQueryable<RentalRequest> QueryWithDetails() => _context.RentalRequests
            .Include(x => x.Subscriber)
                .ThenInclude(s => s!.Subscriptions)
            .Include(x => x.Book)
            .Include(x => x.BookCopy);
    }
}
