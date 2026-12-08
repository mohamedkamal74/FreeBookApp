using FreeBook.Services.Application;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.Areas.Admin.Controllers
{
    [Area(Domin.Entity.Helper.Admin)]
    [Authorize(Roles = "Admin")]
    public class CategoriesController : Controller
    {
        private readonly CategoryAdminService _categoryAdmin;

        public CategoriesController(CategoryAdminService categoryAdmin)
        {
            _categoryAdmin = categoryAdmin;
        }

        public async Task<IActionResult> Categories(CategoryViewModel model)
        {
            var viewModel = await _categoryAdmin.GetPageAsync();
            return View(viewModel);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(Guid Id)
        {
            var userId = User.FindFirst("sub")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            var result = await _categoryAdmin.DeleteAsync(Id, userId ?? string.Empty);
            return RedirectToAction(nameof(Categories));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteLog(Guid Id)
        {
            await _categoryAdmin.DeleteLogAsync(Id);
            return RedirectToAction(nameof(Categories));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(CategoryViewModel model)
        {
            var userId = User.FindFirst("sub")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (userId is null)
                return RedirectToAction(nameof(Categories));

            await _categoryAdmin.SaveAsync(model, userId);
            return RedirectToAction(nameof(Categories));
        }
    }
}
