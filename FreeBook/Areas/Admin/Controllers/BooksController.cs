using System;
using System.Threading.Tasks;
using FreeBook.Services.Application;
using Infrastructure.Common;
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
        private readonly BookErrorMessageLocalizer _messages;
        private readonly FlashPresenter _feedback;

        public BooksController(
            BookAdminService books,
            BookErrorMessageLocalizer messages,
            FlashPresenter feedback)
        {
            _books = books;
            _messages = messages;
            _feedback = feedback;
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
            var input = model.NewBook ?? new NewBook();
            var isEdit = Guid.TryParse(input.BookId, out var bookId) && bookId != Guid.Empty;

            if (!ModelState.IsValid)
            {
                _feedback.Failure(
                    Result.Failure(ErrorCodes.InvalidBook, "Invalid book"),
                    "lbNotSave",
                    "lbMsgNotSavedOk");
                return RedirectToAction(nameof(Books));
            }

            var result = await _books.SaveAsync(input);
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
                    isEdit ? "lbNotUpdate" : "lbNotSave",
                    code => _messages.Save(
                        code,
                        isEdit ? "lbMsgNotUpdatedOk" : "lbMsgNotSavedOk"));
            }

            return RedirectToAction(nameof(Books));
        }
    }
}
