using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Domin.Entity
{
    public class PaymentIntent
    {
        public Guid Id { get; set; }

        public Guid SubscriberId { get; set; }

        [Required]
        [MaxLength(50)]
        public string Provider { get; set; } = "Manual"; // Manual, Stripe

        [Required]
        [MaxLength(50)]
        public string Status { get; set; } = "Pending"; // Pending, Succeeded, Failed

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [Required]
        [MaxLength(3)]
        public string Currency { get; set; } = "USD";

        [MaxLength(256)]
        public string? ExternalId { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        public DateTime? CompletedOn { get; set; }

        [MaxLength(500)]
        public string? FailureReason { get; set; }

        // Navigation
        [ForeignKey(nameof(SubscriberId))]
        public Subscriber? Subscriber { get; set; }
    }
}
