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
    /// Read side of <see cref="ServicesRentalRequest"/>: listing and lookup with the
    /// subscriber, book and copy details the admin and member views need. Logs under
    /// the facade's category (<c>ServicesRentalRequest</c>) so diagnostics stay unchanged.
    /// </summary>
    internal sealed class RentalRequestReadQueries
    {
        private readonly FreeBookDbContext _context;
        private readonly ILogger _logger;

        public RentalRequestReadQueries(FreeBookDbContext context, ILogger logger)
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
                return Result.Success(requests.Select(r => r.Adapt<RentalRequestDto>()).ToList());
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
                return Result.Success<RentalRequestDto?>(request is null ? null : request.Adapt<RentalRequestDto>());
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
                return Result.Success<RentalRequestDto?>(request is null ? null : request.Adapt<RentalRequestDto>());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding rental request {Id}", id);
                return Result.Failure<RentalRequestDto?>(ErrorCodes.FindError, "Failed to find rental request", ex.Message);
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
                return Result.Success(requests.Select(r => r.Adapt<RentalRequestDto>()).ToList());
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
                return Result.Success(requests.Select(r => r.Adapt<RentalRequestDto>()).ToList());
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
                return Result.Success<RentalRequestDto?>(request is null ? null : request.Adapt<RentalRequestDto>());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding rental requests for user {UserId}", applicationUserId);
                return Result.Failure<RentalRequestDto?>(ErrorCodes.FindError, "Failed to find rental request", ex.Message);
            }
        }

        private IQueryable<RentalRequest> QueryWithDetails() => _context.RentalRequests
            .Include(x => x.Subscriber)
                .ThenInclude(s => s!.Subscriptions)
            .Include(x => x.Book)
            .Include(x => x.BookCopy);
    }
}
