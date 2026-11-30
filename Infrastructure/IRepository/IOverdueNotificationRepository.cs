using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Infrastructure.Common;

namespace Infrastructure.IRepository
{
    public interface IOverdueNotificationRepository
    {
        /// <summary>
        /// Returns the set of RentalCopyIds that have already been notified for the given channel.
        /// </summary>
        Task<Result<HashSet<Guid>>> GetNotifiedCopyIdsAsync(string channel = "Email");

        /// <summary>
        /// Records that a rental copy has been notified.
        /// </summary>
        Task<Result<bool>> RecordAsync(Guid rentalCopyId, string recipientEmail, string channel = "Email", string culture = "en");

        /// <summary>
        /// Removes notification records older than the specified cutoff (for maintenance).
        /// </summary>
        Task<Result<int>> DeleteOlderThanAsync(DateTime cutoffUtc);
    }
}
