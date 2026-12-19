using System.Net;
using Domin.Entity;
using Infrastructure.Data;
using Infrastructure.IRepository.ServiceRepository;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FreeBook.Tests;

public class PublicHomeCardsTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public PublicHomeCardsTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PublicHome_ShowsAvailableBookCardsForAnonymousVisitors()
    {
        var bookId = await SeedBooksAsync();
        var client = _factory.CreateClient();

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/?culture=en"));

        Assert.Contains("id=\"availableBooks\"", html);
        Assert.Contains("Available books", html);
        Assert.Contains("Public Home Book", html);
        Assert.Contains("Public Home Author", html);
        Assert.Contains("Public Home Category", html);
        Assert.Contains("https://res.cloudinary.com/example/image/upload/public-home-thumb.png", html);
        Assert.Contains("available-book-badge", html);
        Assert.Contains("Available", html);
        Assert.Contains("Request Book", html);
        Assert.Contains($"/Member/Orders?bookId={bookId}", html);
        Assert.Contains("Browse the library", html);
        Assert.Contains("Request a rental", html);
        Assert.Contains("Track your rentals", html);
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(html, "class=\"feature-card").Count);
        Assert.DoesNotContain("/Admin/Categories/Categories", html);
        Assert.DoesNotContain("/Admin/Authors/Authors", html);
        Assert.DoesNotContain("/Admin/BookCopies/BookCopies", html);
        Assert.DoesNotContain("/Admin/Subscribers/Subscribers", html);
        Assert.DoesNotContain("/Admin/Reports", html);
        Assert.DoesNotContain("href=\"/hangfire\"", html);
        Assert.DoesNotContain("href=\"/swagger\"", html);
        Assert.DoesNotContain("Hidden Book", html);
        Assert.DoesNotContain("Deleted Book", html);
    }

    [Fact]
    public async Task AnonymousOrderCta_RedirectsToLoginWithReturnUrl()
    {
        var bookId = await SeedBooksAsync();
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync($"/Member/Orders?bookId={bookId}");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        Assert.Contains("/Admin/Accounts/Login", location);
        Assert.Contains(
            $"ReturnUrl=%2FMember%2FOrders%3FbookId%3D{bookId}",
            location);
    }

    [Fact]
    public void PublicHomeDtos_DoNotExposeEntityTypes()
    {
        var entityTypes = typeof(Book).Assembly
            .GetTypes()
            .Where(type => type.Namespace == "Domin.Entity")
            .ToHashSet();
        var dtoTypes = new[]
        {
            typeof(AvailableBookCardDto),
            typeof(CatalogQuery),
            typeof(CatalogCategoryDto),
            typeof(CatalogPageDto),
            typeof(BookDetailsDto),
            typeof(PublicHomeViewModel)
        };

        foreach (var dtoType in dtoTypes)
        {
            foreach (var property in dtoType.GetProperties())
            {
                var propertyType = property.PropertyType;
                if (propertyType.IsGenericType && propertyType.GetGenericTypeDefinition() == typeof(List<>))
                {
                    propertyType = propertyType.GetGenericArguments()[0];
                }

                Assert.DoesNotContain(propertyType, entityTypes);
            }
        }
    }

    [Fact]
    public void PublicHomeQueries_TranslateToSqlServer()
    {
        using var context = new FreeBookDbContext(new DbContextOptionsBuilder<FreeBookDbContext>()
            .UseSqlServer("Server=localhost;Database=FreeBookPublicHomeQuery;Trusted_Connection=True;TrustServerCertificate=True;")
            .Options);

        var sql = PublicHomeQueries.AvailableBooks(context).Take(12).ToQueryString();
        var catalogSql = PublicHomeQueries.Catalog(context, new CatalogQuery
        {
            Q = "history",
            CategoryId = Guid.NewGuid(),
            Author = "author",
            AvailableOnly = false,
            Sort = CatalogQuery.SortNewest,
            Page = 2,
            PageSize = 6
        }).ToQueryString();
        var detailsSql = PublicHomeQueries.BookDetails(context, Guid.NewGuid()).ToQueryString();

        Assert.False(string.IsNullOrWhiteSpace(sql));
        Assert.Contains("SELECT", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IsAvailableForRental", sql);

        Assert.Contains("SELECT", catalogSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LIKE", catalogSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("PublishingDate", catalogSql);

        Assert.Contains("SELECT", detailsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Description", detailsSql);
    }

    [Fact]
    public async Task PublicHomeQueries_ExcludeBooksWithoutAnAvailableCopy()
    {
        using var context = new FreeBookDbContext(new DbContextOptionsBuilder<FreeBookDbContext>()
            .UseInMemoryDatabase($"PublicHomeAvailability_{Guid.NewGuid():N}")
            .Options);

        var author = new Author { Id = Guid.NewGuid(), Name = "Availability Author" };
        var available = new Book
        {
            Id = Guid.NewGuid(),
            Name = "Available Copy",
            AuthorId = author.Id,
            IsAvailableForRental = true
        };
        var rentedOut = new Book
        {
            Id = Guid.NewGuid(),
            Name = "Rented Out",
            AuthorId = author.Id,
            IsAvailableForRental = true
        };
        var withoutCopies = new Book
        {
            Id = Guid.NewGuid(),
            Name = "No Copies",
            AuthorId = author.Id,
            IsAvailableForRental = true
        };

        context.Authors.Add(author);
        context.books.AddRange(available, rentedOut, withoutCopies);
        context.BookCopies.AddRange(
            new BookCopy
            {
                Id = Guid.NewGuid(),
                BookId = available.Id,
                EditionNumber = 1,
                SerialNumber = 1,
                IsAvailableForRental = true
            },
            new BookCopy
            {
                Id = Guid.NewGuid(),
                BookId = rentedOut.Id,
                EditionNumber = 1,
                SerialNumber = 1,
                IsAvailableForRental = false
            });
        await context.SaveChangesAsync();

        var cards = await PublicHomeQueries.AvailableBooks(context).ToListAsync();

        Assert.Contains(cards, card => card.BookId == available.Id);
        Assert.DoesNotContain(cards, card => card.BookId == rentedOut.Id);
        Assert.DoesNotContain(cards, card => card.BookId == withoutCopies.Id);
    }

    private async Task<Guid> SeedBooksAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();

        var author = new Author { Id = Guid.NewGuid(), Name = "Public Home Author" };
        var category = new Category { Id = Guid.NewGuid(), Name = "Public Home Category" };
        var publicBookId = Guid.NewGuid();
        context.Authors.Add(author);
        context.categories.Add(category);

        context.books.AddRange(
            new Book
            {
                Id = publicBookId,
                Name = "Public Home Book",
                AuthorId = author.Id,
                CategoryId = category.Id,
                ImageThumbnailUrl = "https://res.cloudinary.com/example/image/upload/public-home-thumb.png",
                IsAvailableForRental = true
            },
            new Book
            {
                Id = Guid.NewGuid(),
                Name = "Hidden Book",
                AuthorId = author.Id,
                CategoryId = category.Id,
                IsAvailableForRental = false
            },
            new Book
            {
                Id = Guid.NewGuid(),
                Name = "Deleted Book",
                AuthorId = author.Id,
                CategoryId = category.Id,
                IsAvailableForRental = true,
                CurrentState = 0
            });

        context.BookCopies.Add(new BookCopy
        {
            Id = Guid.NewGuid(),
            BookId = publicBookId,
            EditionNumber = 1,
            SerialNumber = 1,
            IsAvailableForRental = true
        });

        await context.SaveChangesAsync();
        return publicBookId;
    }
}
