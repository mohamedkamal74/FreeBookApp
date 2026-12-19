using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Data;
using Infrastructure.IRepository.ServiceRepository;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FreeBook.Tests;

public sealed class CatalogQueryTests
{
    [Fact]
    public void Normalize_TrimsFiltersAndClampsPagingAndSort()
    {
        var normalized = new CatalogQuery
        {
            Q = "  dune  ",
            Author = "  frank  ",
            Sort = "UNKNOWN",
            Page = 0,
            PageSize = 999
        }.Normalize();

        Assert.Equal("dune", normalized.Q);
        Assert.Equal("frank", normalized.Author);
        Assert.Equal(CatalogQuery.SortTitle, normalized.Sort);
        Assert.Equal(1, normalized.Page);
        Assert.Equal(CatalogQuery.MaxPageSize, normalized.PageSize);
        Assert.Equal(CatalogQuery.SortNewest, CatalogQuery.NormalizeSort(" NEWEST "));
        Assert.Equal(CatalogQuery.SortAuthor, CatalogQuery.NormalizeSort("author"));
        Assert.Equal(CatalogQuery.DefaultPageSize, new CatalogQuery { PageSize = 0 }.Normalize().PageSize);
    }

    [Fact]
    public async Task Catalog_FiltersBySearchCategoryAuthorAndAvailability()
    {
        await using var context = CreateContext();
        var seed = await SeedFilterBooksAsync(context);

        async Task<List<Guid>> IdsAsync(CatalogQuery query) =>
            await PublicHomeQueries.Catalog(context, query.Normalize())
                .Select(card => card.BookId)
                .ToListAsync();

        var searchAvailable = await IdsAsync(new CatalogQuery { Q = "dune" });
        Assert.Equal(new[] { seed.DuneId }, searchAvailable);

        var searchAll = await IdsAsync(new CatalogQuery { Q = "dune", AvailableOnly = false });
        Assert.Equal(new[] { seed.DuneId, seed.HiddenDuneId }, searchAll);

        var authorAll = await IdsAsync(new CatalogQuery { Author = "bob", AvailableOnly = false });
        Assert.Equal(new[] { seed.FoundationId }, authorAll);

        var categoryAll = await IdsAsync(new CatalogQuery
        {
            CategoryId = seed.CategoryAId,
            AvailableOnly = false
        });
        Assert.Equal(new[] { seed.DuneId, seed.FoundationId }, categoryAll);

        var publisherSearch = await IdsAsync(new CatalogQuery { Q = "orbit" });
        Assert.Equal(new[] { seed.DuneId }, publisherSearch);

        var descriptionSearch = await IdsAsync(new CatalogQuery { Q = "desert" });
        Assert.Equal(new[] { seed.DuneId }, descriptionSearch);

        var categoryNameSearch = await IdsAsync(new CatalogQuery
        {
            Q = "category b",
            AvailableOnly = false
        });
        Assert.Equal(new[] { seed.HiddenDuneId }, categoryNameSearch);

        var deletedSearch = await IdsAsync(new CatalogQuery
        {
            Q = "deleted",
            AvailableOnly = false
        });
        Assert.Empty(deletedSearch);
    }

    [Fact]
    public async Task Catalog_SortsByTitleNewestAndAuthor()
    {
        await using var context = CreateContext();
        var category = new Category { Id = Guid.NewGuid(), Name = "Sort Category" };
        var zed = new Author { Id = Guid.NewGuid(), Name = "Zed Author" };
        var mike = new Author { Id = Guid.NewGuid(), Name = "Mike Author" };
        var amy = new Author { Id = Guid.NewGuid(), Name = "Amy Author" };
        var charlie = AvailableBook("Charlie Book", zed.Id, category.Id, new DateTime(2020, 1, 1));
        var alpha = AvailableBook("Alpha Book", mike.Id, category.Id, new DateTime(2024, 1, 1));
        var bravo = AvailableBook("Bravo Book", amy.Id, category.Id, new DateTime(2022, 1, 1));

        context.AddRange(category, zed, mike, amy, charlie, alpha, bravo);
        context.BookCopies.AddRange(
            AvailableCopy(charlie.Id),
            AvailableCopy(alpha.Id),
            AvailableCopy(bravo.Id));
        await context.SaveChangesAsync();

        async Task<List<Guid>> SortedIdsAsync(string sort) =>
            await PublicHomeQueries.Catalog(context, new CatalogQuery
            {
                CategoryId = category.Id,
                Sort = sort
            })
                .Select(card => card.BookId)
                .ToListAsync();

        Assert.Equal(
            new[] { alpha.Id, bravo.Id, charlie.Id },
            await SortedIdsAsync(CatalogQuery.SortTitle));
        Assert.Equal(
            new[] { alpha.Id, bravo.Id, charlie.Id },
            await SortedIdsAsync(CatalogQuery.SortNewest));
        Assert.Equal(
            new[] { bravo.Id, alpha.Id, charlie.Id },
            await SortedIdsAsync(CatalogQuery.SortAuthor));
    }

