using FreeBook.Services.Application;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.Areas.Admin.Controllers
{
    [Area(Domin.Entity.Helper.Admin)]
    [Authorize(Roles = "Admin")]
    public class GovernoratesController : Controller
    {
        private readonly GovernorateAdminService _governorateAdmin;

        public GovernoratesController(GovernorateAdminService governorateAdmin)
        {
            _governorateAdmin = governorateAdmin;
        }

        public async Task<IActionResult> Governorates(GovernorateViewModel model)
        {
            var viewModel = await _governorateAdmin.GetPageAsync();
            return View(viewModel);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteGovernorate(Guid Id)
        {
            var result = await _governorateAdmin.DeleteAsync(Id);
            return RedirectToAction(nameof(Governorates));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(GovernorateViewModel model)
        {
            await _governorateAdmin.SaveAsync(model);
            return RedirectToAction(nameof(Governorates));
        }
    }
}
