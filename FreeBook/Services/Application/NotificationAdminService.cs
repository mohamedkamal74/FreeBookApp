using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Localization;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Use cases for the admin notifications screen: read recent notifications,
    /// mark as read, and delete read items. Wraps the repository so the controller
    /// only binds input and reports the result.
    /// </summary>
    public sealed class NotificationAdminService
    {
        private readonly INotificationRepository _notifications;
        private readonly FlashPresenter _feedback;

        public NotificationAdminService(
            INotificationRepository notifications,
            FlashPresenter feedback)
        {
            _notifications = notifications;
            _feedback = feedback;
        }

        public async Task<List<NotificationDto>> GetRecentAsync(int take = 100)
        {
            var result = await _notifications.GetRecentAsync(take);
            return result.IsSuccess ? result.Value ?? new List<NotificationDto>() : new List<NotificationDto>();
        }

        public async Task MarkReadAsync(Guid id)
        {
            var result = await _notifications.MarkReadAsync(id);
            _feedback.Report(result, "lbUpdate", "msgNotificationMarkedRead", "lbNotUpdate", "lbMsgNotUpdatedOk");
        }

        public async Task MarkAllReadAsync()
        {
            var result = await _notifications.MarkAllReadAsync();
            _feedback.Report(result, "lbUpdate", "msgNotificationsAllRead", "lbNotUpdate", "lbMsgNotUpdatedOk");
        }

        public async Task DeleteReadAsync()
        {
            var result = await _notifications.DeleteReadAsync();
            _feedback.Report(result, "lbDelete", "msgReadNotificationsDeleted", "lbNotDelete", "lbMsgNotDeletedOk");
        }
    }
}
