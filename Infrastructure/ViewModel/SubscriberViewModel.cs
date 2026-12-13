using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Domin.Resources;
using Infrastructure.ViewModel;

namespace Infrastructure.ViewModel
{
    public class SubscriberViewModel
    {
        public List<SubscriberDto> Subscribers { get; set; } = new();
        public List<AreaDto> Areas { get; set; } = new();
        public List<GovernorateDto> Governorates { get; set; } = new();
        public List<UserDto> ApplicationUsers { get; set; } = new();
        public NewSubscriber NewSubscriber { get; set; } = new();
    }

    public class NewSubscriber
    {
        public string? SubscriberId { get; set; }

        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "FirstName")]
        [MaxLength(100, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MaxLength")]
        [MinLength(5, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "SubscriberNameMinLength")]
        public string FirstName { get; set; } = string.Empty;

        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "LastName")]
        [MaxLength(100, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MaxLength")]
        [MinLength(5, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "SubscriberNameMinLength")]
        public string LastName { get; set; } = string.Empty;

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

        public string? ImageUrl { get; set; }
        public string? ImageThumbnailUrl { get; set; }

        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "AreaName")]
        public Guid AreaId { get; set; }

        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "GovernorateName")]
        public Guid GovernorateId { get; set; }

        [MaxLength(500, ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "MaxLength")]
        public string? Address { get; set; }

        public bool IsBlackListed { get; set; }

        /// <summary>Optional Identity account link; must be a user in the User role.</summary>
        public string? ApplicationUserId { get; set; }

        /// <summary>Preferred e-mail language; empty falls back to the request culture on create.</summary>
        public string? PreferredCulture { get; set; }

        public DateTime DateOfBirth { get; set; } = DateTime.Now.AddYears(-18);
    }
}
