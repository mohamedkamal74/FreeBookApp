using System.Threading.Tasks;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FreeBook.Controllers
{
    /// <summary>
    /// Anonymous self-service registration and first-password setup for accounts
    /// created through Google. Admin account management stays in Admin/Accounts.
    /// </summary>
    public sealed class AccountController : Controller
    {
        private readonly AccountAuthService _auth;
        private readonly AccountErrorMessageLocalizer _messages;
        private readonly FlashPresenter _feedback;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly AccountProfileService _profile;

        public AccountController(
            AccountAuthService auth,
            AccountErrorMessageLocalizer messages,
            FlashPresenter feedback,
            UserManager<ApplicationUser> userManager,
            AccountProfileService profile)
        {
            _auth = auth;
            _messages = messages;
            _feedback = feedback;
            _userManager = userManager;
            _profile = profile;
        }

        [AllowAnonymous]
        public IActionResult Register() => View(new PublicRegisterViewModel());

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AllowAnonymous]
        [EnableRateLimiting("register")]
        public async Task<IActionResult> Register(PublicRegisterViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var result = await _auth.RegisterUserAsync(model);
            if (!result.IsSuccess)
            {
                _feedback.Failure(
                    result,
                    "lbNotSave",
                    code => _messages.UserSave(code, "msgRegistrationFailed"));
                return View(model);
            }

            _feedback.Success("lbSave", "msgAccountCreated");
            return RedirectToAction("Index", "Home");
        }

        [Authorize]
        public async Task<IActionResult> SetPassword()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user is null)
                return Challenge();

            if (await _userManager.HasPasswordAsync(user))
            {
                _feedback.Failure(
                    Result.Failure(ErrorCodes.PasswordAlreadySet, "Account already has a password"),
                    "lbNotSave",
                    "msgPasswordAlreadySet");
                return RedirectToAction("ChangePassword", "Accounts", new { area = "Admin" });
            }

            if ((await _userManager.GetLoginsAsync(user)).Count == 0)
            {
                _feedback.Failure(
                    Result.Failure(ErrorCodes.ExternalLoginRequired, "No external login is linked"),
                    "lbNotSave",
                    "msgSetPasswordRequiresGoogle");
                return RedirectToAction("Index", "Home");
            }

            return View(new SetPasswordViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize]
        [EnableRateLimiting("reset-password")]
        public async Task<IActionResult> SetPassword(SetPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var result = await _auth.SetInitialPasswordAsync(userId, model.NewPassword!);
            if (!result.IsSuccess)
            {
                _feedback.Failure(
                    result,
                    "lbNotSave",
                    code => _messages.UserSave(code, "msgPasswordSetFailed"));
                return View(model);
            }

            _feedback.Success("lbSave", "msgPasswordSet");
            return RedirectToAction("Index", "Home");
        }

        [Authorize]
        public async Task<IActionResult> Profile()
        {
            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var model = await _profile.GetAsync(userId);
            if (model is null)
                return NotFound();

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize]
        public async Task<IActionResult> Profile(AccountProfileViewModel model, IFormFile? imageFile)
        {
            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            if (!ModelState.IsValid)
            {
                var invalidModel = await _profile.GetAsync(userId);
                if (invalidModel is not null)
                    invalidModel.Name = model.Name;
                return View(invalidModel ?? model);
            }

            var result = await _profile.UpdateAsync(userId, model.Name, imageFile);
            if (!result.IsSuccess)
            {
                _feedback.Failure(
                    result,
                    "lbNotSave",
                    code => _messages.UserSave(code, "msgProfileUpdateFailed"));
                var fresh = await _profile.GetAsync(userId);
                return View(fresh ?? model);
            }

            _feedback.Success("lbSave", "msgProfileUpdated");
            return RedirectToAction(nameof(Profile));
        }
    }
}
