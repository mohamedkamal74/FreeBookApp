using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Infrastructure.Common;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;

namespace FreeBook.Services.Application
{
    /// <summary>Use cases for the admin book-copies screen.</summary>
    public sealed class BookCopyAdminService
    {
        private readonly IBookCopyRepository _bookCopies;
        private readonly IServiceRepository<BookDto, BookCommand> _books;
        private readonly FlashPresenter _feedback;

        public BookCopyAdminService(
            IBookCopyRepository bookCopies,
            IServiceRepository<BookDto, BookCommand> books,
            FlashPresenter feedback)
        {
            _bookCopies = bookCopies;
            _books = books;
            _feedback = feedback;
        }

        public async Task<BookCopyViewModel> GetPageAsync(
            Guid? authorId = null,
            Guid? categoryId = null,
            string? filter = null)
        {
            var copiesResult = await _bookCopies.GetFilteredAsync(authorId, categoryId, filter);
            var booksResult = await _books.GetAllAsync();

            return new BookCopyViewModel
            {
                BookCopies = copiesResult.IsSuccess
                    ? copiesResult.Value ?? new List<BookCopyDto>()
                    : new List<BookCopyDto>(),
                Books = booksResult.IsSuccess
                    ? booksResult.Value ?? new List<BookDto>()
                    : new List<BookDto>(),
                NewBookCopy = new NewBookCopy()
            };
        }

        /// <summary>
        /// Saves and reports the outcome. The create/update split decides the flash
        /// titles and fallback messages, so it is derived here.
        /// </summary>
        public async Task SaveAsync(NewBookCopy? input)
        {
            var isUpdate = IsUpdate(input?.BookCopyId);
            var result = await EvaluateSaveAsync(input);

            if (result.IsSuccess)
            {
                var created = result.Value;
                _feedback.Success(
                    created ? "lbSave" : "lbUpdate",
                    created ? "lbMsgSavedOk" : "lbMsgUpdatedOk");
                return;
            }

            _feedback.Failure(
                result,
                isUpdate ? "lbNotUpdate" : "lbNotSave",
                isUpdate ? "lbMsgNotUpdatedOk" : "lbMsgNotSavedOk");
        }

        public async Task<Result> DeleteAsync(Guid bookCopyId) =>
            await _bookCopies.DeleteAsync(bookCopyId);

        /// <returns>True when a copy was created, false when one was updated.</returns>
        private async Task<Result<bool>> EvaluateSaveAsync(NewBookCopy? input)
        {
            input ??= new NewBookCopy();
            var isUpdate = IsUpdate(input.BookCopyId);

            var command = new BookCopyCommand
            {
                BookId = input.BookId,
                EditionNumber = input.EditionNumber,
                SerialNumber = input.SerialNumber,
                IsAvailableForRental = input.IsAvailableForRental
            };

            if (!isUpdate)
            {
                var created = await _bookCopies.SaveAsync(command);
                return created.IsSuccess
                    ? Result.Success(true)
                    : Result.Failure<bool>(created.Error!);
            }

            if (!Guid.TryParse(input.BookCopyId, out var copyId))
                return Result.Failure<bool>(ErrorCodes.InvalidRequest, "Invalid book copy id");

            var existing = await _bookCopies.FindByIdAsync(copyId);
            if (!existing.IsSuccess || existing.Value is null)
                return Result.Failure<bool>(ErrorCodes.NotFound, "Book copy not found");

            command.Id = existing.Value.Id;
            var updated = await _bookCopies.SaveAsync(command, existing.Value.Id);
            return updated.IsSuccess
                ? Result.Success(false)
                : Result.Failure<bool>(updated.Error!);
        }

        private static bool IsUpdate(string? id) =>
            !string.IsNullOrWhiteSpace(id) && id != Guid.Empty.ToString();
    }
}
