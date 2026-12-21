using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Domin.Entity;
using FreeBook.Configuration;
using Infrastructure.Common;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FreeBook.Services.Application
{
    /// <summary>Outcome of an external (Google) sign-in attempt.</summary>
    public sealed record ExternalLoginOutcome(
        bool IsSuccess,
        ApplicationUser? User,
        string? ReturnUrl,
        string? ErrorKey);

    /// <summary>
    /// Credential, cookie and password-reset flows for the accounts controller.
    /// HTTP concerns (Challenge, redirects, URL generation) stay in the controller;
    /// Identity and external-provider handling live here.
    /// </summary>
    public sealed class AccountAuthService
    {
        private const string DefaultExternalRole = "User";
        private const string ExternalReturnUrlKey = "externalReturnUrl";

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IEmailSender<ApplicationUser> _emailSender;
        private readonly GoogleAuthSettings _googleAuth;
        private readonly ILogger<AccountAuthService> _logger;

        public AccountAuthService(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            RoleManager<IdentityRole> roleManager,
            IEmailSender<ApplicationUser> emailSender,
            IOptions<GoogleAuthSettings> googleAuth,
            ILogger<AccountAuthService> logger)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _roleManager = roleManager;
            _emailSender = emailSender;
            _googleAuth = googleAuth.Value;
            _logger = logger;
        }

        public bool GoogleEnabled => _googleAuth.Enabled;

        public Task<ApplicationUser?> FindUserByEmailAsync(string email) =>
            _userManager.FindByEmailAsync(email);

        public async Task<bool> PasswordSignInAsync(string email, string password, bool rememberMe)
        {
            var user = await _userManager.FindByEmailAsync(email);
            if (user is null || !user.ActiveUser)
                return false;

            var result = await _signInManager.CheckPasswordSignInAsync(
                user,
                password,
                lockoutOnFailure: false);
            if (!result.Succeeded)
                return false;

            await _signInManager.SignInAsync(user, rememberMe);
            return true;
        }

        /// <summary>
        /// Self-service sign-up always creates an active local account in the fixed
        /// User role. A caller cannot post RoleName or any other privileged field.
        /// The new account is signed in immediately so email/password works at once.
        /// </summary>
        public async Task<Result> RegisterUserAsync(PublicRegisterViewModel input)
        {
            var email = input.Email!.Trim();
            if (await _userManager.FindByEmailAsync(email) is not null)
                return Result.Failure(ErrorCodes.UserAlreadyExists, "Email is already registered");

            if (!await EnsureUserRoleExistsAsync())
                return Result.Failure(ErrorCodes.RoleNotFound, "User role not found");

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                Name = input.Name!.Trim(),
                ActiveUser = true,
                EmailConfirmed = true,
                ImageUser = string.Empty
            };

            var created = await _userManager.CreateAsync(user, input.Password!);
            if (!created.Succeeded)
                return Result.Failure(ErrorCodes.UserCreateFailed, "Failed to create user");

            var roleResult = await _userManager.AddToRoleAsync(user, DefaultExternalRole);
            if (!roleResult.Succeeded)
            {
                // Do not leave an account behind that cannot be used or recovered.
                await _userManager.DeleteAsync(user);
                return Result.Failure(ErrorCodes.UserCreateFailed, "Failed to assign role");
            }

            await _signInManager.SignInAsync(user, isPersistent: false);
            return Result.Success();
        }

        /// <summary>
        /// Adds a first password to a signed-in account created by an external
        /// provider. An existing password is never overwritten without the current
        /// password; those users must use <see cref="ChangePasswordAsync"/>.
        /// </summary>
        public async Task<Result> SetInitialPasswordAsync(string userId, string newPassword)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return Result.Failure(ErrorCodes.UserNotFound, "User not found");

            if (await _userManager.HasPasswordAsync(user))
                return Result.Failure(ErrorCodes.PasswordAlreadySet, "Account already has a password");

            var logins = await _userManager.GetLoginsAsync(user);
            if (logins.Count == 0)
                return Result.Failure(ErrorCodes.ExternalLoginRequired, "No external login is linked");

            var result = await _userManager.AddPasswordAsync(user, newPassword);
            if (!result.Succeeded)
                return Result.Failure(ErrorCodes.UserUpdateFailed, "Password setup failed");

            await _signInManager.RefreshSignInAsync(user);
            return Result.Success();
        }

        public AuthenticationProperties CreateExternalLoginProperties(
            string callbackUrl,
            string? returnUrl)
        {
            var properties = _signInManager.ConfigureExternalAuthenticationProperties(
                GoogleDefaults.AuthenticationScheme,
                callbackUrl);

            if (!string.IsNullOrWhiteSpace(returnUrl))
                properties.Items[ExternalReturnUrlKey] = returnUrl;

            return properties;
        }

        public async Task<ExternalLoginOutcome> CompleteExternalLoginAsync(string? returnUrl)
        {
            var info = await _signInManager.GetExternalLoginInfoAsync();
            if (info is null)
                return Failure("msgExternalLoginFailed");

            var signInResult = await _signInManager.ExternalLoginSignInAsync(
                info.LoginProvider,
                info.ProviderKey,
                isPersistent: false,
                bypassTwoFactor: false);

            if (signInResult.Succeeded)
                return await CompleteKnownLoginAsync(info, returnUrl);

            if (signInResult.IsLockedOut || signInResult.RequiresTwoFactor)
                return Failure("msgExternalLoginFailed");

            return await ProvisionExternalLoginAsync(info, returnUrl);
        }

        public Task SignOutAsync() => _signInManager.SignOutAsync();

        public async Task<bool> IsAdminAsync(ApplicationUser user)
        {
            var roles = await _userManager.GetRolesAsync(user);
            return roles.Contains(Helper.Admin);
        }

        public async Task<Result> ChangePasswordAsync(
            string userId,
            string currentPassword,
            string newPassword)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return Result.Failure(ErrorCodes.UserNotFound, "User not found");

            var result = await _userManager.ChangePasswordAsync(
                user,
                currentPassword,
                newPassword);
            if (!result.Succeeded)
                return Result.Failure(ErrorCodes.UserUpdateFailed, "Password change failed");

            await _signInManager.RefreshSignInAsync(user);
            return Result.Success();
        }

        /// <summary>
        /// Always behaves the same whether or not the address exists so the endpoint
        /// cannot be used to enumerate registered emails.
        /// </summary>
        public async Task RequestPasswordResetAsync(
            string email,
            Func<ApplicationUser, string, string> resetUrlFactory)
        {
            var user = await _userManager.FindByEmailAsync(email);
            if (user is null || string.IsNullOrWhiteSpace(user.Email))
                return;

            var code = await _userManager.GeneratePasswordResetTokenAsync(user);
            var resetUrl = resetUrlFactory(user, code);
            if (string.IsNullOrWhiteSpace(resetUrl))
                return;

            try
            {
                await _emailSender.SendPasswordResetLinkAsync(user, user.Email, resetUrl);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send a password reset link to {Email}", user.Email);
            }
        }

        public async Task<Result> ResetPasswordAsync(
            string userId,
            string code,
            string newPassword)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return Result.Failure(ErrorCodes.UserNotFound, "User not found");

            var result = await _userManager.ResetPasswordAsync(user, code, newPassword);
            return result.Succeeded
                ? Result.Success()
                : Result.Failure(ErrorCodes.UserUpdateFailed, "Password reset failed");
        }

        private async Task<ExternalLoginOutcome> CompleteKnownLoginAsync(
            ExternalLoginInfo info,
            string? returnUrl)
        {
            var signedInEmail = info.Principal.FindFirstValue(ClaimTypes.Email);
            var signedInUser = string.IsNullOrWhiteSpace(signedInEmail)
                ? null
                : await _userManager.FindByEmailAsync(signedInEmail);

            if (signedInUser is null)
                return Failure("msgExternalLoginFailed");

            // A linked Google login must not bypass the account's disabled state.
            if (!signedInUser.ActiveUser)
            {
                await _signInManager.SignOutAsync();
                return Failure("msgExternalLoginFailed");
            }

            return new ExternalLoginOutcome(
                true,
                signedInUser,
                ResolveReturnUrl(returnUrl, info),
                null);
        }

        private async Task<ExternalLoginOutcome> ProvisionExternalLoginAsync(
            ExternalLoginInfo info,
            string? returnUrl)
        {
            var email = info.Principal.FindFirstValue(ClaimTypes.Email);
            if (string.IsNullOrWhiteSpace(email))
                return Failure("msgExternalLoginEmailMissing");

            var displayName = info.Principal.FindFirstValue(ClaimTypes.Name);
            if (string.IsNullOrWhiteSpace(displayName))
                displayName = email.Split('@')[0];

            var user = await _userManager.FindByEmailAsync(email);
            if (user is null)
            {
                user = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    Name = displayName,
                    ActiveUser = true,
                    EmailConfirmed = true,
                    ImageUser = string.Empty
                };

                var created = await _userManager.CreateAsync(user);
                if (!created.Succeeded)
                    return Failure("msgExternalLoginFailed");
            }
            else if (!user.ActiveUser)
            {
                return Failure("msgExternalLoginFailed");
            }

            if (!await EnsureUserRoleExistsAsync())
                return Failure("msgExternalLoginFailed");

            var roles = await _userManager.GetRolesAsync(user);
            if (roles.Count == 0)
            {
                var roleResult = await _userManager.AddToRoleAsync(user, DefaultExternalRole);
                if (!roleResult.Succeeded)
                    return Failure("msgExternalLoginFailed");
            }

            var addLogin = await _userManager.AddLoginAsync(user, info);
            if (!addLogin.Succeeded)
                return Failure("msgExternalLoginFailed");

            await _signInManager.SignInAsync(user, isPersistent: false);
            return new ExternalLoginOutcome(
                true,
                user,
                ResolveReturnUrl(returnUrl, info),
                null);
        }

        private async Task<bool> EnsureUserRoleExistsAsync()
        {
            if (await _roleManager.RoleExistsAsync(DefaultExternalRole))
                return true;

            return (await _roleManager.CreateAsync(new IdentityRole(DefaultExternalRole))).Succeeded;
        }

        private static string? ResolveReturnUrl(string? returnUrl, ExternalLoginInfo info)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl))
                return returnUrl;

            return info.AuthenticationProperties?.Items.TryGetValue(ExternalReturnUrlKey, out var saved) == true
                ? saved
                : null;
        }

        private static ExternalLoginOutcome Failure(string errorKey) =>
            new(false, null, null, errorKey);
    }
}
