using System;
using System.Linq;
using Domin.Entity;
using Infrastructure.Data;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.IRepository.ServiceRepository
{
    /// <summary>
    /// Read-only EF projections for the public catalog. They return scalar DTOs,
    /// never tracked Domin entities, and leave the dashboard/report queries untouched.
    /// </summary>
    internal static class PublicHomeQueries
    {
        internal static IQueryable<AvailableBookCardDto> AvailableBooks(FreeBookDbContext context) =>
            Catalog(context, new CatalogQuery { AvailableOnly = true });

        internal static IQueryable<AvailableBookCardDto> Catalog(
            FreeBookDbContext context,
            CatalogQuery query,
            Guid? excludeBookId = null)
        {
            var books = FilteredBooks(context, query);
            if (excludeBookId.HasValue)
                books = books.Where(book => book.Id != excludeBookId.Value);

            var ordered = ApplySort(books, query.Sort);
            return ordered.Select(book => new AvailableBookCardDto
            {
                BookId = book.Id,
                Title = book.Name,
                AuthorName = book.Author != null ? book.Author.Name : null,
                CategoryName = book.Category != null ? book.Category.Name : null,
                ImageThumbnailUrl = book.ImageThumbnailUrl,
                ImageUrl = book.ImageUrl,
                IsAvailableForRental = book.IsAvailableForRental &&
                    book.Copies.Any(copy => copy.IsAvailableForRental)
            });
        }

        internal static IQueryable<CatalogCategoryDto> ActiveCategories(FreeBookDbContext context) =>
            from category in context.categories.AsNoTracking()
            where category.Currentstste > 0
            orderby category.Name
            select new CatalogCategoryDto
            {
                Id = category.Id,
                Name = category.Name
            };

        internal static IQueryable<BookDetailsDto> BookDetails(FreeBookDbContext context, Guid bookId) =>
            from book in context.books.AsNoTracking()
            where book.Id == bookId && book.CurrentState > 0
            select new BookDetailsDto
            {
                BookId = book.Id,
                Title = book.Name,
                Description = book.Description,
                AuthorName = book.Author != null ? book.Author.Name : null,
                CategoryId = book.CategoryId,
                CategoryName = book.Category != null ? book.Category.Name : null,
                Publisher = book.Publisher,
                PublishingDate = book.PublishingDate,
                ImageUrl = book.ImageUrl,
                ImageThumbnailUrl = book.ImageThumbnailUrl,
                IsAvailableForRental = book.IsAvailableForRental,
                TotalCopiesCount = book.Copies.Count(),
                AvailableCopiesCount = book.IsAvailableForRental
                    ? book.Copies.Count(copy => copy.IsAvailableForRental)
                    : 0
            };

        internal static IQueryable<Book> FilteredBooks(FreeBookDbContext context, CatalogQuery query) =>
            Filter(context, query);

        private static IQueryable<Book> Filter(FreeBookDbContext context, CatalogQuery query)
        {
            var books = context.books
                .AsNoTracking()
                .Where(book => book.CurrentState > 0);

            if (query.AvailableOnly)
            {
                // The book flag is a manual switch; the copy rows are the source of
                // truth. Without this the card stays visible when every copy is out.
                books = books.Where(book =>
                    book.IsAvailableForRental &&
                    book.Copies.Any(copy => copy.IsAvailableForRental));
            }

            if (query.CategoryId.HasValue)
            {
                var categoryId = query.CategoryId.Value;
                books = books.Where(book => book.CategoryId == categoryId);
            }

            var search = query.Q?.Trim();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.ToLowerInvariant();
                books = books.Where(book =>
                    book.Name.ToLower().Contains(term) ||
                    (book.Author != null && book.Author.Name.ToLower().Contains(term)) ||
                    (book.Publisher != null && book.Publisher.ToLower().Contains(term)) ||
                    (book.Description != null && book.Description.ToLower().Contains(term)) ||
                    (book.Category != null && book.Category.Name.ToLower().Contains(term)));
            }

            var author = query.Author?.Trim();
            if (!string.IsNullOrWhiteSpace(author))
            {
                var term = author.ToLowerInvariant();
                books = books.Where(book =>
                    book.Author != null && book.Author.Name.ToLower().Contains(term));
            }

            return books;
        }

        private static IQueryable<Book> ApplySort(IQueryable<Book> books, string? sort)
        {
            var normalized = CatalogQuery.NormalizeSort(sort);
            return normalized switch
            {
                CatalogQuery.SortNewest => books
                    .OrderByDescending(book => book.PublishingDate)
                    .ThenBy(book => book.Name)
                    .ThenBy(book => book.Id),
                CatalogQuery.SortAuthor => books
                    .OrderBy(book => book.Author != null ? book.Author.Name : string.Empty)
                    .ThenBy(book => book.Name)
                    .ThenBy(book => book.Id),
                _ => books
                    .OrderBy(book => book.Name)
                    .ThenBy(book => book.Id)
            };
        }
    }
}
