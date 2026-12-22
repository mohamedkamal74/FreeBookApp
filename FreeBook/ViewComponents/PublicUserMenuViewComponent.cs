using System.Threading.Tasks;
using Domin.Entity;
using FreeBook.Services.Application;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.ViewComponents
{
    /// <summary>Small read model for the public header's account menu.</summary>
    public sealed class PublicUserMenuModel
    {
        public string DisplayName { get; init; } = string.Empty;
        public string? Email { get; init; }
        public string? ImageUrl { get; init; }
        public bool HasPassword { get; init; }
        public bool IsMember { get; init; }
        public MemberMembershipState MembershipState { get; init; }
        public string? MembershipRejectionReason { get; init; }
    }

    /// <summary>
    /// Builds the signed-in visitor's header identity chip: image or person icon,
    /// display name, and account actions (change password and sign out).
    /// </summary>
    public class PublicUserMenuViewComponent : ViewComponent
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly MembershipService _membership;

        public PublicUserMenuViewComponent(
            UserManager<ApplicationUser> userManager,
            MembershipService membership)
        {
            _userManager = userManager;
            _membership = membership;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var user = await _userManager.GetUserAsync(UserClaimsPrincipal);
            var displayName = user?.Name;
            if (string.IsNullOrWhiteSpace(displayName))
                displayName = user?.FullName;
            if (string.IsNullOrWhiteSpace(displayName))
                displayName = user?.UserName;
            if (string.IsNullOrWhiteSpace(displayName))
                displayName = UserClaimsPrincipal.Identity?.Name;

            var imageUser = user?.ImageUser;
            var imageUrl = string.IsNullOrWhiteSpace(imageUser)
                ? null
                : $"{Helper.PathImageUser}/{imageUser}";

            var isMember = user is not null && await _userManager.IsInRoleAsync(user, "User");
            var membership = isMember
                ? await _membership.GetStatusAsync(user!.Id)
                : new MemberMembershipStatus(MemberMembershipState.None, null);

            return View(new PublicUserMenuModel
            {
                DisplayName = displayName ?? string.Empty,
                Email = user?.Email,
                ImageUrl = imageUrl,
                HasPassword = user is not null && await _userManager.HasPasswordAsync(user),
                IsMember = isMember,
                MembershipState = membership.State,
                MembershipRejectionReason = membership.RejectionReason
            });
        }
    }
}
