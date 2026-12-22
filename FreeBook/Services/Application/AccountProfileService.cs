using System;
using System.Threading.Tasks;
using Domin.Entity;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Self-service account profile. Only the display name and avatar are editable;
    /// e-mail, roles, active state and subscription are deliberately read-only here.
    /// </summary>
    public sealed class AccountProfileService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly UserImageStorage _images;
        private readonly MembershipService _membership;

        public AccountProfileService(
            UserManager<ApplicationUser> userManager,
            UserImageStorage images,
            MembershipService membership)
        {
            _userManager = userManager;
            _images = images;
            _membership = membership;
        }

        public async Task<AccountProfileViewModel?> GetAsync(string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return null;

            var isMember = await _userManager.IsInRoleAsync(user, "User");
            var membership = isMember
                ? await _membership.GetStatusAsync(userId)
                : new MemberMembershipStatus(MemberMembershipState.None, null);
            var imageUser = user.ImageUser;
            return new AccountProfileViewModel
            {
                Name = user.Name ?? user.Email ?? string.Empty,
                Email = user.Email ?? string.Empty,
                ImageUrl = string.IsNullOrWhiteSpace(imageUser)
                    ? null
                    : $"{Helper.PathImageUser}/{imageUser}",
                HasPassword = await _userManager.HasPasswordAsync(user),
                IsMember = isMember,
                MembershipState = membership.State,
                MembershipRejectionReason = membership.RejectionReason
            };
        }

        public async Task<Result> UpdateAsync(string userId, string? name, IFormFile? imageFile)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return Result.Failure(ErrorCodes.UserNotFound, "User not found");

            var trimmedName = name?.Trim() ?? string.Empty;
            if (trimmedName.Length is < 5 or > 20)
                return Result.Failure(ErrorCodes.InvalidRequest, "Display name must be 5 to 20 characters");

            string? newImageName = null;
            if (imageFile is not null && imageFile.Length > 0)
            {
                var saved = await _images.SaveAsync(imageFile, userId);
                if (!saved.IsSuccess)
                    return saved;
                newImageName = saved.Value;
            }

            var oldImageName = user.ImageUser;
            user.Name = trimmedName;
            if (newImageName is not null)
                user.ImageUser = newImageName;

            var updated = await _userManager.UpdateAsync(user);
            if (!updated.Succeeded)
            {
                _images.Delete(newImageName);
                return Result.Failure(ErrorCodes.UserUpdateFailed, "Failed to update profile");
            }

            if (newImageName is not null)
                _images.Delete(oldImageName);

            await _userManager.UpdateSecurityStampAsync(user);
            return Result.Success();
        }
    }
}
