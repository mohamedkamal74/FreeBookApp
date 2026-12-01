using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Infrastructure.Common;

namespace Infrastructure.IRepository
{
    public interface ISubscriptionExpiryNotificationRepository
    {
        /// <summary>
        /// Returns the set of "{subscriptionId}:{stageDays}" keys already emailed
        /// for the given channel.
        /// </summary>
        Task<Result<HashSet<string>>> GetNotifiedKeysAsync(string channel = "Email");

        /// <summary>
        /// Records that a subscription stage was emailed. Returns false when another
        /// worker inserted the same row first.
        /// </summary>
        Task<Result<bool>> RecordAsync(
            Guid subscriptionId,
            int stageDays,
            string recipientEmail,
            string channel = "Email",
            string culture = "en");

        /// <summary>
        /// Removes old reminder records. Intended for maintenance jobs.
        /// </summary>
        Task<Result<int>> DeleteOlderThanAsync(DateTime cutoffUtc);
    }
}
