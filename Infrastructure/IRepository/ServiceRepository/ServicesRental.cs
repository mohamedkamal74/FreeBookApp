using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Common;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Infrastructure.IRepository.ServiceRepository
{
    public class ServicesRental : IRentalRepository
    {
        private readonly FreeBookDbContext _context;
        private readonly ILogger<ServicesRental> _logger;

        public ServicesRental(FreeBookDbContext context, ILogger<ServicesRental> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<Result<bool>> DeleteAsync(Guid id)
        {
            IDbContextTransaction? transaction = null;
            try
            {
                if (_context.Database.IsRelational())
                    transaction = await _context.Database.BeginTransactionAsync();

                var rental = await _context.Rentals
                    .Include(x => x.RentalCopies)
                    .FirstOrDefaultAsync(x => x.Id == id);
                if (rental is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Rental with id {id} not found");
                if (rental.RentalCopies.Any(x => x.ReturnDate == null))
                    return Result.Failure<bool>(ErrorCodes.ActiveCopies, "Return all copies before deleting this rental");

                _context.Rentals.Remove(rental);
                await _context.SaveChangesAsync();
                if (transaction is not null)
                    await transaction.CommitAsync();
                return Result.Success(true);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                await RollbackAsync(transaction);
                return Result.Failure<bool>(RentalWriteErrors.Concurrency(ex, ErrorCodes.CopyChanged, ErrorCodes.CopyChanged));
            }
            catch (Exception ex)
            {
                await RollbackAsync(transaction);
                _logger.LogError(ex, "Error deleting rental {Id}", id);
                return Result.Failure<bool>(RentalWriteErrors.Fallback(ex, ErrorCodes.DeleteError, "Failed to delete rental"));
            }
            finally
            {
                if (transaction is not null)
                    await transaction.DisposeAsync();
            }
        }

        public async Task<Result<RentalDto?>> FindByAsync(string name)
        {
            // Not applicable for rentals, return null
            return await Task.FromResult(Result.Success<RentalDto?>(null));
        }

        public async Task<Result<RentalDto?>> FindByIdAsync(Guid id)
        {
            try
            {
                var rental = await RentalsWithDetails().FirstOrDefaultAsync(x => x.Id == id);
                return Result.Success<RentalDto?>(rental is null ? null : CrudMapping.ToDto(rental));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding rental by id {Id}", id);
                return Result.Failure<RentalDto?>(ErrorCodes.FindError, "Failed to find rental", ex.Message);
            }
        }

        public async Task<Result<List<RentalDto>>> GetAllAsync()
        {
            try
            {
                var rentals = await RentalsWithDetails()
                    .OrderByDescending(x => x.StartDate)
                    .ToListAsync();
                return Result.Success(rentals.Select(CrudMapping.ToDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting all rentals");
                return Result.Failure<List<RentalDto>>(ErrorCodes.GetAllError, "Failed to get rentals", ex.Message);
            }
        }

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

            IDbContextTransaction? transaction = null;
            try
            {
                if (_context.Database.IsRelational())
                    transaction = await _context.Database.BeginTransactionAsync();

                var rental = await _context.Rentals
                    .Include(x => x.RentalCopies)
                    .FirstOrDefaultAsync(x => x.Id == id.Value);
                if (rental is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Rental with id {id} not found");

                rental.SubscriberId = command.SubscriberId;
                rental.PenaltyPaid = command.PenaltyPaid;
                rental.TotalFine = command.TotalFine;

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
                if (transaction is not null)
                    await transaction.CommitAsync();
                return Result.Success(true);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                await RollbackAsync(transaction);
                return Result.Failure<bool>(RentalWriteErrors.Concurrency(ex, ErrorCodes.CopyChanged, ErrorCodes.CopyChanged));
            }
            catch (Exception ex) when (RentalWriteErrors.IsUniqueViolation(ex))
            {
                await RollbackAsync(transaction);
                return Result.Failure<bool>(RentalWriteErrors.UniqueConflict(ex, ErrorCodes.CopyChanged));
            }
            catch (Exception ex)
            {
                await RollbackAsync(transaction);
                _logger.LogError(ex, "Error saving rental {Id}", id);
                return Result.Failure<bool>(RentalWriteErrors.Fallback(ex, ErrorCodes.SaveError, "Failed to save rental"));
            }
            finally
            {
                if (transaction is not null)
                    await transaction.DisposeAsync();
            }
        }

        public async Task<Result<List<RentalDto>>> GetActiveRentalsAsync()
        {
            try
            {
                var rentals = await RentalsWithDetails()
                    .Where(x => x.RentalCopies.Any(rc => rc.ReturnDate == null))
                    .OrderByDescending(x => x.StartDate)
                    .ToListAsync();
                return Result.Success(rentals.Select(CrudMapping.ToDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting active rentals");
                return Result.Failure<List<RentalDto>>(ErrorCodes.GetActiveError, "Failed to get active rentals", ex.Message);
            }
        }

        public async Task<Result<List<RentalDto>>> GetFilteredAsync(string? filter)
        {
            if (ListFilters.Matches(filter, ListFilters.Overdue))
                return await GetOverdueRentalsAsync();

            if (ListFilters.Matches(filter, ListFilters.Active))
                return await GetActiveRentalsAsync();

            return await GetAllAsync();
        }

        public async Task<Result<RentalDto?>> GetActiveRentalBySubscriberAsync(Guid subscriberId)
        {
            try
            {
                var rental = await RentalsWithDetails()
                    .FirstOrDefaultAsync(x => x.SubscriberId == subscriberId &&
                        x.RentalCopies.Any(rc => rc.ReturnDate == null));
                return Result.Success<RentalDto?>(rental is null ? null : CrudMapping.ToDto(rental));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting active rental for subscriber {SubscriberId}", subscriberId);
                return Result.Failure<RentalDto?>(ErrorCodes.FindError, "Failed to get active rental", ex.Message);
            }
        }

        public async Task<Result<List<RentalDto>>> GetByApplicationUserIdAsync(string applicationUserId)
        {
            if (string.IsNullOrWhiteSpace(applicationUserId))
                return Result.Failure<List<RentalDto>>(ErrorCodes.UserRequired, "A linked user is required");

            try
            {
                var rentals = await OwnedRentalsQuery(applicationUserId)
                    .OrderByDescending(x => x.StartDate)
                    .ToListAsync();
                return Result.Success(rentals.Select(CrudMapping.ToDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting rentals for user {UserId}", applicationUserId);
                return Result.Failure<List<RentalDto>>(ErrorCodes.GetUserRentalsError, "Failed to get rentals", ex.Message);
            }
        }

        public async Task<Result<Guid>> CreateForAdminAsync(RentalCommand command)
        {
            if (command is null)
                return Result.Failure<Guid>(ErrorCodes.InvalidCommand, "Invalid rental command");

            IDbContextTransaction? transaction = null;
            try
            {
                if (_context.Database.IsRelational())
                    transaction = await _context.Database.BeginTransactionAsync();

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
                    CrudMapping.ToDto(subscriber),
                    ids,
                    copies.Select(CrudMapping.ToDto).ToList(),
                    activeCopyCount: activeCopyCount);
                if (!rule.IsSuccess)
                    return Result.Failure<Guid>($"RULE_{rule.Error}", rule.Error.ToString());

                var rental = CreateRentalEntity(rule.Command!);
                _context.Rentals.Add(rental);
                foreach (var copy in copies)
                    copy.IsAvailableForRental = false;

                await _context.SaveChangesAsync();
                if (transaction is not null)
                    await transaction.CommitAsync();
                return Result.Success(rental.Id);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                await RollbackAsync(transaction);
                return Result.Failure<Guid>(RentalWriteErrors.Concurrency(ex, ErrorCodes.StaleRequest, ErrorCodes.CopyChanged));
            }
            catch (Exception ex) when (RentalWriteErrors.IsUniqueViolation(ex))
            {
                await RollbackAsync(transaction);
                return Result.Failure<Guid>(RentalWriteErrors.UniqueConflict(ex, ErrorCodes.CopyChanged));
            }
            catch (Exception ex)
            {
                await RollbackAsync(transaction);
                _logger.LogError(ex, "Error creating rental for subscriber {SubscriberId}", command.SubscriberId);
                return Result.Failure<Guid>(RentalWriteErrors.Fallback(ex, ErrorCodes.CreateError, "Failed to create rental"));
            }
            finally
            {
                if (transaction is not null)
                    await transaction.DisposeAsync();
            }
        }

        public async Task<Result<bool>> ReturnCopyAsync(
            Guid rentalId,
            Guid bookCopyId,
            string? applicationUserId = null,
            DateTime? returnedOnUtc = null)
        {
            if (rentalId == Guid.Empty || bookCopyId == Guid.Empty)
                return Result.Failure<bool>(ErrorCodes.InvalidCopy, "Invalid rental copy");
            if (applicationUserId is not null && string.IsNullOrWhiteSpace(applicationUserId))
                return Result.Failure<bool>(ErrorCodes.UserRequired, "A linked user is required");

            IDbContextTransaction? transaction = null;
            try
            {
                if (_context.Database.IsRelational())
                    transaction = await _context.Database.BeginTransactionAsync();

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
                if (transaction is not null)
                    await transaction.CommitAsync();
                return Result.Success(true);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                await RollbackAsync(transaction);
                return Result.Failure<bool>(RentalWriteErrors.Concurrency(ex, ErrorCodes.CopyChanged, ErrorCodes.CopyChanged));
            }
            catch (Exception ex) when (RentalWriteErrors.IsUniqueViolation(ex))
            {
                await RollbackAsync(transaction);
                return Result.Failure<bool>(RentalWriteErrors.UniqueConflict(ex, ErrorCodes.CopyChanged));
            }
            catch (Exception ex)
            {
                await RollbackAsync(transaction);
                _logger.LogError(ex, "Error returning copy {CopyId}", bookCopyId);
                return Result.Failure<bool>(RentalWriteErrors.Fallback(ex, ErrorCodes.ReturnError, "Failed to return book copy"));
            }
            finally
            {
                if (transaction is not null)
                    await transaction.DisposeAsync();
            }
        }

        public async Task<Result<bool>> ExtendCopyAsync(
            Guid rentalId,
            Guid bookCopyId,
            DateTime? requestedEndDateUtc = null,
            string? applicationUserId = null)
        {
            if (rentalId == Guid.Empty || bookCopyId == Guid.Empty)
                return Result.Failure<bool>(ErrorCodes.InvalidCopy, "Invalid rental copy");
            if (applicationUserId is not null && string.IsNullOrWhiteSpace(applicationUserId))
                return Result.Failure<bool>(ErrorCodes.UserRequired, "A linked user is required");

            IDbContextTransaction? transaction = null;
            try
            {
                if (_context.Database.IsRelational())
                    transaction = await _context.Database.BeginTransactionAsync();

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
                if (transaction is not null)
                    await transaction.CommitAsync();
                return Result.Success(true);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                await RollbackAsync(transaction);
                return Result.Failure<bool>(RentalWriteErrors.Concurrency(ex, ErrorCodes.CopyChanged, ErrorCodes.CopyChanged));
            }
            catch (Exception ex)
            {
                await RollbackAsync(transaction);
                _logger.LogError(ex, "Error extending copy {CopyId}", bookCopyId);
                return Result.Failure<bool>(RentalWriteErrors.Fallback(ex, ErrorCodes.ExtendError, "Failed to extend rental"));
            }
            finally
            {
                if (transaction is not null)
                    await transaction.DisposeAsync();
            }
        }

        public async Task<Result<bool>> PayPenaltyAsync(Guid rentalId)
        {
            if (rentalId == Guid.Empty)
                return Result.Failure<bool>(ErrorCodes.InvalidRental, "Invalid rental");

            IDbContextTransaction? transaction = null;
            try
            {
                if (_context.Database.IsRelational())
                    transaction = await _context.Database.BeginTransactionAsync();

                var rental = await _context.Rentals
                    .Include(x => x.RentalCopies)
                    .FirstOrDefaultAsync(x => x.Id == rentalId);
                if (rental is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, "Rental not found");

                // A penalty can only be settled once every copy is back. Paying
                // while a copy is still out would freeze the fine and let the
                // member keep the book without further charges.
                if (rental.RentalCopies.Any(x => x.ReturnDate == null))
                    return Result.Failure<bool>(ErrorCodes.ActiveCopies, "Return all copies before paying the penalty");
                if (rental.PenaltyPaid)
                    return Result.Success(true);
                if ((rental.TotalFine ?? 0) <= 0)
                    return Result.Failure<bool>(ErrorCodes.NoPenalty, "No penalty is due for this rental");

                rental.PenaltyPaid = true;
                await _context.SaveChangesAsync();
                if (transaction is not null)
                    await transaction.CommitAsync();
                return Result.Success(true);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                await RollbackAsync(transaction);
                return Result.Failure<bool>(RentalWriteErrors.Concurrency(ex, ErrorCodes.CopyChanged, ErrorCodes.CopyChanged));
            }
            catch (Exception ex)
            {
                await RollbackAsync(transaction);
                _logger.LogError(ex, "Error paying penalty for rental {RentalId}", rentalId);
                return Result.Failure<bool>(RentalWriteErrors.Fallback(ex, ErrorCodes.PayError, "Failed to record penalty payment"));
            }
            finally
            {
                if (transaction is not null)
                    await transaction.DisposeAsync();
            }
        }

        public Task<Result<bool>> ReturnCopyForUserAsync(Guid rentalId, Guid bookCopyId, string applicationUserId)
            => ReturnCopyAsync(rentalId, bookCopyId, applicationUserId);

        public Task<Result<bool>> ExtendCopyForUserAsync(
            Guid rentalId,
            Guid bookCopyId,
            string applicationUserId,
            DateTime? requestedEndDateUtc = null)
            => ExtendCopyAsync(rentalId, bookCopyId, requestedEndDateUtc, applicationUserId);

        public async Task<Result<List<RentalDto>>> GetOverdueRentalsAsync()
        {
            try
            {
                var now = DateTime.UtcNow;
                var rentals = await RentalsWithDetails()
                    .Where(x => x.RentalCopies.Any(rc => rc.ReturnDate == null && rc.EndDate < now))
                    .OrderBy(x => x.StartDate)
                    .ToListAsync();
                return Result.Success(rentals.Select(CrudMapping.ToDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting overdue rentals");
                return Result.Failure<List<RentalDto>>(ErrorCodes.GetOverdueError, "Failed to get overdue rentals", ex.Message);
            }
        }

        public async Task<Result<List<RentalDto>>> GetRentalsWithOutstandingFinesAsync()
        {
            try
            {
                var now = DateTime.UtcNow;
                var rentals = await RentalsWithDetails()
                    .Where(x => !x.PenaltyPaid &&
                        x.RentalCopies.Any(rc =>
                            (rc.ReturnDate == null && rc.EndDate < now) ||
                            (rc.ReturnDate != null && rc.ReturnDate > rc.EndDate)))
                    .OrderBy(x => x.StartDate)
                    .ToListAsync();
                return Result.Success(rentals.Select(CrudMapping.ToDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting rentals with outstanding fines");
                return Result.Failure<List<RentalDto>>(ErrorCodes.GetOutstandingFinesError, "Failed to get rentals with outstanding fines", ex.Message);
            }
        }

        private IQueryable<Rental> RentalsWithDetails() => _context.Rentals
            .Include(x => x.Subscriber)
            .Include(x => x.RentalCopies)
                .ThenInclude(rc => rc.BookCopy)
                    .ThenInclude(bc => bc.Book);

        private IQueryable<Rental> OwnedRentalsQuery(string applicationUserId) => RentalsWithDetails()
            .Where(x => x.Subscriber != null && x.Subscriber.ApplicationUserId == applicationUserId);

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

        private static async Task RollbackAsync(IDbContextTransaction? transaction)
        {
            if (transaction is null)
                return;

            try
            {
                await transaction.RollbackAsync();
            }
            catch
            {
                // The original persistence error is the useful one for callers.
            }
        }
    }
}
