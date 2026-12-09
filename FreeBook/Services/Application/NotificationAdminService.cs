using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// The notifications screen previously rendered an empty list and a warning
    /// banner when the query failed; the page result keeps that information so the
    /// controller can set the same <c>TempData</c> flag.
    /// </summary>
    public sealed record NotificationPage(List<NotificationDto> Items, bool LoadFailed, string? ErrorMessage);

    /// <summary>
    /// Use cases for the admin notifications screen: read recent notifications, mark
    /// as read and delete read items. The actions stay silent like the original
    /// controller; only the page load reports a failure through the banner flag.
    /// </summary>
    public sealed class NotificationAdminService
    {
        private readonly INotificationRepository _notifications;

        public NotificationAdminService(INotificationRepository notifications)
        {
            _notifications = notifications;
        }

        public async Task<NotificationPage> GetPageAsync(int take = 100)
        {
            var result = await _notifications.GetRecentAsync(take);
            if (result.IsSuccess)
                return new NotificationPage(result.Value ?? new List<NotificationDto>(), false, null);

            return new NotificationPage(new List<NotificationDto>(), true, result.Error?.Message);
        }

        public async Task MarkReadAsync(Guid id) => await _notifications.MarkReadAsync(id);

        public async Task MarkAllReadAsync() => await _notifications.MarkAllReadAsync();

        public async Task DeleteReadAsync() => await _notifications.DeleteReadAsync();
    }
}
