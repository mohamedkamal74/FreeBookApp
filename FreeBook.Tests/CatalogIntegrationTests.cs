using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FreeBook.Tests;

public class CatalogIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string Password = "Admin@12345";

    private readonly CustomWebApplicationFactory _factory;

    public CatalogIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task HomeCatalog_FiltersSortsPagesAndLinksToDetails()
    {
        var seed = await SeedCatalogAsync();
        var client = CreateClient();

        var filteredHtml = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/?culture=en&q={seed.Token}&categoryId={seed.CategoryAId}"));
        Assert.Contains("name=\"q\"", filteredHtml);
        Assert.Contains($"value=\"{seed.Token}\"", filteredHtml);
        Assert.Contains("name=\"categoryId\"", filteredHtml);
        Assert.Contains("name=\"author\"", filteredHtml);
        Assert.Contains("name=\"availableOnly\"", filteredHtml);
        Assert.Contains("name=\"sort\"", filteredHtml);
        Assert.Contains("name=\"pageSize\"", filteredHtml);
        Assert.Contains(seed.AlphaTitle, filteredHtml);
        Assert.Contains(seed.BetaTitle, filteredHtml);
        Assert.Contains($"/Books/Details/{seed.AlphaId}", filteredHtml);
        Assert.Contains($"/Member/Orders?bookId={seed.AlphaId}", filteredHtml);
        Assert.Contains("src=\"/Images/Books/dummy-cover-", filteredHtml);
        Assert.Contains("sweetalert2.all.min.js", filteredHtml);
        Assert.Contains("data-confirm-default-title=\"Confirm action\"", filteredHtml);
        Assert.Contains("data-confirm-accept=\"Confirm\"", filteredHtml);
        Assert.DoesNotContain("id=\"confirmActionModal\"", filteredHtml);
        Assert.DoesNotContain(seed.GammaTitle, filteredHtml);
        Assert.DoesNotContain(seed.HiddenTitle, filteredHtml);
        Assert.DoesNotContain(seed.DeletedTitle, filteredHtml);

        var sortedHtml = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/?culture=en&q={seed.Token}&sort={CatalogQuery.SortNewest}"));
        Assert.True(
            sortedHtml.IndexOf(seed.BetaTitle, StringComparison.Ordinal) <
            sortedHtml.IndexOf(seed.AlphaTitle, StringComparison.Ordinal),
            "Newest sort should place the book with the later publishing date first.");

        var authorFiltered = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/?culture=en&q={seed.Token}&author={Uri.EscapeDataString(seed.AlphaAuthorName)}"));
        Assert.Contains(seed.BetaTitle, authorFiltered);
        Assert.DoesNotContain(seed.AlphaTitle, authorFiltered);
        Assert.DoesNotContain(seed.GammaTitle, authorFiltered);

        var includeUnavailable = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/?culture=en&q={seed.Token}&availableOnly=false"));
        Assert.Contains(seed.HiddenTitle, includeUnavailable);
        Assert.Contains(seed.GammaTitle, includeUnavailable);
        Assert.DoesNotContain(seed.DeletedTitle, includeUnavailable);
        Assert.Contains("is-unavailable", includeUnavailable);

        var pagedHtml = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/?culture=en&q={seed.Token}&categoryId={seed.CategoryAId}&sort=title&page=2&pageSize=1"));
        Assert.Contains(seed.BetaTitle, pagedHtml);
        Assert.DoesNotContain(seed.AlphaTitle, pagedHtml);
        Assert.Contains("catalog-pager", pagedHtml);
        Assert.Contains("Page 2 of 2", pagedHtml);
        Assert.Contains($"q={seed.Token}", pagedHtml);
        Assert.Contains("page=1", pagedHtml);

        var emptyHtml = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/?culture=en&q=missing-{seed.Token}"));
        Assert.Contains("No books match your search or filters.", emptyHtml);
        Assert.DoesNotContain("No books are available right now.", emptyHtml);
    }

    [Fact]
    public async Task PublicBookDetails_ShowsMetadataRelatedTitlesAndSignInCta()
    {
        var seed = await SeedCatalogAsync();
        var client = CreateClient();

        var response = await client.GetAsync($"/Books/Details/{seed.AlphaId}?culture=en");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("id=\"book-details-title\"", html);
        Assert.Contains(seed.AlphaTitle, html);
        Assert.Contains(seed.AlphaDescription, html);
        Assert.Contains(seed.ZetaAuthorName, html);
        Assert.Contains(seed.CategoryAName, html);
        Assert.Contains(seed.AlphaPublisher, html);
        Assert.Contains("2020-01-01", html);
        Assert.Contains("1 of 2 copies available", html);
        Assert.Contains("Sign in to request", html);
        Assert.DoesNotContain("Request rental", html);
        Assert.Contains("src=\"/Images/Books/dummy-cover-", html);
        Assert.Contains("Submitting sends a rental request for library review.", html);
        Assert.Contains("sweetalert2.all.min.js", html);
        Assert.Contains("id=\"signInToRequest\"", html);
        var signInTag = Regex.Match(html, "<a[^>]*id=\"signInToRequest\"[^>]*>");
        Assert.True(signInTag.Success, "The sign-in CTA should be an anchor with id signInToRequest.");
        var hrefMatch = Regex.Match(signInTag.Value, "href=\"([^\"]+)\"");
        Assert.True(hrefMatch.Success, "The sign-in CTA should link to the login page.");
        var signInUri = new Uri("http://localhost" + WebUtility.HtmlDecode(hrefMatch.Groups[1].Value));
        Assert.True(
            signInUri.AbsolutePath is "/Admin" or "/Admin/Accounts/Login",
            $"Unexpected sign-in path: {signInUri.AbsolutePath}");
        var returnUrlValues = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(signInUri.Query);
        var returnUrl = returnUrlValues.TryGetValue("returnUrl", out var lower)
            ? lower.ToString()
            : returnUrlValues.TryGetValue("ReturnUrl", out var upper) ? upper.ToString() : string.Empty;
        Assert.Equal($"/Books/Details/{seed.AlphaId}?culture=en", returnUrl);

        Assert.Contains("Related books", html);
        Assert.Contains(seed.BetaTitle, html);
        Assert.Contains($"/Books/Details/{seed.BetaId}", html);
        Assert.DoesNotContain(seed.GammaTitle, html);
        Assert.DoesNotContain(seed.HiddenTitle, html);
        Assert.DoesNotContain(seed.DeletedTitle, html);
    }

    [Fact]
    public async Task PublicBookDetails_ReturnsNotFoundForMissingOrDeletedBooks()
    {
        var seed = await SeedCatalogAsync();
        var client = CreateClient();
        using var noRedirectClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var missing = await noRedirectClient.GetAsync($"/Books/Details/{Guid.NewGuid()}?culture=en");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        var deleted = await noRedirectClient.GetAsync($"/Books/Details/{seed.DeletedId}?culture=en");
        Assert.Equal(HttpStatusCode.NotFound, deleted.StatusCode);

        var hidden = await client.GetAsync($"/Books/Details/{seed.HiddenId}?culture=en");
        Assert.Equal(HttpStatusCode.OK, hidden.StatusCode);
        var hiddenHtml = WebUtility.HtmlDecode(await hidden.Content.ReadAsStringAsync());
        Assert.Contains(seed.HiddenTitle, hiddenHtml);
        Assert.Contains("0 of 1 copies available", hiddenHtml);
        Assert.Contains("This book has no available copies right now.", hiddenHtml);
        Assert.DoesNotContain("id=\"signInToRequest\"", hiddenHtml);
    }

    [Fact]
    public async Task MemberOrders_UsesCatalogFiltersAndShowsDetailsLinks()
    {
        var seed = await SeedCatalogAsync();
        var member = await SeedMemberAsync();
        var client = await LoginAsync(member.Email);

        var html = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/Member/Orders?culture=en&q={seed.Token}&categoryId={seed.CategoryAId}"));

        Assert.Contains("action=\"/Member/Orders\"", html);
        Assert.Contains("name=\"q\"", html);
        Assert.Contains($"value=\"{seed.Token}\"", html);
        Assert.Contains(seed.AlphaTitle, html);
        Assert.Contains(seed.BetaTitle, html);
        Assert.Contains($"/Books/Details/{seed.AlphaId}", html);
        Assert.Contains($"id=\"orderBook_{seed.AlphaId}\"", html);
        Assert.Contains("data-confirm=\"Submit a rental request for this book?", html);
        Assert.Contains("data-confirm-title=\"Request Book\"", html);
        Assert.Contains("sweetalert2.all.min.js", html);
        Assert.Contains("data-confirm-accept=\"Confirm\"", html);
        Assert.Contains("Submitting sends a rental request for library review.", html);
        Assert.DoesNotContain(seed.GammaTitle, html);
        Assert.DoesNotContain(seed.HiddenTitle, html);

        var emptyHtml = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/Member/Orders?culture=en&q=missing-{seed.Token}"));
        Assert.Contains("No books match your search or filters.", emptyHtml);
        Assert.DoesNotContain("No books are available right now.", emptyHtml);
    }

    [Fact]
    public async Task MemberBookDetails_AllowsRequestingRental()
    {
        var seed = await SeedCatalogAsync();
        var member = await SeedMemberAsync();
        var client = await LoginAsync(member.Email);

        var detailsHtml = WebUtility.HtmlDecode(
            await client.GetStringAsync($"/Books/Details/{seed.AlphaId}?culture=en"));
        Assert.Contains("Request rental", detailsHtml);
        Assert.Contains("id=\"requestBookDetails\"", detailsHtml);
        Assert.Contains("data-confirm=\"Submit a rental request for this book?", detailsHtml);
        Assert.Contains("data-confirm-title=\"Request rental\"", detailsHtml);
        Assert.Contains("sweetalert2.all.min.js", detailsHtml);
        Assert.DoesNotContain("Sign in to request", detailsHtml);

        var response = await client.PostAsync("/Member/RequestBook?culture=en", BuildForm(new[]
        {
            ("BookId", seed.AlphaId.ToString())
        }, ExtractToken(detailsHtml)));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var requests = scope.ServiceProvider.GetRequiredService<IRentalRequestRepository>();
            var result = await requests.GetByApplicationUserIdAsync(member.UserId);
            Assert.True(result.IsSuccess, result.Error?.Message);
            Assert.Contains(result.Value!, request => request.BookId == seed.AlphaId);
        }

        var afterRequest = WebUtility.HtmlDecode(
            await client.GetStringAsync("/Member/Orders?culture=en"));
        Assert.Contains("Rental request sent for admin approval", afterRequest);
    }

    private HttpClient CreateClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false
    });

    private async Task<HttpClient> LoginAsync(string email)
    {
        var client = CreateClient();
        var token = ExtractToken(await client.GetStringAsync("/Admin?culture=en"));
        var response = await client.PostAsync("/Admin/Accounts/Login?culture=en", BuildForm(new[]
        {
            ("Email", email),
            ("Password", Password),
            ("RememberMe", "false")
        }, token));
        Assert.True(
            response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.OK,
            $"Unexpected login status: {response.StatusCode}");
        return client;
    }

    private async Task<CatalogSeed> SeedCatalogAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var token = $"cat{suffix}";
        var categoryAId = Guid.NewGuid();
        var categoryBId = Guid.NewGuid();
        var categoryAName = $"Catalog Category A {suffix}";
        var zetaAuthorName = $"Zeta Author {token}";
        var alphaAuthorName = $"Alpha Author {token}";
        var zetaAuthorId = Guid.NewGuid();
        var alphaAuthorId = Guid.NewGuid();

        var alpha = new Book
        {
            Id = Guid.NewGuid(),
            Name = $"{token} Alpha",
            AuthorId = zetaAuthorId,
            CategoryId = categoryAId,
            Publisher = $"Publisher {token}",
            Description = $"Description {token}",
            PublishingDate = new DateTime(2020, 1, 1),
            CurrentState = (int)Helper.ECurrentState.Active,
            IsAvailableForRental = true
        };
        var beta = new Book
        {
            Id = Guid.NewGuid(),
            Name = $"{token} Beta",
            AuthorId = alphaAuthorId,
            CategoryId = categoryAId,
            PublishingDate = new DateTime(2024, 1, 1),
            CurrentState = (int)Helper.ECurrentState.Active,
            IsAvailableForRental = true
        };
        var gamma = new Book
        {
            Id = Guid.NewGuid(),
            Name = $"{token} Gamma",
            AuthorId = alphaAuthorId,
            CategoryId = categoryBId,
            PublishingDate = new DateTime(2022, 1, 1),
            CurrentState = (int)Helper.ECurrentState.Active,
            IsAvailableForRental = true
        };
        var hidden = new Book
        {
            Id = Guid.NewGuid(),
            Name = $"{token} Hidden",
            AuthorId = zetaAuthorId,
            CategoryId = categoryAId,
            CurrentState = (int)Helper.ECurrentState.Active,
            IsAvailableForRental = false
        };
        var deleted = new Book
        {
            Id = Guid.NewGuid(),
            Name = $"{token} Deleted",
            AuthorId = zetaAuthorId,
            CategoryId = categoryAId,
            CurrentState = 0,
            IsAvailableForRental = true
        };

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
            context.AddRange(
                new Category { Id = categoryAId, Name = categoryAName },
                new Category { Id = categoryBId, Name = $"Catalog Category B {suffix}" },
                new Author { Id = zetaAuthorId, Name = zetaAuthorName },
                new Author { Id = alphaAuthorId, Name = alphaAuthorName },
                alpha,
                beta,
                gamma,
                hidden,
                deleted);
            context.BookCopies.AddRange(
                new BookCopy
                {
                    Id = Guid.NewGuid(),
                    BookId = alpha.Id,
                    EditionNumber = 1,
                    SerialNumber = 1,
                    IsAvailableForRental = true
                },
                new BookCopy
                {
                    Id = Guid.NewGuid(),
                    BookId = alpha.Id,
                    EditionNumber = 1,
                    SerialNumber = 2,
                    IsAvailableForRental = false
                },
                AvailableCopy(beta.Id),
                new BookCopy
                {
                    Id = Guid.NewGuid(),
                    BookId = gamma.Id,
                    EditionNumber = 1,
                    SerialNumber = 1,
                    IsAvailableForRental = false
                },
                AvailableCopy(hidden.Id),
                AvailableCopy(deleted.Id));
            await context.SaveChangesAsync();
        }

        return new CatalogSeed(
            token,
            categoryAId,
            categoryAName,
            alphaAuthorName,
            zetaAuthorName,
            alpha.Id,
            $"{token} Alpha",
            $"Description {token}",
            $"Publisher {token}",
            beta.Id,
            $"{token} Beta",
            gamma.Id,
            $"{token} Gamma",
            hidden.Id,
            $"{token} Hidden",
            deleted.Id,
            $"{token} Deleted");
    }

    private static BookCopy AvailableCopy(Guid bookId) => new()
    {
        Id = Guid.NewGuid(),
        BookId = bookId,
        EditionNumber = 1,
        SerialNumber = 1,
        IsAvailableForRental = true
    };

    private async Task<MemberSeed> SeedMemberAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var email = $"catalog-member-{suffix}@test.local";
        var userId = $"catalog-member-{suffix}";
        var now = DateTime.UtcNow;

        using var scope = _factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();

        if (!await roleManager.RoleExistsAsync("User"))
            Assert.True((await roleManager.CreateAsync(new IdentityRole("User"))).Succeeded);

        var user = new ApplicationUser
        {
            Id = userId,
            UserName = email,
            Email = email,
            Name = $"Catalog Member {suffix}",
            ActiveUser = true,
            EmailConfirmed = true,
            ImageUser = string.Empty
        };
        Assert.True((await userManager.CreateAsync(user, Password)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, "User")).Succeeded);

        var governorateId = Guid.NewGuid();
        var areaId = Guid.NewGuid();
        var subscriberId = Guid.NewGuid();
        context.AddRange(
            new Governorate { Id = governorateId, Name = $"Catalog Gov {suffix}" },
            new Area { Id = areaId, Name = $"Catalog Area {suffix}", GovernorateId = governorateId },
            new Subscriber
            {
                Id = subscriberId,
                FirstName = "Catalog",
                LastName = suffix,
                DateOfBirth = now.AddYears(-30),
                NationalId = $"37{suffix}",
                MobileNumber = $"012{suffix}",
                Email = $"catalog-subscriber-{suffix}@test.local",
                GovernorateId = governorateId,
                AreaId = areaId,
                ApplicationUserId = userId
            },
            new Subscription
            {
                Id = Guid.NewGuid(),
                SubscriberId = subscriberId,
                StartDate = now.AddDays(-1),
                EndDate = now.AddDays(10)
            });
        await context.SaveChangesAsync();

        return new MemberSeed(email, userId);
    }

    private static FormUrlEncodedContent BuildForm((string Key, string Value)[] fields, string token)
    {
        var values = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        foreach (var field in fields)
            values[field.Key] = field.Value;
        return new FormUrlEncodedContent(values);
    }

    private static string ExtractToken(string html)
    {
        var match = Regex.Match(
            html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
            RegexOptions.IgnoreCase);
        Assert.True(match.Success, "No antiforgery token found");
        return match.Groups[1].Value;
    }

    private sealed record CatalogSeed(
        string Token,
        Guid CategoryAId,
        string CategoryAName,
        string AlphaAuthorName,
        string ZetaAuthorName,
        Guid AlphaId,
        string AlphaTitle,
        string AlphaDescription,
        string AlphaPublisher,
        Guid BetaId,
        string BetaTitle,
        Guid GammaId,
        string GammaTitle,
        Guid HiddenId,
        string HiddenTitle,
        Guid DeletedId,
        string DeletedTitle);

    private sealed record MemberSeed(string Email, string UserId);
}
