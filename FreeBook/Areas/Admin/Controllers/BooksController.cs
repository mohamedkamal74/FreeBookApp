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
    public class BooksController : Controller
    {
        private readonly BookAdminService _books;

        public BooksController(BookAdminService books)
        {
            _books = books;
        }

        public async Task<IActionResult> Books(
            Guid? authorId = null,
            Guid? categoryId = null,
            string? filter = null) =>
            View(await _books.GetPageAsync(authorId, categoryId, filter));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteBook(Guid Id)
        {
            await _books.DeleteAsync(Id);
            return RedirectToAction(nameof(Books));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(BookViewModel model)
        {
            if (!ModelState.IsValid)
            {
                _books.ReportInvalidForm();
                return RedirectToAction(nameof(Books));
            }

            await _books.SaveAsync(model.NewBook);
            return RedirectToAction(nameof(Books));
        }
    }
}
