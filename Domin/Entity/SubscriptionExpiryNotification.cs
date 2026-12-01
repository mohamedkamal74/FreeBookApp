using System;
using System.ComponentModel.DataAnnotations;

namespace Domin.Entity
{
    /// <summary>
    /// Tracks which subscription expiry stages have already been emailed. The unique
    /// index on (SubscriptionId, StageDays, Channel) keeps recurring job runs from
    /// sending the same reminder twice.
    /// </summary>
    public class SubscriptionExpiryNotification
    {
        public Guid Id { get; set; }

        public Guid SubscriptionId { get; set; }

        /// <summary>The warning window, for example 7, 3, or 1 day before expiry.</summary>
        public int StageDays { get; set; }

        [Required]
        [MaxLength(50)]
        public string Channel { get; set; } = "Email";

        [Required]
        [MaxLength(256)]
        [EmailAddress]
        public string RecipientEmail { get; set; } = null!;

        [Required]
        [MaxLength(10)]
        public string Culture { get; set; } = "en";

        public DateTime NotifiedOn { get; set; } = DateTime.UtcNow;
    }
}
