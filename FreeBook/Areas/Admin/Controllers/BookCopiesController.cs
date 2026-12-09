using System;
using System.Threading.Tasks;
using FreeBook.Services.Application;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreeBook.Areas.Admin.Controllers
{
    [Area(Domin.Entity.Helper.Admin)]
    [Authorize(Roles = "Admin")]
    public class BookCopiesController : Controller
    {
        private readonly BookCopyAdminService _bookCopies;

        public BookCopiesController(BookCopyAdminService bookCopies)
        {
            _bookCopies = bookCopies;
        }

        public async Task<IActionResult> BookCopies(
            Guid? authorId = null,
            Guid? categoryId = null,
            string? filter = null) =>
            View(await _bookCopies.GetPageAsync(authorId, categoryId, filter));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteBookCopy(Guid Id)
        {
            await _bookCopies.DeleteAsync(Id);
            return RedirectToAction(nameof(BookCopies));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(BookCopyViewModel model)
        {
            await _bookCopies.SaveAsync(model.NewBookCopy);
            return RedirectToAction(nameof(BookCopies));
        }
    }
}
