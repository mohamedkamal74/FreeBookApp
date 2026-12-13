using System;
using System.ComponentModel.DataAnnotations;

namespace Domin.Entity
{
    /// <summary>
    /// Durable outbox row. Application code writes the row inside the same request that
    /// caused the event; a Hangfire worker drains it later, so a slow or failing SMTP
    /// server never blocks a rental or a renewal and every send is retriable/auditable.
    /// </summary>
    public enum EmailOutboxStatus
    {
        Pending = 0,
        Sending = 1,
        Sent = 2,
        Failed = 3,

        /// <summary>Retries exhausted; kept for diagnostics and never claimed again.</summary>
        Abandoned = 4
    }

    public class EmailOutboxMessage
    {
        public Guid Id { get; set; }

        /// <summary>Template family (for example <c>RentalApprovedEmail</c>) for diagnostics.</summary>
        [Required]
        [MaxLength(100)]
        public string Kind { get; set; } = null!;

        /// <summary>
        /// Optional unique key so a re-run of a job cannot enqueue the same message twice.
        /// The database enforces uniqueness with a filtered index.
        /// </summary>
        [MaxLength(200)]
        public string? DedupeKey { get; set; }

        [Required]
        [MaxLength(256)]
        [EmailAddress]
        public string ToEmail { get; set; } = null!;

        [Required]
        [MaxLength(300)]
        public string Subject { get; set; } = null!;

        [Required]
        public string HtmlBody { get; set; } = null!;

        public string? TextBody { get; set; }

        [Required]
        [MaxLength(10)]
        public string Culture { get; set; } = "ar";

        public EmailOutboxStatus Status { get; set; } = EmailOutboxStatus.Pending;

        public int Attempts { get; set; }

        public DateTime? NextAttemptOn { get; set; }

        [MaxLength(2000)]
        public string? LastError { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        public DateTime? SentOn { get; set; }

        /// <summary>Rental, subscription or request id this message belongs to.</summary>
        public Guid? RelatedEntityId { get; set; }
    }
}
