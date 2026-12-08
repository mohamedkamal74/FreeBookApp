using System;
using Infrastructure.ViewModel;

namespace FreeBook.Services.Application
{
    /// <summary>Form to command mapping for books, including field trimming.</summary>
    public static class BookMapping
    {
        public static BookCommand ToCommand(NewBook input) => new()
        {
            Name = (input.Name ?? string.Empty).Trim(),
            AuthorId = input.AuthorId!.Value,
            Publisher = Clean(input.Publisher),
            PublishingDate = input.PublishingDate,
            ImageUrl = Clean(input.ImageUrl),
            ImageThumbnailUrl = Clean(input.ImageThumbnailUrl),
            ImagePublicId = Clean(input.ImagePublicId),
            Hall = Clean(input.Hall),
            IsAvailableForRental = input.IsAvailableForRental,
            Description = Clean(input.Description),
            CategoryId = input.CategoryId,
            SubCategoryId = input.SubCategoryId
        };

        public static string? Clean(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
