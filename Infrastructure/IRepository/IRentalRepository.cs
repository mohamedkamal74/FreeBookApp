using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Infrastructure.Common;
using Infrastructure.ViewModel;

namespace Infrastructure.IRepository
{
    public interface IRentalRepository : IServiceRepository<RentalDto, RentalCommand>
    {
        Task<Result<List<RentalDto>>> GetOverdueRentalsAsync();

        /// <summary>
        /// Rentals that still need a fine calculation: a copy is overdue, or a copy
        /// was returned late and the penalty has not been settled yet.
        /// </summary>
        Task<Result<List<RentalDto>>> GetRentalsWithOutstandingFinesAsync();

        Task<Result<List<RentalDto>>> GetActiveRentalsAsync();
        Task<Result<List<RentalDto>>> GetFilteredAsync(string? filter);
        Task<Result<RentalDto?>> GetActiveRentalBySubscriberAsync(Guid subscriberId);
        Task<Result<List<RentalDto>>> GetByApplicationUserIdAsync(string applicationUserId);
        Task<Result<Guid>> CreateForAdminAsync(RentalCommand command);
        Task<Result<bool>> ReturnCopyAsync(
            Guid rentalId,
            Guid bookCopyId,
            string? applicationUserId = null,
            DateTime? returnedOnUtc = null);
        Task<Result<bool>> ExtendCopyAsync(
            Guid rentalId,
            Guid bookCopyId,
            DateTime? requestedEndDateUtc = null,
            string? applicationUserId = null);
        Task<Result<bool>> PayPenaltyAsync(Guid rentalId);
        Task<Result<bool>> ReturnCopyForUserAsync(Guid rentalId, Guid bookCopyId, string applicationUserId);
        Task<Result<bool>> ExtendCopyForUserAsync(
            Guid rentalId,
            Guid bookCopyId,
            string applicationUserId,
            DateTime? requestedEndDateUtc = null);
    }
}
