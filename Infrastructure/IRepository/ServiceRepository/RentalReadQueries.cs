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
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Infrastructure.IRepository.ServiceRepository
{
    /// <summary>
    /// Read side of <see cref="ServicesRental"/>: query composition, filtering and
    /// DTO projection. Logs under the facade's category (<c>ServicesRental</c>) so
    /// existing diagnostics stay unchanged.
    /// </summary>
    internal sealed class RentalReadQueries
    {
        private readonly FreeBookDbContext _context;
        private readonly ILogger _logger;

        public RentalReadQueries(FreeBookDbContext context, ILogger logger)
        {
            _context = context;
            _logger = logger;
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
                return Result.Success<RentalDto?>(rental is null ? null : rental.Adapt<RentalDto>());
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
                return Result.Success(rentals.Select(r => r.Adapt<RentalDto>()).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting all rentals");
                return Result.Failure<List<RentalDto>>(ErrorCodes.GetAllError, "Failed to get rentals", ex.Message);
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
                return Result.Success(rentals.Select(r => r.Adapt<RentalDto>()).ToList());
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
                return Result.Success<RentalDto?>(rental is null ? null : rental.Adapt<RentalDto>());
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
                return Result.Success(rentals.Select(r => r.Adapt<RentalDto>()).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting rentals for user {UserId}", applicationUserId);
                return Result.Failure<List<RentalDto>>(ErrorCodes.GetUserRentalsError, "Failed to get rentals", ex.Message);
            }
        }

        public async Task<Result<List<RentalDto>>> GetOverdueRentalsAsync()
        {
            try
            {
                var now = DateTime.UtcNow;
                var rentals = await RentalsWithDetails()
                    .Where(x => x.RentalCopies.Any(rc => rc.ReturnDate == null && rc.EndDate < now))
                    .OrderBy(x => x.StartDate)
                    .ToListAsync();
                return Result.Success(rentals.Select(r => r.Adapt<RentalDto>()).ToList());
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
                return Result.Success(rentals.Select(r => r.Adapt<RentalDto>()).ToList());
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
    }
}
