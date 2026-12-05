using System.Globalization;
using System.IO;
using System.Security.Claims;
using Domin.Entity;
using FreeBook.Configuration;
using FreeBook.Resources;
using Infrastructure.Common.Interfaces;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FreeBook.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize]
    public class AccountsController : Controller
    {
        private const string DefaultExternalRole = "User";
        private const string ExternalReturnUrlKey = "externalReturnUrl";

        #region Declration
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly IAccountQueryService _accountQueries;
        private readonly IStringLocalizer<ResourceWeb> _localizer;
        private readonly IOptions<GoogleAuthSettings> _googleAuth;
        private readonly IEmailSender<ApplicationUser> _emailSender;
        private readonly ILogger<AccountsController> _logger;
        private IFlashMessageService Flash { get; }

        #endregion

        #region Constructor
        public AccountsController(RoleManager<IdentityRole> roleManager,
           UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager,
           IAccountQueryService accountQueries, IStringLocalizer<ResourceWeb> localizer,
           IOptions<GoogleAuthSettings> googleAuth, IFlashMessageService flash,
           IEmailSender<ApplicationUser> emailSender, ILogger<AccountsController> logger)
        {
            _roleManager = roleManager;
            _userManager = userManager;
            _signInManager = signInManager;
            _accountQueries = accountQueries;
            _localizer = localizer;
            _googleAuth = googleAuth;
            _emailSender = emailSender;
            _logger = logger;
            Flash = flash;
        }
        #endregion

        #region Methods
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Roles()
        {
            var model = new RolesViewModel()
            {
                NewRole = new NewRole(),
                Roles = await _accountQueries.GetRolesAsync()
            };
            return View(model);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]

        public async Task<IActionResult> Roles(RolesViewModel model)
        {
            if (ModelState.IsValid)
            {
                var roleName = model.NewRole.RoleName?.Trim();
                if (string.IsNullOrWhiteSpace(roleName))
                {
                    Flash.Error(_localizer["lbNotSave"], _localizer["msgRoleNameRequired"]);
                    return RedirectToAction(nameof(Roles));
                }

                var role = new IdentityRole
                {
                    Id = model.NewRole.RoleId,
                    Name = roleName
                };

                if (string.IsNullOrWhiteSpace(role.Id))
                {  //create
                    role.Id = Guid.NewGuid().ToString();
                    var Result = await _roleManager.CreateAsync(role);
                    if (Result.Succeeded)
                        // succeeded
                        Flash.Success(Resources.ResourceWeb.lbSave, Resources.ResourceWeb.lbSaveMsgRole);
                    else
                        //not succeeded
                        Flash.Error(Resources.ResourceWeb.lbNotSave, Resources.ResourceWeb.lbNotSaveMsgRole);
                }
                else
                {   //update
                    var RoleUpdate = await _roleManager.FindByIdAsync(role.Id);
                    if (RoleUpdate is null)
                    {
                        Flash.Error(Resources.ResourceWeb.lbNotUpdate, Resources.ResourceWeb.lbNotUpdateMsgRole);
                        return RedirectToAction(nameof(Roles));
                    }

                    // Admin and User are referenced by authorization attributes and
                    // external-login provisioning, so their names are not editable.
                    if (IsSystemRole(RoleUpdate.Name) &&
                        !string.Equals(RoleUpdate.Name, roleName, StringComparison.Ordinal))
                    {
                        Flash.Error(_localizer["lbNotUpdate"], _localizer["msgCannotRenameSystemRole"]);
                        return RedirectToAction(nameof(Roles));
                    }

                    var duplicate = await _roleManager.Roles
                        .AnyAsync(x => x.Id != RoleUpdate.Id && x.Name == roleName);
                    if (duplicate)
                    {
                        Flash.Error(_localizer["lbNotUpdate"], _localizer["msgRoleNameDuplicate"]);
                        return RedirectToAction(nameof(Roles));
                    }

                    RoleUpdate.Id = role.Id;
                    RoleUpdate.Name = roleName;
                    var result = await _roleManager.UpdateAsync(RoleUpdate);
                    if (result.Succeeded)
                        Flash.Success(Resources.ResourceWeb.lbUpdate, Resources.ResourceWeb.lbUpdateMsgRole);

                    else
                        Flash.Error(Resources.ResourceWeb.lbNotUpdate, Resources.ResourceWeb.lbNotUpdateMsgRole);
                }
            }
            return RedirectToAction(nameof(Roles));
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ValidateAntiForgeryToken]

        public async Task<IActionResult> DeleteRole(string Id)
        {
            var role = await _roleManager.Roles.FirstOrDefaultAsync(x => x.Id == Id);
            if (role is null)
                return RedirectToAction(nameof(Roles));

            if (IsSystemRole(role.Name))
            {
                Flash.Error(_localizer["lbNotUpdate"], _localizer["msgCannotDeleteSystemRole"]);
                return RedirectToAction(nameof(Roles));
            }

            var usersInRole = string.IsNullOrWhiteSpace(role.Name)
                ? new List<ApplicationUser>()
                : await _userManager.GetUsersInRoleAsync(role.Name);
            if (usersInRole.Count > 0)
            {
                Flash.Error(_localizer["lbNotUpdate"], _localizer["msgRoleInUse"]);
                return RedirectToAction(nameof(Roles));
            }

            if ((await _roleManager.DeleteAsync(role)).Succeeded)
            {
                return RedirectToAction(nameof(Roles));
            }

            Flash.Error(_localizer["lbNotUpdate"], Resources.ResourceWeb.lbNotUpdateMsgRole);
            return RedirectToAction(nameof(Roles));
        }
        [Authorize(Roles = "Admin")]

        public async Task<IActionResult> Register()
        {
            var model = new RegisterViewModel
            {
                NewRegister = new NewRegister(),
                Roles = await _accountQueries.GetRolesAsync(),
                Users = await _accountQueries.GetUsersAsync()
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]

        public async Task<IActionResult> Register(RegisterViewModel model, IFormFile? imageFile)
        {
            if (model.NewRegister is null)
                return RedirectToAction("Register", "Accounts");

            // The user form only posts NewRegister. The ChangePassword fields live in a
            // different modal/form, but they are part of RegisterViewModel and their
            // [Required] attributes would otherwise make every Register POST invalid.
            ModelState.Remove("changePassword.CurrentPassword");
            ModelState.Remove("changePassword.NewPassword");
            ModelState.Remove("changePassword.ConfirmPassword");

            if (!ModelState.IsValid)
                return RedirectToAction("Register", "Accounts");

            var userId = model.NewRegister.Id?.Trim();
            var isCreate = string.IsNullOrWhiteSpace(userId);

            ApplicationUser? userUpdate = null;
            IList<string> oldRoles = Array.Empty<string>();
            string? newRoleName = null;
            string? oldImageName = null;
            var wasActive = false;

            if (!isCreate)
            {
                //Update
                userUpdate = await _userManager.FindByIdAsync(userId!);
                if (userUpdate is null)
                {
                    Flash.Error(Resources.ResourceWeb.lbNotUpdate, Resources.ResourceWeb.lbMsgNotUpdatedOk);
                    return RedirectToAction("Register", "Accounts");
                }

                newRoleName = model.NewRegister.RoleName?.Trim();
                if (string.IsNullOrWhiteSpace(newRoleName) ||
                    !await _roleManager.RoleExistsAsync(newRoleName))
                {
                    Flash.Error(_localizer["lbNotUpdate"], _localizer["msgRoleNotFound"]);
                    return RedirectToAction("Register", "Accounts");
                }

                var currentUserId = _userManager.GetUserId(User);
                oldRoles = await _userManager.GetRolesAsync(userUpdate);
                var wasAdmin = oldRoles.Contains(Helper.Admin, StringComparer.Ordinal);
                var willBeAdmin = string.Equals(newRoleName, Helper.Admin, StringComparison.Ordinal);
                var isSelf = string.Equals(userUpdate.Id, currentUserId, StringComparison.Ordinal);
                wasActive = userUpdate.ActiveUser;

                if (wasAdmin && !willBeAdmin)
                {
                    if (isSelf)
                    {
                        Flash.Error(_localizer["lbNotUpdate"], _localizer["msgCannotChangeOwnAdminRole"]);
                        return RedirectToAction("Register", "Accounts");
                    }

                    if (await IsLastAdminAsync(userUpdate))
                    {
                        Flash.Error(_localizer["lbNotUpdate"], _localizer["msgCannotRemoveLastAdminRole"]);
                        return RedirectToAction("Register", "Accounts");
                    }
                }

                if (wasActive && !model.NewRegister.ActiveUser && await IsLastActiveAdminAsync(userUpdate))
                {
                    Flash.Error(_localizer["lbNotUpdate"], _localizer["msgCannotDeactivateLastAdmin"]);
                    return RedirectToAction("Register", "Accounts");
                }

                // The database is the source of truth for the current image; a posted
                // image name is never trusted.
                oldImageName = userUpdate.ImageUser;
            }

            string? newImageName = null;
            if (imageFile is { Length: > 0 })
            {
                var extension = Path.GetExtension(imageFile.FileName);
                if (!Helper.AllowedImageExtensions.Contains(extension) || imageFile.Length > Helper.MaxImageSizeBytes)
                {
                    Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgCoverImageInvalid"]);
                    return RedirectToAction("Register", "Accounts");
                }

                newImageName = Guid.NewGuid().ToString("N") + extension.ToLowerInvariant();
                var uploadDirectory = Path.Combine("wwwroot", Helper.PathSaveImageUser);
                Directory.CreateDirectory(uploadDirectory);

                try
                {
                    await using var fileStream = new FileStream(Path.Combine(uploadDirectory, newImageName), FileMode.Create);
                    await imageFile.CopyToAsync(fileStream);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to save image for user {UserId}", userId);
                    DeleteUserImageFile(newImageName);
                    Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgCoverImageInvalid"]);
                    return RedirectToAction("Register", "Accounts");
                }
            }

            if (isCreate)
            {
                //Create
                var user = new ApplicationUser
                {
                    Id = Guid.NewGuid().ToString(),
                    Name = model.NewRegister.Name,
                    UserName = model.NewRegister.Email,
                    Email = model.NewRegister.Email,
                    ActiveUser = model.NewRegister.ActiveUser,
                    ImageUser = newImageName ?? string.Empty
                };

                var result = await _userManager.CreateAsync(user, model.NewRegister.Password);
                if (!result.Succeeded)
                {
                    //Not Succeded
                    DeleteUserImageFile(newImageName);
                    Flash.Error(Resources.ResourceWeb.lbNotSave, Resources.ResourceWeb.lbMsgNotSavedOk);
                    return RedirectToAction("Register", "Accounts");
                }

                //Succeded
                var role = await _userManager.AddToRoleAsync(user, model.NewRegister.RoleName);
                if (role.Succeeded)
                    Flash.Success(Resources.ResourceWeb.lbSave, Resources.ResourceWeb.lbMsgSavedOk);
                else
                    Flash.Error(Resources.ResourceWeb.lbNotSave, Resources.ResourceWeb.lbMsgNotSavedOk);

                return RedirectToAction("Register", "Accounts");
            }

            userUpdate!.Name = model.NewRegister.Name;
            userUpdate.UserName = model.NewRegister.Email;
            userUpdate.Email = model.NewRegister.Email;
            userUpdate.ActiveUser = model.NewRegister.ActiveUser;
            if (newImageName is not null)
                userUpdate.ImageUser = newImageName;

            var updateResult = await _userManager.UpdateAsync(userUpdate);
            if (!updateResult.Succeeded)
            {
                //Not Succeded
                DeleteUserImageFile(newImageName);
                Flash.Error(Resources.ResourceWeb.lbNotUpdate, Resources.ResourceWeb.lbMsgNotUpdatedOk);
                return RedirectToAction("Register", "Accounts");
            }

            // The new image is now referenced by the account; the old file can go.
            if (newImageName is not null)
                DeleteUserImageFile(oldImageName);

            // Add the new role first so a failed assignment cannot leave the
            // account with no roles at all.
            if (!oldRoles.Contains(newRoleName!, StringComparer.Ordinal))
            {
                var addRole = await _userManager.AddToRoleAsync(userUpdate, newRoleName!);
                if (!addRole.Succeeded)
                {
                    Flash.Error(Resources.ResourceWeb.lbNotUpdate, Resources.ResourceWeb.lbMsgNotUpdatedOk);
                    return RedirectToAction("Register", "Accounts");
                }
            }

            var rolesToRemove = oldRoles
                .Where(roleName => !string.Equals(roleName, newRoleName, StringComparison.Ordinal))
                .ToList();
            if (rolesToRemove.Count > 0)
            {
                await _userManager.RemoveFromRolesAsync(userUpdate, rolesToRemove);
            }

            if (wasActive && !userUpdate.ActiveUser)
            {
                // Invalidate existing cookies for the deactivated account.
                await _userManager.UpdateSecurityStampAsync(userUpdate);
            }

            Flash.Success(Resources.ResourceWeb.lbUpdate, Resources.ResourceWeb.lbMsgUpdatedOk);
            return RedirectToAction("Register", "Accounts");
        }
        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ValidateAntiForgeryToken]

        public async Task<IActionResult> DeleteUser(string userId)
        {
            var user = await _userManager.Users.FirstOrDefaultAsync(x => x.Id == userId);
            if (user is null)
                return RedirectToAction("Register", "Accounts");

            var currentUserId = _userManager.GetUserId(User);
            if (string.Equals(user.Id, currentUserId, StringComparison.Ordinal))
            {
                Flash.Error(_localizer["lbNotUpdate"], _localizer["msgCannotDeleteSelf"]);
                return RedirectToAction("Register", "Accounts");
            }

            if (await IsLastAdminAsync(user))
            {
                Flash.Error(_localizer["lbNotUpdate"], _localizer["msgCannotDeleteLastAdmin"]);
                return RedirectToAction("Register", "Accounts");
            }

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
                    Flash.Error(_localizer["lbNotUpdate"], _localizer["msgUserDeleteFailed"]);
                    return RedirectToAction("Register", "Accounts");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting user {UserId}", user.Id);
                Flash.Error(_localizer["lbNotUpdate"], _localizer["msgUserDeleteFailed"]);
                return RedirectToAction("Register", "Accounts");
            }

            if (!string.IsNullOrWhiteSpace(imageUser) && imageUser != Guid.Empty.ToString())
            {
                DeleteUserImageFile(imageUser);
            }

            return RedirectToAction("Register", "Accounts");
        }

        [Authorize]
        [HttpGet]
        public IActionResult ChangePassword()
        {
            return View(new ChangePasswordViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize]
        public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            // Self-service only: the signed-in user is the target and any posted id
            // is deliberately ignored.
            var userId = _userManager.GetUserId(User);
            var user = string.IsNullOrWhiteSpace(userId)
                ? null
                : await _userManager.FindByIdAsync(userId);

            if (user is null)
                return Challenge();

            var result = await _userManager.ChangePasswordAsync(
                user,
                model.CurrentPassword!,
                model.NewPassword!);

            if (result.Succeeded)
            {
                await _signInManager.RefreshSignInAsync(user);
                Flash.Success(_localizer["lbSave"].Value, _localizer["lbMsgSaveChangePassword"].Value);
            }
            else
            {
                Flash.Error(_localizer["lbNotSave"].Value, _localizer["lbMsgNotSaveChangePassword"].Value);
            }

            return RedirectToAction(nameof(ChangePassword));
        }


        [AllowAnonymous]
        public IActionResult Login(string? returnUrl = null)
        {
            return View(new LoginViewModel
            {
                ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null
            });
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        [AllowAnonymous]
        [EnableRateLimiting("login")]

        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (ModelState.IsValid)
            {
                var user = await _userManager.FindByEmailAsync(model.Email!);
                if (user is null || !user.ActiveUser)
                {
                    // Generic message: do not reveal whether the account exists or is disabled.
                    ViewBag.ErrorLogin = false;
                }
                else
                {
                    var result = await _signInManager.CheckPasswordSignInAsync(
                        user,
                        model.Password!,
                        lockoutOnFailure: false);

                    if (result.Succeeded)
                    {
                        await _signInManager.SignInAsync(user, model.RememberMe);
                        return await RedirectAfterLoginAsync(user, model.ReturnUrl);
                    }

                    ViewBag.ErrorLogin = false;
                }
            }

            // Never echo an unsafe return URL back into the form.
            model.ReturnUrl = Url.IsLocalUrl(model.ReturnUrl) ? model.ReturnUrl : null;
            return View(model);
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("forgot-password")]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            // Always show the same message so the endpoint cannot be used to
            // enumerate registered email addresses.
            var user = await _userManager.FindByEmailAsync(model.Email!);
            if (user is not null && !string.IsNullOrWhiteSpace(user.Email))
            {
                var code = await _userManager.GeneratePasswordResetTokenAsync(user);
                var resetUrl = Url.Action(
                    nameof(ResetPassword),
                    "Accounts",
                    new { area = "Admin", userId = user.Id, code, culture = CultureInfo.CurrentUICulture.Name },
                    Request.Scheme);

                if (!string.IsNullOrWhiteSpace(resetUrl))
                {
                    try
                    {
                        await _emailSender.SendPasswordResetLinkAsync(user, user.Email, resetUrl);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to send a password reset link to {Email}", user.Email);
                    }
                }
            }

            Flash.Success(_localizer["lbSendResetLink"].Value, _localizer["msgResetLinkSent"].Value);
            return RedirectToAction(nameof(ForgotPassword));
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult ResetPassword(string? userId, string? code)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(code))
            {
                Flash.Error(_localizer["lbNotSave"].Value, _localizer["msgPasswordResetError"].Value);
                return RedirectToAction(nameof(ForgotPassword));
            }

            return View(new ResetPasswordViewModel { UserId = userId, Code = code });
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("reset-password")]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var user = await _userManager.FindByIdAsync(model.UserId);
            if (user is null)
            {
                Flash.Error(_localizer["lbNotSave"].Value, _localizer["msgPasswordResetError"].Value);
                return RedirectToAction(nameof(ForgotPassword));
            }

            var result = await _userManager.ResetPasswordAsync(user, model.Code, model.NewPassword);
            if (result.Succeeded)
            {
                Flash.Success(_localizer["lbSave"].Value, _localizer["msgPasswordResetSuccess"].Value);
                return RedirectToAction(nameof(Login), "Accounts", new { area = "Admin" });
            }

            _logger.LogWarning(
                "Password reset failed for user {UserId}: {Errors}",
                user.Id,
                string.Join("; ", result.Errors.Select(error => error.Code)));
            ModelState.AddModelError(string.Empty, _localizer["msgPasswordResetError"].Value);
            return View(model);
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult ExternalLogin(string? returnUrl = null)
        {
            if (!_googleAuth.Value.Enabled)
                return RedirectToAction(nameof(Login));

            var callbackUrl = Url.Action(nameof(ExternalLoginCallback), "Accounts", new { area = "Admin" })!;
            var properties = _signInManager.ConfigureExternalAuthenticationProperties(
                GoogleDefaults.AuthenticationScheme, callbackUrl);

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                properties.Items[ExternalReturnUrlKey] = returnUrl;

            return Challenge(properties, GoogleDefaults.AuthenticationScheme);
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> ExternalLoginCallback(string? returnUrl = null)
        {
            var info = await _signInManager.GetExternalLoginInfoAsync();
            if (info is null)
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgExternalLoginFailed"]);
                return RedirectToAction(nameof(Login));
            }

            var signInResult = await _signInManager.ExternalLoginSignInAsync(
                info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: false);

            if (signInResult.Succeeded)
            {
                var signedInEmail = info.Principal.FindFirstValue(ClaimTypes.Email);
                var signedInUser = string.IsNullOrWhiteSpace(signedInEmail)
                    ? null
                    : await _userManager.FindByEmailAsync(signedInEmail);

                if (signedInUser is null)
                {
                    Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgExternalLoginFailed"]);
                    return RedirectToAction(nameof(Login));
                }

                // A linked Google login must not bypass the account's disabled state.
                if (!signedInUser.ActiveUser)
                {
                    await _signInManager.SignOutAsync();
                    Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgExternalLoginFailed"]);
                    return RedirectToAction(nameof(Login));
                }

                return await RedirectAfterLoginAsync(
                    signedInUser,
                    ResolveExternalReturnUrl(returnUrl, info));
            }

            if (signInResult.IsLockedOut || signInResult.RequiresTwoFactor)
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgExternalLoginFailed"]);
                return RedirectToAction(nameof(Login));
            }

            var email = info.Principal.FindFirstValue(ClaimTypes.Email);
            if (string.IsNullOrWhiteSpace(email))
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgExternalLoginEmailMissing"]);
                return RedirectToAction(nameof(Login));
            }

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
                {
                    Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgExternalLoginFailed"]);
                    return RedirectToAction(nameof(Login));
                }
            }
            else if (!user.ActiveUser)
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgExternalLoginFailed"]);
                return RedirectToAction(nameof(Login));
            }

            if (!await EnsureExternalRoleExistsAsync())
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgExternalLoginFailed"]);
                return RedirectToAction(nameof(Login));
            }

            var roles = await _userManager.GetRolesAsync(user);
            if (roles.Count == 0)
            {
                var roleResult = await _userManager.AddToRoleAsync(user, DefaultExternalRole);
                if (!roleResult.Succeeded)
                {
                    Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgExternalLoginFailed"]);
                    return RedirectToAction(nameof(Login));
                }
            }

            var addLogin = await _userManager.AddLoginAsync(user, info);
            if (!addLogin.Succeeded)
            {
                Flash.Error(Resources.ResourceWeb.lbNotSave, _localizer["msgExternalLoginFailed"]);
                return RedirectToAction(nameof(Login));
            }

            await _signInManager.SignInAsync(user, isPersistent: false);
            return await RedirectAfterLoginAsync(user, ResolveExternalReturnUrl(returnUrl, info));
        }

        private async Task<IActionResult> RedirectAfterLoginAsync(ApplicationUser user, string? returnUrl = null)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            var roles = await _userManager.GetRolesAsync(user);
            return roles.Contains(Helper.Admin)
                ? RedirectToAction("Index", "Dashboard", new { area = Helper.Admin })
                : RedirectToAction("Index", "Home", new { area = string.Empty });
        }

        private static string? ResolveExternalReturnUrl(string? returnUrl, ExternalLoginInfo info)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl))
                return returnUrl;

            return info.AuthenticationProperties?.Items.TryGetValue(ExternalReturnUrlKey, out var saved) == true
                ? saved
                : null;
        }

        private static bool IsSystemRole(string? roleName) =>
            string.Equals(roleName, Helper.Admin, StringComparison.Ordinal) ||
            string.Equals(roleName, DefaultExternalRole, StringComparison.Ordinal);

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

        /// <summary>Deletes a stored avatar file, ignoring empty or legacy ids.</summary>
        private static void DeleteUserImageFile(string? imageName)
        {
            if (string.IsNullOrWhiteSpace(imageName) || imageName == Guid.Empty.ToString())
                return;

            // Stored names are generated GUIDs, but only ever touch a file name inside
            // the avatar directory.
            var fileName = Path.GetFileName(imageName);
            if (string.IsNullOrWhiteSpace(fileName))
                return;

            var imagePath = Path.Combine("wwwroot", Helper.PathSaveImageUser, fileName);
            if (System.IO.File.Exists(imagePath))
                System.IO.File.Delete(imagePath);
        }

        private async Task<bool> EnsureExternalRoleExistsAsync()
        {
            if (await _roleManager.RoleExistsAsync(DefaultExternalRole))
                return true;

            return (await _roleManager.CreateAsync(new IdentityRole(DefaultExternalRole))).Succeeded;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LogOut(LoginViewModel model)
        {
            await _signInManager.SignOutAsync();
            return RedirectToAction(nameof(Login));
        }

        #endregion
    }
}

