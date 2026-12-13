using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Infrastructure.Common;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Use cases for the member notification center. Every call is scoped to the signed-in
    /// Identity user; the repository enforces that scope so a member can never read or
    /// clear another member's rows.
    /// </summary>
    public sealed class MemberNotificationInboxService
    {
        private readonly IMemberNotificationRepository _notifications;

        public MemberNotificationInboxService(IMemberNotificationRepository notifications)
        {
            _notifications = notifications;
        }

        public async Task<MemberNotificationsViewModel> GetAsync(string applicationUserId)
        {
            var list = await _notifications.GetForUserAsync(applicationUserId);
            var unread = await _notifications.GetUnreadCountAsync(applicationUserId);

            return new MemberNotificationsViewModel
            {
                Notifications = list.IsSuccess
                    ? list.Value ?? new List<MemberNotificationDto>()
                    : new List<MemberNotificationDto>(),
                UnreadCount = unread.IsSuccess ? unread.Value : 0
            };
        }

        public Task<Result<bool>> MarkReadAsync(Guid id, string applicationUserId) =>
            _notifications.MarkReadAsync(id, applicationUserId);

        public Task<Result<int>> MarkAllReadAsync(string applicationUserId) =>
            _notifications.MarkAllReadAsync(applicationUserId);

        public Task<Result<int>> DeleteReadAsync(string applicationUserId) =>
            _notifications.DeleteReadAsync(applicationUserId);

        public async Task<int> GetUnreadCountAsync(string? applicationUserId)
        {
            if (string.IsNullOrWhiteSpace(applicationUserId))
                return 0;

            var result = await _notifications.GetUnreadCountAsync(applicationUserId);
            return result.IsSuccess ? result.Value : 0;
        }
    }
}
