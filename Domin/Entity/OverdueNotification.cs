using System;
using System.ComponentModel.DataAnnotations;

namespace Domin.Entity
{
    /// <summary>
    /// Tracks which overdue rental copies have already been notified to prevent duplicate emails.
    /// </summary>
    public class OverdueNotification
    {
        public Guid Id { get; set; }

        public Guid RentalCopyId { get; set; }

        [Required]
        [MaxLength(50)]
        public string Channel { get; set; } = "Email"; // Email, Push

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
