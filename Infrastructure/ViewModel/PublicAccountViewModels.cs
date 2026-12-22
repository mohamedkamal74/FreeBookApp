using System.ComponentModel.DataAnnotations;
using Domin.Resources;

namespace Infrastructure.ViewModel
{
    /// <summary>Anonymous self-service registration for ordinary Bookify users.</summary>
    public sealed class PublicRegisterViewModel
    {
        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "RegisterName")]
        [MaxLength(20, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MaxLength")]
        [MinLength(5, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MinLength")]
        public string? Name { get; set; }

        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "RegisterEmail")]
        [EmailAddress(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "RegisterEmailError")]
        public string? Email { get; set; }

        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "Password")]
        [MinLength(8, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MinLength")]
        [MaxLength(20, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MaxLength")]
        public string? Password { get; set; }

        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "ConfirmPassword")]
        [Compare(nameof(Password), ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "ConfirmPasswordError")]
        public string? ConfirmPassword { get; set; }
    }

    /// <summary>Signed-in account overview. E-mail is displayed but not editable here.</summary>
    public sealed class AccountProfileViewModel
    {
        public string Name { get; set; } = string.Empty;

        [EmailAddress(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "RegisterEmailError")]
        public string Email { get; set; } = string.Empty;

        public string? ImageUrl { get; set; }
        public bool HasPassword { get; set; }
        public bool IsMember { get; set; }
        public MemberMembershipState MembershipState { get; set; }
        public string? MembershipRejectionReason { get; set; }
    }

    /// <summary>First password for an account that was created through Google.</summary>
    public sealed class SetPasswordViewModel
    {
        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "Password")]
        [MinLength(8, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MinLength")]
        [MaxLength(20, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MaxLength")]
        public string? NewPassword { get; set; }

        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "ConfirmPassword")]
        [Compare(nameof(NewPassword), ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "ConfirmPasswordError")]
        public string? ConfirmPassword { get; set; }
    }
}