    [Fact]
    public async Task GetCatalogAsync_PagesClampsAndLoadsActiveCategories()
    {
        await using var context = CreateContext();
        var category = new Category { Id = Guid.NewGuid(), Name = "Paged Category" };
        var inactiveCategory = new Category
        {
            Id = Guid.NewGuid(),
            Name = "Inactive Category",
            Currentstste = 0
        };
        var author = new Author { Id = Guid.NewGuid(), Name = "Paged Author" };
        var books = Enumerable.Range(1, 5)
            .Select(index => AvailableBook($"Paged Book {index}", author.Id, category.Id, null))
            .ToList();

        context.AddRange(category, inactiveCategory, author);
        context.books.AddRange(books);
        context.BookCopies.AddRange(books.Select(book => AvailableCopy(book.Id)));
        await context.SaveChangesAsync();

        var service = new ServicesPublicHome(context, NullLogger<ServicesPublicHome>.Instance);
        var result = await service.GetCatalogAsync(new CatalogQuery
        {
            CategoryId = category.Id,
            Page = 2,
            PageSize = 2
        });

        Assert.True(result.IsSuccess);
        var catalog = result.Value!;
        Assert.Equal(5, catalog.TotalCount);
        Assert.Equal(2, catalog.Page);
        Assert.Equal(2, catalog.PageSize);
        Assert.Equal(3, catalog.TotalPages);
        Assert.True(catalog.HasPreviousPage);
        Assert.True(catalog.HasNextPage);
        Assert.Equal(2, catalog.Items.Count);
        Assert.Contains(catalog.Categories, item => item.Id == category.Id);
        Assert.DoesNotContain(catalog.Categories, item => item.Id == inactiveCategory.Id);

        var beyondLast = await service.GetCatalogAsync(new CatalogQuery
        {
            CategoryId = category.Id,
            Page = 99,
            PageSize = 2
        });
        Assert.True(beyondLast.IsSuccess);
        Assert.Equal(3, beyondLast.Value!.Page);
        Assert.Single(beyondLast.Value.Items);
        Assert.False(beyondLast.Value.HasNextPage);
    }

    [Fact]
    public async Task GetBookDetailsAsync_ReturnsMetadataAvailabilityAndRelatedBooks()
    {
        await using var context = CreateContext();
        var category = new Category { Id = Guid.NewGuid(), Name = "Details Category" };
        var otherCategory = new Category { Id = Guid.NewGuid(), Name = "Other Category" };
        var author = new Author { Id = Guid.NewGuid(), Name = "Details Author" };
        var main = AvailableBook("Details Main", author.Id, category.Id, new DateTime(2024, 5, 6));
        main.Description = "Details Description";
        main.Publisher = "Details Publisher";
        main.ImageUrl = "https://example.test/details-main.png";
        var related = AvailableBook("Related Book", author.Id, category.Id, new DateTime(2023, 1, 1));
        var unavailable = AvailableBook("Unavailable Related", author.Id, category.Id, new DateTime(2022, 1, 1));
        var unrelated = AvailableBook("Unrelated Book", author.Id, otherCategory.Id, new DateTime(2021, 1, 1));
        var deleted = AvailableBook("Deleted Related", author.Id, category.Id, new DateTime(2020, 1, 1));
        deleted.CurrentState = 0;

        context.AddRange(category, otherCategory, author, main, related, unavailable, unrelated, deleted);
        context.BookCopies.AddRange(
            AvailableCopy(main.Id),
            new BookCopy
            {
                Id = Guid.NewGuid(),
                BookId = main.Id,
                EditionNumber = 2,
                SerialNumber = 2,
                IsAvailableForRental = false
            },
            AvailableCopy(related.Id),
            new BookCopy
            {
                Id = Guid.NewGuid(),
                BookId = unavailable.Id,
                EditionNumber = 1,
                SerialNumber = 1,
                IsAvailableForRental = false
            },
            AvailableCopy(unrelated.Id),
            AvailableCopy(deleted.Id));
        await context.SaveChangesAsync();

        var service = new ServicesPublicHome(context, NullLogger<ServicesPublicHome>.Instance);
        var result = await service.GetBookDetailsAsync(main.Id);

        Assert.True(result.IsSuccess);
        var details = result.Value!;
        Assert.Equal(main.Id, details.BookId);
        Assert.Equal("Details Main", details.Title);
        Assert.Equal("Details Description", details.Description);
        Assert.Equal("Details Author", details.AuthorName);
        Assert.Equal("Details Category", details.CategoryName);
        Assert.Equal("Details Publisher", details.Publisher);
        Assert.Equal(new DateTime(2024, 5, 6), details.PublishingDate);
        Assert.Equal(1, details.AvailableCopiesCount);
        Assert.Equal(2, details.TotalCopiesCount);
        Assert.Equal(new[] { related.Id }, details.RelatedBooks.Select(book => book.BookId).ToArray());
    }

