using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Common;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Create/update/delete accounts, including avatar handling and the guards that
    /// keep at least one active administrator. The controller only binds the form
    /// and reports the outcome.
    /// </summary>
    public sealed class UserManagementService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly UserImageStorage _images;
        private readonly IMemberNotificationService _notifications;
        private readonly ILogger<UserManagementService> _logger;

        public UserManagementService(
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager,
            UserImageStorage images,
            IMemberNotificationService notifications,
            ILogger<UserManagementService> logger)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _images = images;
            _notifications = notifications;
            _logger = logger;
        }

        /// <returns>True when an account was created, false when one was updated.</returns>
        public async Task<Result<bool>> SaveAsync(
            NewRegister input,
            IFormFile? imageFile,
            string? currentUserId)
        {
            var userId = input.Id?.Trim();
            var isCreate = string.IsNullOrWhiteSpace(userId);

            ApplicationUser? existingUser = null;
            IList<string> oldRoles = Array.Empty<string>();
            string? newRoleName = null;
            string? oldImageName = null;
            var wasActive = false;

            if (!isCreate)
            {
                existingUser = await _userManager.FindByIdAsync(userId!);
                if (existingUser is null)
                    return Result.Failure<bool>(ErrorCodes.UserNotFound, "User not found");

                newRoleName = input.RoleName?.Trim();
                if (string.IsNullOrWhiteSpace(newRoleName) ||
                    !await _roleManager.RoleExistsAsync(newRoleName))
                {
                    return Result.Failure<bool>(ErrorCodes.RoleNotFound, "Role not found");
                }

                oldRoles = await _userManager.GetRolesAsync(existingUser);
                var wasAdmin = oldRoles.Contains(Helper.Admin, StringComparer.Ordinal);
                var willBeAdmin = string.Equals(newRoleName, Helper.Admin, StringComparison.Ordinal);
                var isSelf = string.Equals(existingUser.Id, currentUserId, StringComparison.Ordinal);
                wasActive = existingUser.ActiveUser;

                if (wasAdmin && !willBeAdmin)
                {
                    if (isSelf)
                        return Result.Failure<bool>(ErrorCodes.CannotChangeOwnAdminRole, "Cannot change own admin role");

                    if (await IsLastAdminAsync(existingUser))
                        return Result.Failure<bool>(ErrorCodes.CannotRemoveLastAdminRole, "Cannot remove the last admin");
                }

                if (wasActive && !input.ActiveUser && await IsLastActiveAdminAsync(existingUser))
                    return Result.Failure<bool>(ErrorCodes.CannotDeactivateLastAdmin, "Cannot deactivate the last admin");

                // The database is the source of truth for the current image; a posted
                // image name is never trusted.
                oldImageName = existingUser.ImageUser;
            }

            string? newImageName = null;
            if (imageFile is { Length: > 0 })
            {
                var saved = await _images.SaveAsync(imageFile, userId);
                if (!saved.IsSuccess)
                    return Result.Failure<bool>(saved.Error!);

                newImageName = saved.Value;
            }

            if (isCreate)
                return await CreateAsync(input, newImageName);

            return await UpdateAsync(
                existingUser!,
                input,
                newRoleName!,
                oldRoles,
                oldImageName,
                newImageName,
                wasActive);
        }

        public async Task<Result> DeleteAsync(string userId, string? currentUserId)
        {
            var user = await _userManager.Users.FirstOrDefaultAsync(x => x.Id == userId);
            if (user is null)
                return Result.Success();

            if (string.Equals(user.Id, currentUserId, StringComparison.Ordinal))
                return Result.Failure(ErrorCodes.CannotDeleteSelf, "Cannot delete your own account");

            if (await IsLastAdminAsync(user))
                return Result.Failure(ErrorCodes.CannotDeleteLastAdmin, "Cannot delete the last admin");

            var imageUser = user.ImageUser;
            try
            {
                // Delete the account first. Identity cascades role rows, and a failed
                // delete (for example a subscriber that still references the user)
                // leaves the account, roles and image untouched.
                var deleteResult = await _userManager.DeleteAsync(user);
                if (!deleteResult.Succeeded)
                {
                    _logger.LogWarning(
                        "Failed to delete user {UserId}: {Errors}",
                        user.Id,
                        string.Join("; ", deleteResult.Errors.Select(error => error.Description)));
                    return Result.Failure(ErrorCodes.UserDeleteFailed, "Failed to delete user");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting user {UserId}", user.Id);
                return Result.Failure(ErrorCodes.UserDeleteFailed, "Failed to delete user");
            }

            if (!string.IsNullOrWhiteSpace(imageUser) && imageUser != Guid.Empty.ToString())
                _images.Delete(imageUser);

            return Result.Success();
        }

        private async Task<Result<bool>> CreateAsync(NewRegister input, string? newImageName)
        {
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid().ToString(),
                Name = input.Name,
                UserName = input.Email,
                Email = input.Email,
                ActiveUser = input.ActiveUser,
                ImageUser = newImageName ?? string.Empty
            };

            var result = await _userManager.CreateAsync(user, input.Password!);
            if (!result.Succeeded)
            {
                _images.Delete(newImageName);
                return Result.Failure<bool>(ErrorCodes.UserCreateFailed, "Failed to create user");
            }

            var roleResult = await _userManager.AddToRoleAsync(user, input.RoleName!);
            if (!roleResult.Succeeded)
                return Result.Failure<bool>(ErrorCodes.UserCreateFailed, "Failed to assign role");

            await _notifications.WelcomeAccountAsync(user.Name ?? input.Name, user.Email ?? input.Email);
            return Result.Success(true);
        }

        private async Task<Result<bool>> UpdateAsync(
            ApplicationUser user,
            NewRegister input,
            string newRoleName,
            IList<string> oldRoles,
            string? oldImageName,
            string? newImageName,
            bool wasActive)
        {
            user.Name = input.Name;
            user.UserName = input.Email;
            user.Email = input.Email;
            user.ActiveUser = input.ActiveUser;
            if (newImageName is not null)
                user.ImageUser = newImageName;

            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                _images.Delete(newImageName);
                return Result.Failure<bool>(ErrorCodes.UserUpdateFailed, "Failed to update user");
            }

            // The new image is now referenced by the account; the old file can go.
            if (newImageName is not null)
                _images.Delete(oldImageName);

            // Add the new role first so a failed assignment cannot leave the
            // account with no roles at all.
            if (!oldRoles.Contains(newRoleName, StringComparer.Ordinal))
            {
                var addRole = await _userManager.AddToRoleAsync(user, newRoleName);
                if (!addRole.Succeeded)
                    return Result.Failure<bool>(ErrorCodes.UserUpdateFailed, "Failed to assign role");
            }

            var rolesToRemove = oldRoles
                .Where(roleName => !string.Equals(roleName, newRoleName, StringComparison.Ordinal))
                .ToList();
            if (rolesToRemove.Count > 0)
                await _userManager.RemoveFromRolesAsync(user, rolesToRemove);

            if (wasActive && !user.ActiveUser)
            {
                // Invalidate existing cookies for the deactivated account.
                await _userManager.UpdateSecurityStampAsync(user);
            }

            return Result.Success(false);
        }

        /// <summary>True when <paramref name="user"/> is the only account holding the Admin role.</summary>
        private async Task<bool> IsLastAdminAsync(ApplicationUser user)
        {
            if (!await _userManager.IsInRoleAsync(user, Helper.Admin))
                return false;

            var admins = await _userManager.GetUsersInRoleAsync(Helper.Admin);
            return admins.All(admin => admin.Id == user.Id);
        }

        /// <summary>True when <paramref name="user"/> is the only active account holding the Admin role.</summary>
        private async Task<bool> IsLastActiveAdminAsync(ApplicationUser user)
        {
            if (!await _userManager.IsInRoleAsync(user, Helper.Admin))
                return false;

            var admins = await _userManager.GetUsersInRoleAsync(Helper.Admin);
            return admins
                .Where(admin => admin.Id != user.Id)
                .All(admin => !admin.ActiveUser);
        }
    }
}
