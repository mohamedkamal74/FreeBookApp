using FreeBook.Services.Application;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.Areas.Admin.Controllers
{
    [Area(Domin.Entity.Helper.Admin)]
    [Authorize(Roles = "Admin")]
    public class AreasController : Controller
    {
        private readonly AreaAdminService _areaAdmin;

        public AreasController(AreaAdminService areaAdmin)
        {
            _areaAdmin = areaAdmin;
        }

        public async Task<IActionResult> Areas(AreaViewModel model)
        {
            var viewModel = await _areaAdmin.GetPageAsync();
            return View(viewModel);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteArea(Guid Id)
        {
            var result = await _areaAdmin.DeleteAsync(Id);
            return RedirectToAction(nameof(Areas));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(AreaViewModel model)
        {
            await _areaAdmin.SaveAsync(model);
            return RedirectToAction(nameof(Areas));
        }
    }
}
