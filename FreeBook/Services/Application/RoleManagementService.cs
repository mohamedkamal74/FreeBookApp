using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Common;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Role create/update/delete with the guards that protect the built-in roles
    /// referenced by authorization attributes and external-login provisioning.
    /// </summary>
    public sealed class RoleManagementService
    {
        private const string DefaultExternalRole = "User";

        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly UserManager<ApplicationUser> _userManager;

        public RoleManagementService(
            RoleManager<IdentityRole> roleManager,
            UserManager<ApplicationUser> userManager)
        {
            _roleManager = roleManager;
            _userManager = userManager;
        }

        /// <returns>True when a role was created, false when one was updated.</returns>
        public async Task<Result<bool>> SaveAsync(NewRole input)
        {
            var roleName = input?.RoleName?.Trim();
            if (string.IsNullOrWhiteSpace(roleName))
                return Result.Failure<bool>(ErrorCodes.RoleNameRequired, "Role name is required");

            if (string.IsNullOrWhiteSpace(input.RoleId))
            {
                var role = new IdentityRole
                {
                    Id = Guid.NewGuid().ToString(),
                    Name = roleName
                };
                var created = await _roleManager.CreateAsync(role);
                return created.Succeeded
                    ? Result.Success(true)
                    : Result.Failure<bool>(ErrorCodes.RoleSaveFailed, "Failed to create role");
            }

            var existing = await _roleManager.FindByIdAsync(input.RoleId);
            if (existing is null)
                return Result.Failure<bool>(ErrorCodes.RoleNotFound, "Role not found");

            // Admin and User are referenced by authorization attributes and
            // external-login provisioning, so their names are not editable.
            if (IsSystemRole(existing.Name) &&
                !string.Equals(existing.Name, roleName, StringComparison.Ordinal))
            {
                return Result.Failure<bool>(ErrorCodes.CannotRenameSystemRole, "Cannot rename a system role");
            }

            var duplicate = await _roleManager.Roles
                .AnyAsync(x => x.Id != existing.Id && x.Name == roleName);
            if (duplicate)
                return Result.Failure<bool>(ErrorCodes.RoleNameDuplicate, "Role name already exists");

            existing.Name = roleName;
            var updated = await _roleManager.UpdateAsync(existing);
            return updated.Succeeded
                ? Result.Success(false)
                : Result.Failure<bool>(ErrorCodes.RoleUpdateFailed, "Failed to update role");
        }

        public async Task<Result> DeleteAsync(string roleId)
        {
            var role = await _roleManager.Roles.FirstOrDefaultAsync(x => x.Id == roleId);
            if (role is null)
                return Result.Success();

            if (IsSystemRole(role.Name))
                return Result.Failure(ErrorCodes.CannotDeleteSystemRole, "Cannot delete a system role");

            var usersInRole = string.IsNullOrWhiteSpace(role.Name)
                ? new List<ApplicationUser>()
                : await _userManager.GetUsersInRoleAsync(role.Name);
            if (usersInRole.Count > 0)
                return Result.Failure(ErrorCodes.RoleInUse, "Role is assigned to users");

            var deleted = await _roleManager.DeleteAsync(role);
            return deleted.Succeeded
                ? Result.Success()
                : Result.Failure(ErrorCodes.RoleDeleteFailed, "Failed to delete role");
        }

        private static bool IsSystemRole(string? roleName) =>
            string.Equals(roleName, Helper.Admin, StringComparison.Ordinal) ||
            string.Equals(roleName, DefaultExternalRole, StringComparison.Ordinal);
    }
}
