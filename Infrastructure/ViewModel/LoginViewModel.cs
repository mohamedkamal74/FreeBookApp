using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Domin.Resources;

namespace Infrastructure.ViewModel
{
    public class LoginViewModel
    {
        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "RegisterEmail")]
        [EmailAddress]
        public string? Email { get; set; }
        [Required(ErrorMessageResourceType = typeof(ResourceData), ErrorMessageResourceName = "Password")]

        public string? Password { get; set; }
        public bool RememberMe { get; set; }

        /// <summary>
        /// Local page to return to after sign-in. The controller validates this with
        /// Url.IsLocalUrl before redirecting so it cannot become an open redirect.
        /// </summary>
        public string? ReturnUrl { get; set; }
    }
}
