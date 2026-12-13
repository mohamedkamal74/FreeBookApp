using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Domin.Entity
{
    public class Subscriber
    {
        public Guid Id { get; set; }

        [Required(ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "FirstName")]
        [MaxLength(100, ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "MaxLength")]
        [MinLength(5, ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "SubscriberNameMinLength")]
        public string FirstName { get; set; } = null!;

        [Required(ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "LastName")]
        [MaxLength(100, ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "MaxLength")]
        [MinLength(5, ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "SubscriberNameMinLength")]
        public string LastName { get; set; } = null!;

        public DateTime DateOfBirth { get; set; }

        [Required(ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "NationalId")]
        [MaxLength(20, ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "MaxLength")]
        [MinLength(10, ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "MinLength")]
        public string NationalId { get; set; } = null!;

        [Required(ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "MobileNumber")]
        [MaxLength(20, ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "MaxLength")]
        [MinLength(8, ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "MobileNumberInvalid")]
        [RegularExpression(@"^[0-9]{8}$", ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "MobileNumberInvalid")]
        public string MobileNumber { get; set; } = null!;

        public bool HasWhatsApp { get; set; }

        [Required(ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "Email")]
        [EmailAddress(ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "RegisterEmailError")]
        [MaxLength(100, ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "MaxLength")]
        public string Email { get; set; } = null!;

        public string? ImageUrl { get; set; }

        public string? ImageThumbnailUrl { get; set; }

        public Guid AreaId { get; set; }
        public Area? Area { get; set; }

        public Guid GovernorateId { get; set; }
        public Governorate? Governorate { get; set; }

        [MaxLength(500, ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "MaxLength")]
        public string? Address { get; set; }

        public bool IsBlackListed { get; set; } = false;

        /// <summary>
        /// Preferred language for outgoing mail and in-app messages. Background jobs have
        /// no request culture, so this is the only reliable per-member signal. Falls back
        /// to the configured default when empty.
        /// </summary>
        [MaxLength(10)]
        public string? PreferredCulture { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Optional link to the Identity account that may place rental requests.
        /// The navigation is configured in Infrastructure to keep Domin free of
        /// Identity/Infrastructure references.
        /// </summary>
        public string? ApplicationUserId { get; set; }

        /// <summary>
        /// Optimistic concurrency token for renewal writes. Two renewals racing for the
        /// same subscriber conflict here and the loser is reported as STALE_REQUEST.
        /// </summary>
        public byte[]? RowVersion { get; set; }

        /// <summary>
        /// Bumped in the same SaveChanges as a renewal so the rowversion guard has an
        /// actual update to check, and so the last renewal time is auditable.
        /// </summary>
        public DateTime? LastRenewalOn { get; set; }

        public ICollection<Subscription> Subscriptions { get; set; } = new List<Subscription>();

        public ICollection<Rental> Rentals { get; set; } = new List<Rental>();

        public string FullName => $"{FirstName} {LastName}";
    }
}
