using System;
using System.ComponentModel.DataAnnotations;

namespace Domin.Entity
{
    /// <summary>
    /// Member-facing counterpart of <see cref="Notification"/>. Admin alerts and member
    /// alerts are kept apart because the audience, the deep link and the read state are
    /// per person. Rows are mirrored by an email so the in-app center and the mailbox
    /// never disagree about an event.
    /// </summary>
    public enum MemberNotificationKind
    {
        Welcome = 1,
        RentalCreated = 2,
        RentalApproved = 3,
        RentalRejected = 4,
        RentalCancelled = 5,
        RentalReturned = 6,
        RentalExtended = 7,
        SubscriptionRenewed = 8,
        SubscriptionExpiring = 9,
        RentalOverdue = 10,
        FineApplied = 11,
        MembershipApproved = 12
    }

    public class MemberNotification
    {
        public Guid Id { get; set; }

        public Guid SubscriberId { get; set; }

        /// <summary>
        /// Null when the subscriber has no linked Identity account; the event is then
        /// emailed only and no member sees an in-app row.
        /// </summary>
        [MaxLength(450)]
        public string? ApplicationUserId { get; set; }

        public MemberNotificationKind Kind { get; set; }

        /// <summary>
        /// Stable identity of the underlying event so a recurring job or a retried
        /// request cannot create the same row twice.
        /// </summary>
        [Required]
        [MaxLength(200)]
        public string DedupeKey { get; set; } = null!;

        [MaxLength(300)]
        public string? BookTitle { get; set; }

        /// <summary>Days until expiry, days overdue, or the fine duration.</summary>
        public int? Days { get; set; }

        public decimal? Amount { get; set; }

        [MaxLength(10)]
        public string? Currency { get; set; }

        [MaxLength(300)]
        public string? TargetUrl { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        public bool IsRead { get; set; }

        public DateTime? ReadOn { get; set; }
    }
}
