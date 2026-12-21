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
    /// Write side of <see cref="ServicesRental"/>: transactional save/delete, rental
    /// creation, returns, extensions and penalty payments. Uses
    /// <see cref="TransactionalOperation.RunAsync"/> for consistent error handling.
    /// Logs under its own category (<c>RentalWriteOperations</c>).
    /// </summary>
    internal sealed class RentalWriteOperations
    {
        private readonly FreeBookDbContext _context;
        private readonly ILogger _logger;

        public RentalWriteOperations(FreeBookDbContext context, ILogger logger)
        {
            _context = context;
            _logger = logger;
        }

        public Task<Result<bool>> DeleteAsync(Guid id)
            => TransactionalOperation.RunAsync(_context, _logger, async tx =>
            {
                var rental = await _context.Rentals
                    .Include(x => x.RentalCopies)
                    .FirstOrDefaultAsync(x => x.Id == id);
                if (rental is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Rental with id {id} not found");
                if (rental.RentalCopies.Any(x => x.ReturnDate == null))
                    return Result.Failure<bool>(ErrorCodes.ActiveCopies, "Return all copies before deleting this rental");

                _context.Rentals.Remove(rental);
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }, "DeleteRental");

        public async Task<Result<bool>> SaveAsync(RentalCommand command, Guid? id = null)
        {
            if (command is null)
                return Result.Failure<bool>(ErrorCodes.InvalidCommand, "Invalid rental command");

            if (id is null || id == Guid.Empty)
            {
                var created = await CreateForAdminAsync(command);
                return created.IsSuccess
                    ? Result.Success(true)
                    : Result.Failure<bool>(created.Error!);
            }

            return await TransactionalOperation.RunAsync(_context, _logger, async tx =>
            {
                var rental = await _context.Rentals
                    .Include(x => x.RentalCopies)
                    .FirstOrDefaultAsync(x => x.Id == id.Value);
                if (rental is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Rental with id {id} not found");

                rental.SubscriberId = command.SubscriberId;
                rental.PenaltyPaid = command.PenaltyPaid;
                rental.TotalFine = command.TotalFine;
                rental.FineAppliedOn = command.FineAppliedOn;
                rental.PenaltyPaidOn = command.PenaltyPaidOn;

                foreach (var item in command.RentalCopies)
                {
                    var existing = rental.RentalCopies
                        .FirstOrDefault(rc => rc.BookCopyId == item.BookCopyId);
                    if (existing is null)
                    {
                        var bookCopy = await _context.BookCopies
                            .FirstOrDefaultAsync(x => x.Id == item.BookCopyId);
                        if (bookCopy is null)
                            return Result.Failure<bool>(ErrorCodes.CopyNotFound, "Book copy not found");

                        bookCopy.IsAvailableForRental = false;
                        var added = new RentalCopy
                        {
                            RentalId = rental.Id,
                            BookCopyId = item.BookCopyId,
                            RentalDate = item.RentalDate,
                            EndDate = item.EndDate,
                            ReturnDate = item.ReturnDate,
                            ExtendedOn = item.ExtendedOn
                        };
                        rental.RentalCopies.Add(added);
                        continue;
                    }

                    var wasOpen = existing.ReturnDate is null;
                    existing.ReturnDate = item.ReturnDate;
                    existing.EndDate = item.EndDate;
                    existing.ExtendedOn = item.ExtendedOn;
                    if (wasOpen && existing.ReturnDate.HasValue)
                    {
                        var returnedCopy = await _context.BookCopies
                            .FirstOrDefaultAsync(x => x.Id == existing.BookCopyId);
                        if (returnedCopy is not null)
                            returnedCopy.IsAvailableForRental = true;
                    }
                }

                await _context.SaveChangesAsync();
                return Result.Success(true);
            }, "SaveRental");
        }

        public Task<Result<Guid>> CreateForAdminAsync(RentalCommand command)
        {
            if (command is null)
                return Task.FromResult(Result.Failure<Guid>(ErrorCodes.InvalidCommand, "Invalid rental command"));

            return TransactionalOperation.RunAsync(_context, _logger, async tx =>
            {
                var subscriber = await _context.Subscribers
                    .Include(x => x.Subscriptions)
                    .FirstOrDefaultAsync(x => x.Id == command.SubscriberId);
                if (subscriber is null)
                    return Result.Failure<Guid>(ErrorCodes.SubscriberNotFound, "Subscriber not found");

                var ids = command.RentalCopies
                    .Select(x => x.BookCopyId)
                    .Distinct()
                    .ToArray();
                var copies = await _context.BookCopies
                    .Where(x => ids.Contains(x.Id))
                    .ToListAsync();

                var bookIds = copies.Select(x => x.BookId).Distinct().ToArray();
                if (bookIds.Length == 0 ||
                    await _context.books.CountAsync(x =>
                        bookIds.Contains(x.Id) &&
                        x.CurrentState == (int)Helper.ECurrentState.Active &&
                        x.IsAvailableForRental) != bookIds.Length)
                {
                    return Result.Failure<Guid>(ErrorCodes.BookUnavailable, "One or more books are no longer available for rental");
                }

                var activeCopyCount = await _context.RentalCopies
                    .CountAsync(x => x.ReturnDate == null &&
                        x.Rental != null &&
                        x.Rental.SubscriberId == subscriber.Id);

                var rule = RentalRules.BuildCommand(
                    subscriber.Adapt<SubscriberDto>(),
                    ids,
                    copies.Select(c => c.Adapt<BookCopyDto>()).ToList(),
                    activeCopyCount: activeCopyCount);
                if (!rule.IsSuccess)
                    return Result.Failure<Guid>($"RULE_{rule.Error}", rule.Error.ToString());

                var rental = RentalEntityFactory.Create(rule.Command!);
                _context.Rentals.Add(rental);
                foreach (var copy in copies)
                    copy.IsAvailableForRental = false;

                await _context.SaveChangesAsync();
                return Result.Success(rental.Id);
            }, "CreateRentalForAdmin", uniqueViolationErrorCode: ErrorCodes.CopyChanged);
        }

        public Task<Result<bool>> ReturnCopyAsync(
            Guid rentalId,
            Guid bookCopyId,
            string? applicationUserId = null,
            DateTime? returnedOnUtc = null)
        {
            if (rentalId == Guid.Empty || bookCopyId == Guid.Empty)
                return Task.FromResult(Result.Failure<bool>(ErrorCodes.InvalidCopy, "Invalid rental copy"));
            if (applicationUserId is not null && string.IsNullOrWhiteSpace(applicationUserId))
                return Task.FromResult(Result.Failure<bool>(ErrorCodes.UserRequired, "A linked user is required"));

            return TransactionalOperation.RunAsync(_context, _logger, async tx =>
            {
                var query = RentalsWithDetails();
                if (applicationUserId is not null)
                    query = query.Where(x => x.Subscriber != null && x.Subscriber.ApplicationUserId == applicationUserId);

                var rental = await query.FirstOrDefaultAsync(x => x.Id == rentalId);
                if (rental is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, "Rental not found for this user");

                var rentalCopy = rental.RentalCopies.FirstOrDefault(x => x.BookCopyId == bookCopyId);
                if (rentalCopy is null)
                    return Result.Failure<bool>(ErrorCodes.CopyNotFound, "Rental copy not found");
                if (rentalCopy.ReturnDate.HasValue)
                    return Result.Failure<bool>(ErrorCodes.AlreadyReturned, "Rental copy already returned");

                var bookCopy = await _context.BookCopies.FirstOrDefaultAsync(x => x.Id == bookCopyId);
                if (bookCopy is null)
                    return Result.Failure<bool>(ErrorCodes.CopyNotFound, "Rental copy not found");

                rentalCopy.ReturnDate = (returnedOnUtc ?? DateTime.UtcNow).ToUniversalTime();
                bookCopy.IsAvailableForRental = true;

                await _context.SaveChangesAsync();
                return Result.Success(true);
            }, "ReturnRentalCopy");
        }

        public Task<Result<bool>> ExtendCopyAsync(
            Guid rentalId,
            Guid bookCopyId,
            DateTime? requestedEndDateUtc = null,
            string? applicationUserId = null)
        {
            if (rentalId == Guid.Empty || bookCopyId == Guid.Empty)
                return Task.FromResult(Result.Failure<bool>(ErrorCodes.InvalidCopy, "Invalid rental copy"));
            if (applicationUserId is not null && string.IsNullOrWhiteSpace(applicationUserId))
                return Task.FromResult(Result.Failure<bool>(ErrorCodes.UserRequired, "A linked user is required"));

            return TransactionalOperation.RunAsync(_context, _logger, async tx =>
            {
                var query = RentalsWithDetails();
                if (applicationUserId is not null)
                    query = query.Where(x => x.Subscriber != null && x.Subscriber.ApplicationUserId == applicationUserId);

                var rental = await query.FirstOrDefaultAsync(x => x.Id == rentalId);
                if (rental is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, "Rental not found for this user");

                var rentalCopy = rental.RentalCopies.FirstOrDefault(x => x.BookCopyId == bookCopyId);
                if (rentalCopy is null)
                    return Result.Failure<bool>(ErrorCodes.CopyNotFound, "Rental copy not found");
                if (rentalCopy.ReturnDate.HasValue)
                    return Result.Failure<bool>(ErrorCodes.AlreadyReturned, "Rental copy already returned");
                if (rentalCopy.EndDate < DateTime.UtcNow)
                    return Result.Failure<bool>(ErrorCodes.Overdue, "Overdue rentals cannot be extended; return the copy first");

                var requested = requestedEndDateUtc?.ToUniversalTime()
                    ?? rentalCopy.EndDate.AddDays((int)RentalsConfigurations.RentalDuration);
                if (requestedEndDateUtc.HasValue && requested <= rentalCopy.EndDate)
                    return Result.Failure<bool>(ErrorCodes.InvalidEndDate, "The new end date must be after the current end date");

                var capped = RentalRules.CapEndDate(rentalCopy.RentalDate, requested);
                if (capped <= rentalCopy.EndDate)
                    return Result.Failure<bool>(ErrorCodes.MaxDurationReached, "Rental has reached the maximum duration");

                rentalCopy.EndDate = capped;
                rentalCopy.ExtendedOn = DateTime.UtcNow;

                await _context.SaveChangesAsync();
                return Result.Success(true);
            }, "ExtendRentalCopy");
        }

        public Task<Result<bool>> PayPenaltyAsync(Guid rentalId)
        {
            if (rentalId == Guid.Empty)
                return Task.FromResult(Result.Failure<bool>(ErrorCodes.InvalidRental, "Invalid rental"));

            return TransactionalOperation.RunAsync(_context, _logger, async tx =>
            {
                var rental = await _context.Rentals
                    .Include(x => x.RentalCopies)
                    .FirstOrDefaultAsync(x => x.Id == rentalId);
                if (rental is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, "Rental not found");

                if (rental.RentalCopies.Any(x => x.ReturnDate == null))
                    return Result.Failure<bool>(ErrorCodes.ActiveCopies, "Return all copies before paying the penalty");
                if (rental.PenaltyPaid)
                    return Result.Success(true);
                if ((rental.TotalFine ?? 0) <= 0)
                    return Result.Failure<bool>(ErrorCodes.NoPenalty, "No penalty is due for this rental");

                rental.PenaltyPaid = true;
                rental.PenaltyPaidOn = rental.PenaltyPaidOn ?? DateTime.UtcNow;
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }, "PayPenalty");
        }

        public Task<Result<bool>> ReturnCopyForUserAsync(Guid rentalId, Guid bookCopyId, string applicationUserId)
            => ReturnCopyAsync(rentalId, bookCopyId, applicationUserId);

        public Task<Result<bool>> ExtendCopyForUserAsync(
            Guid rentalId,
            Guid bookCopyId,
            string applicationUserId,
            DateTime? requestedEndDateUtc = null)
            => ExtendCopyAsync(rentalId, bookCopyId, requestedEndDateUtc, applicationUserId);

        private IQueryable<Rental> RentalsWithDetails() => _context.Rentals
            .Include(x => x.Subscriber)
            .Include(x => x.RentalCopies)
                .ThenInclude(rc => rc.BookCopy)
                    .ThenInclude(bc => bc.Book);
    }
}
