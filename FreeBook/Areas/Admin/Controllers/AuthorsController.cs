using FreeBook.Services.Application;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.Areas.Admin.Controllers
{
    [Area(Domin.Entity.Helper.Admin)]
    [Authorize(Roles = "Admin")]
    public class AuthorsController : Controller
    {
        private readonly AuthorAdminService _authorAdmin;

        public AuthorsController(AuthorAdminService authorAdmin)
        {
            _authorAdmin = authorAdmin;
        }

        public async Task<IActionResult> Authors(AuthorViewModel model)
        {
            var viewModel = await _authorAdmin.GetPageAsync();
            return View(viewModel);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAuthor(Guid Id)
        {
            var result = await _authorAdmin.DeleteAsync(Id);
            return RedirectToAction(nameof(Authors));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(AuthorViewModel model)
        {
            var userId = User.FindFirst("sub")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (userId is null)
                return RedirectToAction(nameof(Authors));

            await _authorAdmin.SaveAsync(model, userId);
            return RedirectToAction(nameof(Authors));
        }
    }
}
