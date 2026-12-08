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
        private readonly FlashPresenter _feedback;

        public BookCopiesController(
            BookCopyAdminService bookCopies,
            FlashPresenter feedback)
        {
            _bookCopies = bookCopies;
            _feedback = feedback;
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
            var isUpdate = IsUpdate(model.NewBookCopy.BookCopyId);
            var result = await _bookCopies.SaveAsync(model.NewBookCopy);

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
                    isUpdate ? "lbNotUpdate" : "lbNotSave",
                    isUpdate ? "lbMsgNotUpdatedOk" : "lbMsgNotSavedOk");
            }

            return RedirectToAction(nameof(BookCopies));
        }

        private static bool IsUpdate(string? id) =>
            !string.IsNullOrWhiteSpace(id) && id != Guid.Empty.ToString();
    }
}
