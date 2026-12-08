using System.Globalization;
using System.Threading.Tasks;
using Domin.Entity;
using FreeBook.Resources;
using FreeBook.Services.Application;
using Infrastructure.Common.Interfaces;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace FreeBook.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize]
    public class AccountsController : Controller
    {
        private readonly UserManagementService _users;
        private readonly RoleManagementService _roles;
        private readonly AccountAuthService _auth;
        private readonly AccountErrorMessageLocalizer _messages;
        private readonly FlashPresenter _feedback;
        private readonly IAccountQueryService _accountQueries;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IStringLocalizer<ResourceWeb> _localizer;
        private IFlashMessageService Flash { get; }

        public AccountsController(
            UserManagementService users,
            RoleManagementService roles,
            AccountAuthService auth,
            AccountErrorMessageLocalizer messages,
            FlashPresenter feedback,
            IAccountQueryService accountQueries,
            UserManager<ApplicationUser> userManager,
            IStringLocalizer<ResourceWeb> localizer,
            IFlashMessageService flash)
        {
            _users = users;
            _roles = roles;
            _auth = auth;
            _messages = messages;
            _feedback = feedback;
            _accountQueries = accountQueries;
            _userManager = userManager;
            _localizer = localizer;
            Flash = flash;
        }

        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Roles()
        {
            var model = new RolesViewModel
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
                var input = model.NewRole ?? new NewRole();
                var isCreate = string.IsNullOrWhiteSpace(input.RoleId);
                var result = await _roles.SaveAsync(input);

                if (result.IsSuccess)
                {
                    var created = result.Value;
                    _feedback.Success(
                        created ? "lbSave" : "lbUpdate",
                        created ? "lbSaveMsgRole" : "lbUpdateMsgRole");
                }
                else
                {
                    _feedback.Failure(
                        result,
                        isCreate ? "lbNotSave" : "lbNotUpdate",
                        code => _messages.Role(
                            code,
                            isCreate ? "lbNotSaveMsgRole" : "lbNotUpdateMsgRole"));
                }
            }

            return RedirectToAction(nameof(Roles));
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteRole(string Id)
        {
            var result = await _roles.DeleteAsync(Id);
            if (!result.IsSuccess)
            {
                _feedback.Failure(
                    result,
                    "lbNotUpdate",
                    code => _messages.Role(code, "lbNotUpdateMsgRole"));
            }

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

            var isCreate = string.IsNullOrWhiteSpace(model.NewRegister.Id);
            var result = await _users.SaveAsync(
                model.NewRegister,
                imageFile,
                _userManager.GetUserId(User));

            if (result.IsSuccess)
            {
                var created = result.Value;
                _feedback.Success(
                    created ? "lbSave" : "lbUpdate",
                    created ? "lbMsgSavedOk" : "lbMsgUpdatedOk");
            }
            else
            {
                _feedback.Failure(
                    result,
                    isCreate ? "lbNotSave" : "lbNotUpdate",
                    code => _messages.UserSave(
                        code,
                        isCreate ? "lbMsgNotSavedOk" : "lbMsgNotUpdatedOk"));
            }

            return RedirectToAction("Register", "Accounts");
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteUser(string userId)
        {
            var result = await _users.DeleteAsync(userId, _userManager.GetUserId(User));
            if (!result.IsSuccess)
            {
                _feedback.Failure(
                    result,
                    "lbNotUpdate",
                    code => _messages.UserDelete(code, "lbMsgNotUpdatedOk"));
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
            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var result = await _auth.ChangePasswordAsync(
                userId,
                model.CurrentPassword!,
                model.NewPassword!);

            if (result.IsSuccess)
            {
                Flash.Success(
                    _localizer["lbSave"].Value,
                    _localizer["lbMsgSaveChangePassword"].Value);
            }
            else
            {
                Flash.Error(
                    _localizer["lbNotSave"].Value,
                    _localizer["lbMsgNotSaveChangePassword"].Value);
            }

            return RedirectToAction(nameof(ChangePassword));
        }

        [AllowAnonymous]
        public IActionResult Login(string? returnUrl = null)
        {
            return View(new LoginViewModel
            {
                ReturnUrl = SafeReturnUrl(returnUrl)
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
                var signedIn = await _auth.PasswordSignInAsync(
                    model.Email!,
                    model.Password!,
                    model.RememberMe);

                if (signedIn)
                {
                    var user = await _auth.FindUserByEmailAsync(model.Email!);
                    return await RedirectAfterLoginAsync(user!, model.ReturnUrl);
                }

                // Generic message: do not reveal whether the account exists or is disabled.
                ViewBag.ErrorLogin = false;
            }

            // Never echo an unsafe return URL back into the form.
            model.ReturnUrl = SafeReturnUrl(model.ReturnUrl);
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

            await _auth.RequestPasswordResetAsync(
                model.Email!,
                (user, code) => Url.Action(
                    nameof(ResetPassword),
                    "Accounts",
                    new
                    {
                        area = "Admin",
                        userId = user.Id,
                        code,
                        culture = CultureInfo.CurrentUICulture.Name
                    },
                    Request.Scheme) ?? string.Empty);

            Flash.Success(
                _localizer["lbSendResetLink"].Value,
                _localizer["msgResetLinkSent"].Value);
            return RedirectToAction(nameof(ForgotPassword));
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult ResetPassword(string? userId, string? code)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(code))
            {
                Flash.Error(
                    _localizer["lbNotSave"].Value,
                    _localizer["msgPasswordResetError"].Value);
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

            var result = await _auth.ResetPasswordAsync(
                model.UserId,
                model.Code,
                model.NewPassword);

            if (result.IsSuccess)
            {
                Flash.Success(
                    _localizer["lbSave"].Value,
                    _localizer["msgPasswordResetSuccess"].Value);
                return RedirectToAction(nameof(Login), "Accounts", new { area = "Admin" });
            }

            ModelState.AddModelError(string.Empty, _localizer["msgPasswordResetError"].Value);
            return View(model);
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult ExternalLogin(string? returnUrl = null)
        {
            if (!_auth.GoogleEnabled)
                return RedirectToAction(nameof(Login));

            var callbackUrl = Url.Action(
                nameof(ExternalLoginCallback),
                "Accounts",
                new { area = "Admin" })!;
            var properties = _auth.CreateExternalLoginProperties(
                callbackUrl,
                SafeReturnUrl(returnUrl));

            return Challenge(properties, GoogleDefaults.AuthenticationScheme);
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> ExternalLoginCallback(string? returnUrl = null)
        {
            var outcome = await _auth.CompleteExternalLoginAsync(returnUrl);
            if (!outcome.IsSuccess || outcome.User is null)
            {
                Flash.Error(
                    _localizer["lbNotSave"].Value,
                    _localizer[outcome.ErrorKey ?? "msgExternalLoginFailed"].Value);
                return RedirectToAction(nameof(Login));
            }

            return await RedirectAfterLoginAsync(outcome.User, outcome.ReturnUrl);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LogOut(LoginViewModel model)
        {
            await _auth.SignOutAsync();
            return RedirectToAction(nameof(Login));
        }

        private async Task<IActionResult> RedirectAfterLoginAsync(
            ApplicationUser user,
            string? returnUrl = null)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            return await _auth.IsAdminAsync(user)
                ? RedirectToAction("Index", "Dashboard", new { area = Helper.Admin })
                : RedirectToAction("Index", "Home", new { area = string.Empty });
        }

        private string? SafeReturnUrl(string? returnUrl) =>
            Url.IsLocalUrl(returnUrl) ? returnUrl : null;
    }
}
