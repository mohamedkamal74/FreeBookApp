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

        public AccountController(
            AccountAuthService auth,
            AccountErrorMessageLocalizer messages,
            FlashPresenter feedback,
            UserManager<ApplicationUser> userManager)
        {
            _auth = auth;
            _messages = messages;
            _feedback = feedback;
            _userManager = userManager;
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
    }
}
