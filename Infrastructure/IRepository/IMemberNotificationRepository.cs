using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Infrastructure.Common;
using Infrastructure.ViewModel;

namespace Infrastructure.IRepository
{
    /// <summary>
    /// Persistence for the member in-app inbox. Every query is scoped to the signed-in
    /// Identity user so a member can never read or clear another member's rows.
    /// </summary>
    public interface IMemberNotificationRepository
    {
        Task<Result<List<MemberNotificationDto>>> GetForUserAsync(string applicationUserId, int take = 50);

        Task<Result<int>> GetUnreadCountAsync(string applicationUserId);

        /// <returns><c>true</c> when a row was created, <c>false</c> when the dedupe key already existed.</returns>
        Task<Result<bool>> UpsertAsync(MemberNotificationCommand command);

        Task<Result<bool>> MarkReadAsync(Guid id, string applicationUserId);

        Task<Result<int>> MarkAllReadAsync(string applicationUserId);

        Task<Result<int>> DeleteReadAsync(string applicationUserId);
    }
}
