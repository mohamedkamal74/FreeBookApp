using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Domin.Resources;
using Infrastructure.Common;

namespace Infrastructure.ViewModel
{
    /// <summary>DTO-owned status so contracts and views never expose Domin entities.</summary>
    public enum MembershipRequestStatusDto
    {
        Pending = 1,
        Approved = 2,
        Rejected = 3
    }

    /// <summary>The four states the member portal can show for a signed-in user.</summary>
    public enum MemberMembershipState
    {
        None = 0,
        Pending = 1,
        Rejected = 2,
        ApprovedInactive = 3,
        Active = 4
    }

    public sealed record MemberMembershipStatus(
        MemberMembershipState State,
        string? RejectionReason);

    public class MembershipRequestDto
    {
        public Guid Id { get; set; }
        public string ApplicationUserId { get; set; } = string.Empty;
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public string FullName => $"{FirstName} {LastName}";
        public DateTime DateOfBirth { get; set; }
        public string NationalId { get; set; } = string.Empty;
        public string MobileNumber { get; set; } = string.Empty;
        public bool HasWhatsApp { get; set; }
        public string Email { get; set; } = string.Empty;
        public Guid AreaId { get; set; }
        public Guid GovernorateId { get; set; }
        public string? Address { get; set; }
        public string? PreferredCulture { get; set; }
        public DateTime CreatedOn { get; set; }
        public DateTime? ReviewedOn { get; set; }
        public string? ReviewedByUserId { get; set; }
        public MembershipRequestStatusDto Status { get; set; } = MembershipRequestStatusDto.Pending;
        public string? RejectionReason { get; set; }
    }

    public class MembershipRequestCommand
    {
        public string ApplicationUserId { get; set; } = string.Empty;
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public DateTime DateOfBirth { get; set; }
        public string NationalId { get; set; } = string.Empty;
        public string MobileNumber { get; set; } = string.Empty;
        public bool HasWhatsApp { get; set; }
        public string Email { get; set; } = string.Empty;
        public Guid AreaId { get; set; }
        public Guid GovernorateId { get; set; }
        public string? Address { get; set; }
        public string? PreferredCulture { get; set; }
    }

    /// <summary>Admin-controlled dates for the subscription created on approval.</summary>
    public class MembershipApprovalCommand
    {
        public DateTime StartDate { get; set; } = DateTime.UtcNow.Date;
        public DateTime EndDate { get; set; } = DateTime.UtcNow.Date.AddDays(30);
        public string? ReviewedById { get; set; }
    }

    public class MembershipRejectionCommand
    {
        [MaxLength(500, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MaxLength")]
        public string? Reason { get; set; }
        public string? ReviewedById { get; set; }
    }

    /// <summary>Fields a member submits to apply for a library membership.</summary>
    public class MembershipRequestForm
    {
        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "FirstName")]
        [MaxLength(100, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MaxLength")]
        [MinLength(5, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "SubscriberNameMinLength")]
        public string FirstName { get; set; } = string.Empty;

        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "LastName")]
        [MaxLength(100, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MaxLength")]
        [MinLength(5, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "SubscriberNameMinLength")]
        public string LastName { get; set; } = string.Empty;

        [ValidBirthDate]
        public DateTime DateOfBirth { get; set; } = DateTime.UtcNow.Date.AddYears(-18);

        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "NationalId")]
        [MaxLength(20, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MaxLength")]
        [MinLength(10, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MinLength")]
        public string NationalId { get; set; } = string.Empty;

        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MobileNumber")]
        [MaxLength(20, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MaxLength")]
        [MinLength(8, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MobileNumberInvalid")]
        [RegularExpression(@"^[0-9]{8}$", ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MobileNumberInvalid")]
        public string MobileNumber { get; set; } = string.Empty;

        public bool HasWhatsApp { get; set; }

        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "Email")]
        [EmailAddress(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "RegisterEmailError")]
        [MaxLength(100, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MaxLength")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "GovernorateName")]
        public Guid GovernorateId { get; set; }

        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "AreaName")]
        public Guid AreaId { get; set; }

        [MaxLength(500, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MaxLength")]
        public string? Address { get; set; }

        public static MembershipRequestForm FromDto(MembershipRequestDto request) => new()
        {
            FirstName = request.FirstName,
            LastName = request.LastName,
            DateOfBirth = request.DateOfBirth,
            NationalId = request.NationalId,
            MobileNumber = request.MobileNumber,
            HasWhatsApp = request.HasWhatsApp,
            Email = request.Email,
            GovernorateId = request.GovernorateId,
            AreaId = request.AreaId,
            Address = request.Address
        };
    }

    public class MemberMembershipViewModel
    {
        public MembershipRequestForm Request { get; set; } = new();
        public MembershipRequestDto? Existing { get; set; }
        public List<AreaDto> Areas { get; set; } = new();
        public List<GovernorateDto> Governorates { get; set; } = new();
        public MemberMembershipState State { get; set; }
        public string? RejectionReason { get; set; }

        /// <summary>Reapply is only offered after a rejection or before the first request.</summary>
        public bool CanSubmit => State is MemberMembershipState.None or MemberMembershipState.Rejected;
    }

    public class AdminMembershipRequestsViewModel
    {
        public List<MembershipRequestDto> Requests { get; set; } = new();
        public MembershipApprovalCommand Approval { get; set; } = new();
        public MembershipRejectionCommand Rejection { get; set; } = new();
        public MembershipRequestStatusDto? Status { get; set; }
    }
}