    [Fact]
    public async Task GetBookDetailsAsync_HiddenBookReportsZeroAvailableCopiesAndMissingReturnsNull()
    {
        await using var context = CreateContext();
        var author = new Author { Id = Guid.NewGuid(), Name = "Hidden Author" };
        var hidden = AvailableBook("Hidden Copy Book", author.Id, null, null);
        hidden.IsAvailableForRental = false;
        var deleted = AvailableBook("Deleted Detail Book", author.Id, null, null);
        deleted.CurrentState = 0;

        context.AddRange(author, hidden, deleted);
        context.BookCopies.AddRange(AvailableCopy(hidden.Id), AvailableCopy(deleted.Id));
        await context.SaveChangesAsync();

        var service = new ServicesPublicHome(context, NullLogger<ServicesPublicHome>.Instance);

        var hiddenResult = await service.GetBookDetailsAsync(hidden.Id);
        Assert.True(hiddenResult.IsSuccess);
        Assert.Equal(0, hiddenResult.Value!.AvailableCopiesCount);
        Assert.Equal(1, hiddenResult.Value.TotalCopiesCount);

        var deletedResult = await service.GetBookDetailsAsync(deleted.Id);
        Assert.True(deletedResult.IsSuccess);
        Assert.Null(deletedResult.Value);

        var missingResult = await service.GetBookDetailsAsync(Guid.NewGuid());
        Assert.True(missingResult.IsSuccess);
        Assert.Null(missingResult.Value);
    }

    private static FreeBookDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<FreeBookDbContext>()
            .UseInMemoryDatabase($"CatalogQueryTests_{Guid.NewGuid():N}")
            .Options);

    private static Book AvailableBook(string name, Guid authorId, Guid? categoryId, DateTime? publishingDate) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        AuthorId = authorId,
        CategoryId = categoryId,
        PublishingDate = publishingDate,
        IsAvailableForRental = true
    };

    private static BookCopy AvailableCopy(Guid bookId) => new()
    {
        Id = Guid.NewGuid(),
        BookId = bookId,
        EditionNumber = 1,
        SerialNumber = 1,
        IsAvailableForRental = true
    };

    private static async Task<FilterSeed> SeedFilterBooksAsync(FreeBookDbContext context)
    {
        var categoryA = new Category { Id = Guid.NewGuid(), Name = "Category A" };
        var categoryB = new Category { Id = Guid.NewGuid(), Name = "Category B" };
        var alice = new Author { Id = Guid.NewGuid(), Name = "Alice Author" };
        var bob = new Author { Id = Guid.NewGuid(), Name = "Bob Author" };
        var dune = AvailableBook("Dune Messiah", alice.Id, categoryA.Id, null);
        dune.Publisher = "Orbit";
        dune.Description = "Desert saga";
        var foundation = AvailableBook("Foundation", bob.Id, categoryA.Id, null);
        foundation.Publisher = "Spectra";
        var hiddenDune = AvailableBook("Hidden Dune", alice.Id, categoryB.Id, null);
        hiddenDune.Publisher = "Orbit";
        var deletedDune = AvailableBook("Deleted Dune", alice.Id, categoryA.Id, null);
        deletedDune.CurrentState = 0;

        context.AddRange(categoryA, categoryB, alice, bob, dune, foundation, hiddenDune, deletedDune);
        context.BookCopies.AddRange(
            AvailableCopy(dune.Id),
            new BookCopy
            {
                Id = Guid.NewGuid(),
                BookId = foundation.Id,
                EditionNumber = 1,
                SerialNumber = 1,
                IsAvailableForRental = false
            },
            new BookCopy
            {
                Id = Guid.NewGuid(),
                BookId = hiddenDune.Id,
                EditionNumber = 1,
                SerialNumber = 1,
                IsAvailableForRental = false
            },
            AvailableCopy(deletedDune.Id));
        await context.SaveChangesAsync();

        return new FilterSeed(
            categoryA.Id,
            dune.Id,
            foundation.Id,
            hiddenDune.Id);
    }

    private sealed record FilterSeed(
        Guid CategoryAId,
        Guid DuneId,
        Guid FoundationId,
        Guid HiddenDuneId);
}
