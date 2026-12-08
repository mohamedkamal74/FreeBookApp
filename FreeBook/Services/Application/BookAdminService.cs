using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Common;
using Infrastructure.Common.Interfaces;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Use cases for the admin books screen. Owns the duplicate-name guard, cover
    /// validation/upload and the best-effort cleanup of replaced Cloudinary images
    /// so the controller only binds the form and reports the result.
    /// </summary>
    public sealed class BookAdminService
    {
        private const string CoverFolder = "books";

        private readonly IBookRepository _books;
        private readonly IServiceRepository<AuthorDto, AuthorCommand> _authors;
        private readonly IServiceRepository<CategoryDto, CategoryCommand> _categories;
        private readonly IServiceRepository<SubCategoryDto, SubCategoryCommand> _subCategories;
        private readonly IImageService _imageService;

        public BookAdminService(
            IBookRepository books,
            IServiceRepository<AuthorDto, AuthorCommand> authors,
            IServiceRepository<CategoryDto, CategoryCommand> categories,
            IServiceRepository<SubCategoryDto, SubCategoryCommand> subCategories,
            IImageService imageService)
        {
            _books = books;
            _authors = authors;
            _categories = categories;
            _subCategories = subCategories;
            _imageService = imageService;
        }

        public async Task<BookViewModel> GetPageAsync(
            Guid? authorId = null,
            Guid? categoryId = null,
            string? filter = null)
        {
            var booksResult = await _books.GetFilteredAsync(authorId, categoryId, filter);
            var authorsResult = await _authors.GetAllAsync();
            var categoriesResult = await _categories.GetAllAsync();
            var subCategoriesResult = await _subCategories.GetAllAsync();

            return new BookViewModel
            {
                Books = booksResult.IsSuccess
                    ? booksResult.Value ?? new List<BookDto>()
                    : new List<BookDto>(),
                Authors = authorsResult.IsSuccess
                    ? authorsResult.Value ?? new List<AuthorDto>()
                    : new List<AuthorDto>(),
                Categories = categoriesResult.IsSuccess
                    ? categoriesResult.Value ?? new List<CategoryDto>()
                    : new List<CategoryDto>(),
                SubCategories = subCategoriesResult.IsSuccess
                    ? subCategoriesResult.Value ?? new List<SubCategoryDto>()
                    : new List<SubCategoryDto>(),
                NewBook = new NewBook()
            };
        }

        public async Task<Result> DeleteAsync(Guid bookId) => await _books.DeleteAsync(bookId);

        /// <returns>True when a book was created, false when one was updated.</returns>
        public async Task<Result<bool>> SaveAsync(NewBook? input)
        {
            input ??= new NewBook();
            var isEdit = Guid.TryParse(input.BookId, out var bookId) && bookId != Guid.Empty;

            if ((!string.IsNullOrWhiteSpace(input.BookId) && !isEdit) ||
                string.IsNullOrWhiteSpace(input.Name) ||
                input.AuthorId is null ||
                input.AuthorId == Guid.Empty)
            {
                return Result.Failure<bool>(ErrorCodes.InvalidBook, "Invalid book");
            }

            var cover = input.CoverImage;
            var hasCover = cover is not null && cover.Length > 0;
            if (hasCover && !IsValidCover(cover!))
                return Result.Failure<bool>(ErrorCodes.CoverImageInvalid, "Invalid cover image");

            var duplicateResult = await _books.FindByAsync(input.Name);
            var duplicate = duplicateResult.IsSuccess ? duplicateResult.Value : null;
            if (duplicate is not null && (!isEdit || duplicate.Id != bookId))
                return Result.Failure<bool>(ErrorCodes.DuplicateName, "Duplicate book name");

            var command = BookMapping.ToCommand(input);
            string? oldPublicId = null;
            if (isEdit)
            {
                var existingResult = await _books.FindByIdAsync(bookId);
                if (!existingResult.IsSuccess || existingResult.Value is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, "Book not found");

                command.Id = existingResult.Value.Id;
                oldPublicId = BookMapping.Clean(existingResult.Value.ImagePublicId);
            }

            ImageUploadResult? uploadResult = null;
            if (hasCover)
            {
                uploadResult = await _imageService.UploadAsync(cover!, CoverFolder);
                if (!uploadResult.Success ||
                    string.IsNullOrWhiteSpace(uploadResult.Url) ||
                    string.IsNullOrWhiteSpace(uploadResult.PublicId))
                {
                    return Result.Failure<bool>(ErrorCodes.CoverUploadFailed, "Cover upload failed");
                }
            }

            if (uploadResult is not null)
            {
                command.ImageUrl = uploadResult.Url;
                command.ImageThumbnailUrl = BookMapping.Clean(uploadResult.ThumbnailUrl);
                command.ImagePublicId = uploadResult.PublicId;
            }

            var saveResult = await _books.SaveAsync(command, isEdit ? bookId : null);
            if (!saveResult.IsSuccess)
            {
                if (uploadResult is not null)
                    await TryDeleteImageAsync(uploadResult.PublicId);

                return Result.Failure<bool>(saveResult.Error!);
            }

            if (uploadResult is not null &&
                oldPublicId is not null &&
                !string.Equals(oldPublicId, uploadResult.PublicId, StringComparison.OrdinalIgnoreCase))
            {
                await DeleteOldCoverIfUnusedAsync(oldPublicId, command.Id);
            }

            return Result.Success(!isEdit);
        }

        private static bool IsValidCover(IFormFile cover) =>
            cover.Length > 0 &&
            cover.Length <= Helper.MaxImageSizeBytes &&
            Helper.AllowedImageExtensions.Contains(Path.GetExtension(cover.FileName));

        private async Task DeleteOldCoverIfUnusedAsync(string oldPublicId, Guid currentBookId)
        {
            var allResult = await _books.GetAllAsync();
            if (!allResult.IsSuccess || allResult.Value is null)
                return;

            var stillUsed = allResult.Value.Any(x =>
                x.Id != currentBookId &&
                string.Equals(x.ImagePublicId, oldPublicId, StringComparison.OrdinalIgnoreCase));

            if (!stillUsed)
                await TryDeleteImageAsync(oldPublicId);
        }

        private async Task TryDeleteImageAsync(string publicId)
        {
            try
            {
                await _imageService.DeleteAsync(publicId);
            }
            catch
            {
                // Image cleanup must not turn a successful book save into a failure.
            }
        }
    }
}
