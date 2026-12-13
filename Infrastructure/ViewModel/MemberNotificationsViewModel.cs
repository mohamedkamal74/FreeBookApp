using System.Collections.Generic;

namespace Infrastructure.ViewModel
{
    /// <summary>
    /// Read model for the member notification center. The unread count drives the bell
    /// badge so the header does not need a second round trip.
    /// </summary>
    public class MemberNotificationsViewModel
    {
        public List<MemberNotificationDto> Notifications { get; set; } = new();

        public int UnreadCount { get; set; }

        public bool HasUnread => UnreadCount > 0;

        public bool HasRead => Notifications.Exists(n => n.IsRead);
    }
}
