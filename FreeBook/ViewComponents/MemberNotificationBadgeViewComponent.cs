using System.Threading.Tasks;
using FreeBook.Services.Application;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.ViewComponents
{
    /// <summary>
    /// Member navbar bell with the unread count. Badge refreshes on every page render so
    /// the member sees new inbox rows without opening the notification center.
    /// </summary>
    public class MemberNotificationBadgeViewComponent : ViewComponent
    {
        private readonly MemberNotificationInboxService _inbox;
        private readonly UserManager<ApplicationUser> _userManager;

        public MemberNotificationBadgeViewComponent(
            MemberNotificationInboxService inbox,
            UserManager<ApplicationUser> userManager)
        {
            _inbox = inbox;
            _userManager = userManager;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var count = await _inbox.GetUnreadCountAsync(_userManager.GetUserId(UserClaimsPrincipal));
            return View(count);
        }
    }
}
