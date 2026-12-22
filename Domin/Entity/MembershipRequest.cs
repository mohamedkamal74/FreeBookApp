using System;
using System.ComponentModel.DataAnnotations;

namespace Domin.Entity
{
    /// <summary>Lifecycle of a self-service membership application.</summary>
    public enum MembershipRequestStatus
    {
        Pending = 1,
        Approved = 2,
        Rejected = 3
    }

    /// <summary>
    /// Membership details submitted by a signed-in Identity user. Approval creates the
    /// linked Subscriber and its first Subscription in one write, so the request row is
    /// also the audit record of what the member asked for.
    /// </summary>
    public class MembershipRequest
    {
        public Guid Id { get; set; }

        [MaxLength(450)]
        public string ApplicationUserId { get; set; } = null!;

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

        public Guid AreaId { get; set; }
        public Guid GovernorateId { get; set; }

        [MaxLength(500, ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "MaxLength")]
        public string? Address { get; set; }

        [MaxLength(10)]
        public string? PreferredCulture { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public DateTime? ReviewedOn { get; set; }

        [MaxLength(450)]
        public string? ReviewedByUserId { get; set; }

        public MembershipRequestStatus Status { get; set; } = MembershipRequestStatus.Pending;

        [MaxLength(500, ErrorMessageResourceType = typeof(Resources.ResourceData), ErrorMessageResourceName = "MaxLength")]
        public string? RejectionReason { get; set; }

        /// <summary>SQL Server concurrency token used when approving or rejecting a request.</summary>
        public byte[]? RowVersion { get; set; }

        public string FullName => $"{FirstName} {LastName}";
    }
}
