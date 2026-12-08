using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Common;
using Infrastructure.Data;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Infrastructure.IRepository.ServiceRepository
{
    /// <summary>
    /// Lifecycle of member rental requests. Approval is the only path that
    /// creates a Rental and marks copies unavailable, in one transaction.
    /// </summary>
    public class ServicesRentalRequest : IRentalRequestRepository
    {
        private readonly FreeBookDbContext _context;
        private readonly ILogger<ServicesRentalRequest> _logger;

        public ServicesRentalRequest(FreeBookDbContext context, ILogger<ServicesRentalRequest> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<Result<List<RentalRequestDto>>> GetAllAsync()
        {
            try
            {
                var requests = await QueryWithDetails()
                    .OrderByDescending(x => x.CreatedOn)
                    .ToListAsync();
                return Result.Success(requests.Select(CrudMapping.ToDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting rental requests");
                return Result.Failure<List<RentalRequestDto>>(ErrorCodes.GetAllError, "Failed to get rental requests", ex.Message);
            }
        }

        public async Task<Result<RentalRequestDto?>> FindByAsync(string name)
        {
            try
            {
                var trimmed = name.Trim();
                var request = await QueryWithDetails()
                    .FirstOrDefaultAsync(x =>
                        (x.Subscriber != null && x.Subscriber.FullName == trimmed) ||
                        (x.Book != null && x.Book.Name == trimmed));
                return Result.Success<RentalRequestDto?>(request is null ? null : CrudMapping.ToDto(request));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding rental request {Name}", name);
                return Result.Failure<RentalRequestDto?>(ErrorCodes.FindError, "Failed to find rental request", ex.Message);
            }
        }

        public async Task<Result<RentalRequestDto?>> FindByIdAsync(Guid id)
        {
            try
            {
                var request = await QueryWithDetails().FirstOrDefaultAsync(x => x.Id == id);
                return Result.Success<RentalRequestDto?>(request is null ? null : CrudMapping.ToDto(request));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding rental request {Id}", id);
                return Result.Failure<RentalRequestDto?>(ErrorCodes.FindError, "Failed to find rental request", ex.Message);
            }
        }

        public async Task<Result<bool>> SaveAsync(RentalRequestCommand command, Guid? id = null)
        {
            try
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
                        Status = CrudMapping.ToEntity(command.Status),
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
                    request.Status = CrudMapping.ToEntity(command.Status);
                    request.ReviewedOn = command.ReviewedOn;
                    request.ReviewedById = command.ReviewedById;
                    request.RejectionReason = command.RejectionReason;
                }

                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                return Result.Failure<bool>(RentalWriteErrors.Concurrency(ex, ErrorCodes.StaleRequest, ErrorCodes.StaleRequest));
            }
            catch (Exception ex) when (RentalWriteErrors.IsUniqueViolation(ex))
            {
                return Result.Failure<bool>(RentalWriteErrors.UniqueConflict(ex, ErrorCodes.DuplicatePending));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving rental request {Id}", id);
                return Result.Failure<bool>(RentalWriteErrors.Fallback(ex, ErrorCodes.SaveError, "Failed to save rental request"));
            }
        }

        public async Task<Result<bool>> DeleteAsync(Guid id)
        {
            try
            {
                var request = await _context.RentalRequests.FirstOrDefaultAsync(x => x.Id == id);
                if (request is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Rental request with id {id} not found");

                _context.RentalRequests.Remove(request);
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting rental request {Id}", id);
                return Result.Failure<bool>(ErrorCodes.DeleteError, "Failed to delete rental request", ex.Message);
            }
        }

        public async Task<Result<List<RentalRequestDto>>> GetPendingAsync()
        {
            try
            {
                var requests = await QueryWithDetails()
                    .Where(x => x.Status == RentalRequestStatus.Pending)
                    .OrderBy(x => x.CreatedOn)
                    .ToListAsync();
                return Result.Success(requests.Select(CrudMapping.ToDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting pending rental requests");
                return Result.Failure<List<RentalRequestDto>>(ErrorCodes.GetPendingError, "Failed to get pending requests", ex.Message);
            }
        }

        public async Task<Result<List<RentalRequestDto>>> GetByApplicationUserIdAsync(string applicationUserId)
        {
            if (string.IsNullOrWhiteSpace(applicationUserId))
                return Result.Failure<List<RentalRequestDto>>(ErrorCodes.UserRequired, "A linked user is required");

            try
            {
                var requests = await QueryWithDetails()
                    .Where(x => x.Subscriber != null && x.Subscriber.ApplicationUserId == applicationUserId)
                    .OrderByDescending(x => x.CreatedOn)
                    .ToListAsync();
                return Result.Success(requests.Select(CrudMapping.ToDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting rental requests for user {UserId}", applicationUserId);
                return Result.Failure<List<RentalRequestDto>>(ErrorCodes.GetUserRequestsError, "Failed to get rental requests", ex.Message);
            }
        }

        public async Task<Result<RentalRequestDto?>> FindByApplicationUserIdAsync(string applicationUserId)
        {
            try
            {
                var request = await QueryWithDetails()
                    .Where(x => x.Subscriber != null && x.Subscriber.ApplicationUserId == applicationUserId)
                    .OrderByDescending(x => x.CreatedOn)
                    .FirstOrDefaultAsync();
                return Result.Success<RentalRequestDto?>(request is null ? null : CrudMapping.ToDto(request));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding rental requests for user {UserId}", applicationUserId);
                return Result.Failure<RentalRequestDto?>(ErrorCodes.FindError, "Failed to find rental request", ex.Message);
            }
        }

        public async Task<Result<Guid>> CreateForUserAsync(string applicationUserId, Guid bookId, Guid? bookCopyId = null)
        {
            if (string.IsNullOrWhiteSpace(applicationUserId))
                return Result.Failure<Guid>(ErrorCodes.UserRequired, "A linked user is required");

            IDbContextTransaction? transaction = null;
            try
            {
                if (_context.Database.IsRelational())
                    transaction = await _context.Database.BeginTransactionAsync();

                var subscriber = await _context.Subscribers
                    .Include(x => x.Subscriptions)
                    .FirstOrDefaultAsync(x => x.ApplicationUserId == applicationUserId);
                if (subscriber is null)
                    return Result.Failure<Guid>(ErrorCodes.SubscriberNotLinked, "User is not linked to a subscriber");

                var ruleError = RentalRules.ValidateSubscriber(CrudMapping.ToDto(subscriber));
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

                // The book-level flag can drift from the copies: a book may still be
                // flagged as rentable while every copy is out on loan.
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
                if (transaction is not null)
                    await transaction.CommitAsync();
                return Result.Success(request.Id);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                if (transaction is not null)
                    await transaction.RollbackAsync();
                return Result.Failure<Guid>(RentalWriteErrors.Concurrency(ex, ErrorCodes.StaleRequest, ErrorCodes.StaleRequest));
            }
            catch (Exception ex) when (RentalWriteErrors.IsUniqueViolation(ex))
            {
                if (transaction is not null)
                    await transaction.RollbackAsync();
                return Result.Failure<Guid>(RentalWriteErrors.UniqueConflict(ex, ErrorCodes.DuplicatePending));
            }
            catch (Exception ex)
            {
                if (transaction is not null)
                    await transaction.RollbackAsync();
                _logger.LogError(ex, "Error creating rental request for user {UserId}", applicationUserId);
                return Result.Failure<Guid>(RentalWriteErrors.Fallback(ex, ErrorCodes.CreateError, "Failed to create rental request"));
            }
            finally
            {
                if (transaction is not null)
                    await transaction.DisposeAsync();
            }
        }

        public async Task<Result<Guid?>> ApproveAsync(
            Guid requestId,
            IReadOnlyCollection<Guid> selectedCopyIds,
            string? reviewedById)
        {
            if (requestId == Guid.Empty)
                return Result.Failure<Guid?>(ErrorCodes.InvalidRequest, "Invalid rental request");

            IDbContextTransaction? transaction = null;
            try
            {
                if (_context.Database.IsRelational())
                    transaction = await _context.Database.BeginTransactionAsync();

                // Request, subscriber, book and copies are all loaded and validated
                // inside the transaction. Rowversions make a stale read fail at save.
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

                // The per-copy limit is cumulative across the subscriber's open
                // rentals, otherwise approving several requests could stack far
                // more copies than the member is allowed to hold at once.
                var activeCopyCount = await _context.RentalCopies
                    .CountAsync(x => x.ReturnDate == null &&
                        x.Rental != null &&
                        x.Rental.SubscriberId == request.SubscriberId);

                var rule = RentalRules.BuildCommand(
                    CrudMapping.ToDto(request.Subscriber),
                    ids,
                    copies.Select(CrudMapping.ToDto).ToList(),
                    activeCopyCount: activeCopyCount);
                if (!rule.IsSuccess)
                    return Result.Failure<Guid?>($"RULE_{rule.Error}", rule.Error.ToString());

                var rental = CreateRentalEntity(rule.Command!);
                _context.Rentals.Add(rental);
                foreach (var copy in copies)
                    copy.IsAvailableForRental = false;

                request.Status = RentalRequestStatus.Approved;
                request.ReviewedOn = DateTime.UtcNow;
                request.ReviewedById = reviewedById;
                request.RejectionReason = null;

                await _context.SaveChangesAsync();
                if (transaction is not null)
                    await transaction.CommitAsync();
                return Result.Success<Guid?>(rental.Id);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                if (transaction is not null)
                    await transaction.RollbackAsync();
                return Result.Failure<Guid?>(RentalWriteErrors.Concurrency(ex, ErrorCodes.StaleRequest, ErrorCodes.CopyChanged));
            }
            catch (Exception ex) when (RentalWriteErrors.IsUniqueViolation(ex))
            {
                if (transaction is not null)
                    await transaction.RollbackAsync();
                return Result.Failure<Guid?>(RentalWriteErrors.UniqueConflict(ex, ErrorCodes.CopyChanged));
            }
            catch (Exception ex)
            {
                if (transaction is not null)
                    await transaction.RollbackAsync();
                _logger.LogError(ex, "Error approving rental request {Id}", requestId);
                return Result.Failure<Guid?>(RentalWriteErrors.Fallback(ex, ErrorCodes.ApproveError, "Failed to approve rental request"));
            }
            finally
            {
                if (transaction is not null)
                    await transaction.DisposeAsync();
            }
        }

        public async Task<Result<bool>> RejectAsync(Guid requestId, string? reviewedById, string? reason = null)
        {
            IDbContextTransaction? transaction = null;
            try
            {
                if (_context.Database.IsRelational())
                    transaction = await _context.Database.BeginTransactionAsync();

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
                if (transaction is not null)
                    await transaction.CommitAsync();
                return Result.Success(true);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                if (transaction is not null)
                    await transaction.RollbackAsync();
                return Result.Failure<bool>(RentalWriteErrors.Concurrency(ex, ErrorCodes.StaleRequest, ErrorCodes.StaleRequest));
            }
            catch (Exception ex)
            {
                if (transaction is not null)
                    await transaction.RollbackAsync();
                _logger.LogError(ex, "Error rejecting rental request {Id}", requestId);
                return Result.Failure<bool>(RentalWriteErrors.Fallback(ex, ErrorCodes.RejectError, "Failed to reject rental request"));
            }
            finally
            {
                if (transaction is not null)
                    await transaction.DisposeAsync();
            }
        }

        public async Task<Result<bool>> CancelAsync(Guid requestId, string applicationUserId)
        {
            if (string.IsNullOrWhiteSpace(applicationUserId))
                return Result.Failure<bool>(ErrorCodes.UserRequired, "A linked user is required");

            IDbContextTransaction? transaction = null;
            try
            {
                if (_context.Database.IsRelational())
                    transaction = await _context.Database.BeginTransactionAsync();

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
                if (transaction is not null)
                    await transaction.CommitAsync();
                return Result.Success(true);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                if (transaction is not null)
                    await transaction.RollbackAsync();
                return Result.Failure<bool>(RentalWriteErrors.Concurrency(ex, ErrorCodes.StaleRequest, ErrorCodes.StaleRequest));
            }
            catch (Exception ex)
            {
                if (transaction is not null)
                    await transaction.RollbackAsync();
                _logger.LogError(ex, "Error cancelling rental request {Id}", requestId);
                return Result.Failure<bool>(RentalWriteErrors.Fallback(ex, ErrorCodes.CancelError, "Failed to cancel rental request"));
            }
            finally
            {
                if (transaction is not null)
                    await transaction.DisposeAsync();
            }
        }

        private IQueryable<RentalRequest> QueryWithDetails() => _context.RentalRequests
            .Include(x => x.Subscriber)
                .ThenInclude(s => s!.Subscriptions)
            .Include(x => x.Book)
            .Include(x => x.BookCopy);

        private static Rental CreateRentalEntity(RentalCommand command)
        {
            var rentalId = Guid.NewGuid();
            return new Rental
            {
                Id = rentalId,
                SubscriberId = command.SubscriberId,
                StartDate = command.StartDate,
                PenaltyPaid = command.PenaltyPaid,
                TotalFine = command.TotalFine,
                RentalCopies = command.RentalCopies.Select(copy => new RentalCopy
                {
                    RentalId = rentalId,
                    BookCopyId = copy.BookCopyId,
                    RentalDate = copy.RentalDate,
                    EndDate = copy.EndDate,
                    ReturnDate = copy.ReturnDate,
                    ExtendedOn = copy.ExtendedOn
                }).ToList()
            };
        }
    }
}
