using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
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

/// <summary>
/// Phase 2 contract: catalog filtering/pagination and member actions refresh via
/// AJAX, while every non-JS POST/redirect flow stays available.
/// </summary>
public class Phase2InteractivityTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string Password = "Admin@12345";
    private const string AjaxHeader = "X-Requested-With";
    private const string AjaxValue = "XMLHttpRequest";

    private readonly CustomWebApplicationFactory _factory;

    public Phase2InteractivityTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task MemberAjaxRequest_WithoutAuthentication_Returns401InsteadOfLoginRedirect()
    {
        var client = CreateClient();

        var response = await GetAjaxAsync(client, "/Member/Orders?culture=en");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task PublicCatalog_AjaxRequestReturnsPartialWithoutLayout()
    {
        var client = CreateClient();

        var response = await GetAjaxAsync(client, "/?culture=en&q=phase2-missing-token");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain("<!DOCTYPE html>", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("id=\"available-books-title\"", html);
        Assert.DoesNotContain("id=\"themeToggle\"", html);
        Assert.DoesNotContain("data-catalog-form", html);
        Assert.Contains("class=\"filter-chip\"", html);
        Assert.Contains("No books match your search or filters.", html);
    }

    [Fact]
    public async Task MemberOrders_AjaxCatalogReturnsPartialWithAjaxRequestForms()
    {
        var seed = await SeedMemberAsync();
        var client = await LoginAsync(seed.Email);

        var fullPage = WebUtility.HtmlDecode(
            await client.GetStringAsync("/Member/Orders?culture=en"));
        Assert.Contains("data-catalog-section", fullPage);
        Assert.Contains("data-catalog-results", fullPage);
        Assert.Contains("data-catalog-form", fullPage);
        Assert.Contains("data-ajax-form", fullPage);
        Assert.Contains("data-ajax-target=\"#myRequestsBody\"", fullPage);
        Assert.Contains("id=\"myRequestsBody\"", fullPage);

        var response = await GetAjaxAsync(
            client,
            $"/Member/Orders?culture=en&q={seed.BookToken}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.DoesNotContain("<!DOCTYPE html>", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("id=\"order-books-title\"", html);
        Assert.Contains(seed.BookTitle, html);
        Assert.Contains($"id=\"orderBook_{seed.BookId}\"", html);
        Assert.Contains($"id=\"orderBookCard_{seed.BookId}\"", html);
        Assert.Contains("data-ajax-form", html);
        Assert.Contains("data-ajax-target=\"#myRequestsBody\"", html);
        Assert.Contains("class=\"filter-chip\"", html);
    }

    [Fact]
    public async Task RequestBook_AjaxReturnsJsonThenRequestsPartialRefreshes()
    {
        var seed = await SeedMemberAsync();
        var client = await LoginAsync(seed.Email);
        var ordersPage = await client.GetStringAsync("/Member/Orders?culture=en");
        var token = ExtractToken(ordersPage);

        var response = await PostAjaxAsync(
            client,
            "/Member/RequestBook?culture=en",
            new[] { ("BookId", seed.BookId.ToString()) },
            token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await ReadJsonAsync(response);
        Assert.True(json.GetProperty("success").GetBoolean());
        Assert.Equal("success", json.GetProperty("variant").GetString());
        Assert.Contains("Rental request sent for admin approval", json.GetProperty("message").GetString());
        Assert.Equal("/Member/RequestsPartial", json.GetProperty("refreshUrl").GetString());

        var refresh = await GetAjaxAsync(client, json.GetProperty("refreshUrl").GetString()!);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var partial = WebUtility.HtmlDecode(await refresh.Content.ReadAsStringAsync());
        Assert.DoesNotContain("<!DOCTYPE html>", partial, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("id=\"tableMyRequests\"", partial);
        Assert.Contains(seed.BookTitle, partial);
        Assert.Contains("data-ajax-form", partial);
        Assert.Contains("data-ajax-target=\"#myRequestsBody\"", partial);

        var requestId = await FindRequestIdAsync(seed.UserId, seed.BookId);
        var cancelResponse = await PostAjaxAsync(
            client,
            "/Member/CancelRequest?culture=en",
            new[] { ("RequestId", requestId.ToString()) },
            ExtractToken(partial));
        Assert.Equal(HttpStatusCode.OK, cancelResponse.StatusCode);
        var cancelJson = await ReadJsonAsync(cancelResponse);
        Assert.True(cancelJson.GetProperty("success").GetBoolean());
        Assert.Equal("/Member/RequestsPartial", cancelJson.GetProperty("refreshUrl").GetString());

        var afterCancel = await GetAjaxAsync(client, "/Member/RequestsPartial?culture=en");
        var afterCancelHtml = WebUtility.HtmlDecode(await afterCancel.Content.ReadAsStringAsync());
        Assert.Contains("Cancelled", afterCancelHtml);
        Assert.DoesNotContain($"cancelRequest_{requestId}", afterCancelHtml);

        // AJAX feedback must not leak into the flash of the next full page load.
        var freshOrders = WebUtility.HtmlDecode(
            await client.GetStringAsync("/Member/Orders?culture=en"));
        Assert.DoesNotContain("Rental request sent for admin approval", freshOrders);
    }

    [Fact]
    public async Task RentalActions_AjaxReturnJsonAndPartialRefreshes()
    {
        var seed = await SeedMemberAsync();
        var client = await LoginAsync(seed.Email);
        var (_, rentalId, _) = await CreateAndApproveRequestAsync(seed);

        var page = await client.GetStringAsync("/Member/MyRentals?culture=en");
        var token = ExtractToken(page);
        var requestedEndDate = DateTime.UtcNow.AddDays(30).ToString("yyyy-MM-dd");

        var extendResponse = await PostAjaxAsync(
            client,
            "/Member/ExtendCopy?culture=en",
            new[]
            {
                ("RentalId", rentalId.ToString()),
                ("BookCopyId", seed.CopyId.ToString()),
                ("NewEndDate", requestedEndDate)
            },
            token);
        Assert.Equal(HttpStatusCode.OK, extendResponse.StatusCode);
        var extendJson = await ReadJsonAsync(extendResponse);
        Assert.True(extendJson.GetProperty("success").GetBoolean());
        Assert.Equal("/Member/MyRentalsPartial", extendJson.GetProperty("refreshUrl").GetString());
        Assert.Contains("Rental extended successfully", extendJson.GetProperty("message").GetString());

        var extendPartialResponse = await GetAjaxAsync(
            client,
            extendJson.GetProperty("refreshUrl").GetString()!);
        var extendPartial = WebUtility.HtmlDecode(
            await extendPartialResponse.Content.ReadAsStringAsync());
        Assert.DoesNotContain("<!DOCTYPE html>", extendPartial, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("id=\"tableMyRentals\"", extendPartial);
        Assert.Contains($"id=\"extendCopy_{rentalId}_{seed.CopyId}\"", extendPartial);

        var returnResponse = await PostAjaxAsync(
            client,
            "/Member/ReturnCopy?culture=en",
            new[]
            {
                ("RentalId", rentalId.ToString()),
                ("BookCopyId", seed.CopyId.ToString())
            },
            ExtractToken(extendPartial));
        Assert.Equal(HttpStatusCode.OK, returnResponse.StatusCode);
        var returnJson = await ReadJsonAsync(returnResponse);
        Assert.True(returnJson.GetProperty("success").GetBoolean());
        Assert.Contains("Book returned successfully", returnJson.GetProperty("message").GetString());

        var returnPartial = WebUtility.HtmlDecode(
            await (await GetAjaxAsync(client, "/Member/MyRentalsPartial?culture=en"))
                .Content.ReadAsStringAsync());
        Assert.DoesNotContain($"id=\"returnCopy_{rentalId}_{seed.CopyId}\"", returnPartial);
        Assert.Contains("Returned", returnPartial);
    }

    [Fact]
    public async Task SubscriptionRenewal_AjaxReturnsJsonAndPartialRefresh()
    {
        var seed = await SeedMemberAsync();
        var client = await LoginAsync(seed.Email);
        var page = await client.GetStringAsync("/Member/Subscriptions?culture=en");

        var response = await PostAjaxAsync(
            client,
            "/Member/RenewSubscription?culture=en",
            Array.Empty<(string, string)>(),
            ExtractToken(page));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await ReadJsonAsync(response);
        Assert.True(json.GetProperty("success").GetBoolean());
        Assert.Contains("Subscription renewed successfully", json.GetProperty("message").GetString());
        Assert.Equal("/Member/SubscriptionsPartial", json.GetProperty("refreshUrl").GetString());

        var partial = WebUtility.HtmlDecode(
            await (await GetAjaxAsync(client, "/Member/SubscriptionsPartial?culture=en"))
                .Content.ReadAsStringAsync());
        Assert.DoesNotContain("<!DOCTYPE html>", partial, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("id=\"tableMemberSubscriptions\"", partial);
        Assert.Contains("data-ajax-form", partial);
        Assert.Contains("data-ajax-target=\"#mySubscriptionsBody\"", partial);
    }

    [Fact]
    public async Task NotificationActions_AjaxReturnUnreadCountAndRefreshPartial()
    {
        var seed = await SeedMemberAsync();
        var notificationIds = await SeedNotificationsAsync(seed, 2);
        var client = await LoginAsync(seed.Email);

        var page = WebUtility.HtmlDecode(await client.GetStringAsync("/Member/Notifications?culture=en"));
        Assert.Contains("data-bk-notification-badge", page);
        Assert.Matches("data-bk-notification-badge[^>]*>2</span>", page);
        var token = ExtractToken(page);

        var markOne = await PostAjaxAsync(
            client,
            "/Member/MarkNotificationRead?culture=en",
            new[] { ("id", notificationIds[0].ToString()) },
            token);
        Assert.Equal(HttpStatusCode.OK, markOne.StatusCode);
        var markOneJson = await ReadJsonAsync(markOne);
        Assert.True(markOneJson.GetProperty("success").GetBoolean());
        Assert.Equal(1, markOneJson.GetProperty("unreadCount").GetInt32());
        Assert.Equal("/Member/NotificationsPartial", markOneJson.GetProperty("refreshUrl").GetString());
        Assert.Contains("Notification marked as read", markOneJson.GetProperty("message").GetString());

        var markAll = await PostAjaxAsync(
            client,
            "/Member/MarkAllNotificationsRead?culture=en",
            Array.Empty<(string, string)>(),
            token);
        var markAllJson = await ReadJsonAsync(markAll);
        Assert.True(markAllJson.GetProperty("success").GetBoolean());
        Assert.Equal(0, markAllJson.GetProperty("unreadCount").GetInt32());
        Assert.Contains("All notifications marked as read", markAllJson.GetProperty("message").GetString());

        var deleteRead = await PostAjaxAsync(
            client,
            "/Member/DeleteReadNotifications?culture=en",
            Array.Empty<(string, string)>(),
            token);
        var deleteReadJson = await ReadJsonAsync(deleteRead);
        Assert.True(deleteReadJson.GetProperty("success").GetBoolean());
        Assert.Equal(0, deleteReadJson.GetProperty("unreadCount").GetInt32());
        Assert.Contains("Read notifications cleared", deleteReadJson.GetProperty("message").GetString());

        var partial = WebUtility.HtmlDecode(
            await (await GetAjaxAsync(client, "/Member/NotificationsPartial?culture=en"))
                .Content.ReadAsStringAsync());
        Assert.DoesNotContain("<!DOCTYPE html>", partial, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("No notifications", partial);
        Assert.DoesNotContain("id=\"tableMemberNotifications\"", partial);
    }

    [Fact]
    public async Task AjaxMemberAction_WithoutAntiforgeryToken_ReturnsBadRequest()
    {
        var seed = await SeedMemberAsync();
        var client = await LoginAsync(seed.Email);

        var response = await PostAjaxAsync(
            client,
            "/Member/RequestBook?culture=en",
            new[] { ("BookId", seed.BookId.ToString()) },
            token: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AppJs_ContainsPhase2AjaxHooks()
    {
        var client = CreateClient();

        var js = await client.GetStringAsync("/web/js/app.js");

        Assert.Contains("initCatalogAjax", js);
        Assert.Contains("initAjaxForms", js);
        Assert.Contains("data-catalog-form", js);
        Assert.Contains("data-ajax-form", js);
        Assert.Contains("history.pushState", js);
        Assert.Contains("popstate", js);
        Assert.Contains("data-bk-notification-badge", js);
        Assert.Contains("bookify:ajax-loaded", js);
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

    private static async Task<HttpResponseMessage> GetAjaxAsync(HttpClient client, string url)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(AjaxHeader, AjaxValue);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> PostAjaxAsync(
        HttpClient client,
        string url,
        (string Key, string Value)[] fields,
        string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add(AjaxHeader, AjaxValue);
        var values = new Dictionary<string, string>();
        if (!string.IsNullOrEmpty(token))
            values["__RequestVerificationToken"] = token;
        foreach (var field in fields)
            values[field.Key] = field.Value;
        request.Content = new FormUrlEncodedContent(values);
        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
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

    private async Task<Guid[]> SeedNotificationsAsync(MemberSeed seed, int count)
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
        var notifications = Enumerable.Range(0, count)
            .Select(index => new MemberNotification
            {
                Id = Guid.NewGuid(),
                SubscriberId = seed.SubscriberId,
                ApplicationUserId = seed.UserId,
                Kind = MemberNotificationKind.Welcome,
                DedupeKey = $"phase2:{seed.UserId}:{index}:{Guid.NewGuid():N}",
                CreatedOn = DateTime.UtcNow.AddMinutes(-index)
            })
            .ToArray();
        context.MemberNotifications.AddRange(notifications);
        await context.SaveChangesAsync();
        return notifications.Select(item => item.Id).ToArray();
    }

    private async Task<MemberSeed> SeedMemberAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var email = $"phase2-member-{suffix}@test.local";
        var userId = $"phase2-member-{suffix}";
        var now = DateTime.UtcNow;
        var bookToken = $"phase2book{suffix}";
        var bookTitle = $"000 {bookToken} Phase2 Book {suffix}";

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
            Name = $"Phase2 {suffix}",
            ActiveUser = true,
            EmailConfirmed = true,
            ImageUser = string.Empty
        };
        Assert.True((await userManager.CreateAsync(user, Password)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, "User")).Succeeded);

        var governorateId = Guid.NewGuid();
        var areaId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var copyId = Guid.NewGuid();
        var subscriberId = Guid.NewGuid();
        var authorId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();

        context.AddRange(
            new Governorate { Id = governorateId, Name = $"Phase2 Gov {suffix}" },
            new Area { Id = areaId, Name = $"Phase2 Area {suffix}", GovernorateId = governorateId },
            new Author { Id = authorId, Name = $"Phase2 Author {suffix}" },
            new Category { Id = categoryId, Name = $"Phase2 Category {suffix}" },
            new Book
            {
                Id = bookId,
                Name = bookTitle,
                AuthorId = authorId,
                CategoryId = categoryId,
                CurrentState = (int)Helper.ECurrentState.Active,
                IsAvailableForRental = true
            },
            new BookCopy
            {
                Id = copyId,
                BookId = bookId,
                EditionNumber = 1,
                SerialNumber = 1,
                IsAvailableForRental = true
            },
            new Subscriber
            {
                Id = subscriberId,
                FirstName = "Phase2",
                LastName = suffix,
                DateOfBirth = now.AddYears(-30),
                NationalId = $"35{suffix}",
                MobileNumber = $"012{suffix}",
                Email = $"phase2-subscriber-{suffix}@test.local",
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

        return new MemberSeed(
            email,
            userId,
            subscriberId,
            bookId,
            copyId,
            bookTitle,
            bookToken);
    }

    private async Task<Guid> FindRequestIdAsync(string userId, Guid bookId)
    {
        using var scope = _factory.Services.CreateScope();
        var requests = scope.ServiceProvider.GetRequiredService<IRentalRequestRepository>();
        var result = await requests.GetByApplicationUserIdAsync(userId);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!.First(request => request.BookId == bookId).Id;
    }

    private async Task<(Guid RequestId, Guid RentalId, DateTime RentalDate)> CreateAndApproveRequestAsync(
        MemberSeed seed)
    {
        using var scope = _factory.Services.CreateScope();
        var requests = scope.ServiceProvider.GetRequiredService<IRentalRequestRepository>();
        var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();

        var created = await requests.CreateForUserAsync(seed.UserId, seed.BookId, seed.CopyId);
        Assert.True(created.IsSuccess, created.Error?.Message);
        var approved = await requests.ApproveAsync(created.Value, new[] { seed.CopyId }, "phase2-approver");
        Assert.True(approved.IsSuccess, approved.Error?.Message);

        var rentalId = approved.Value!.Value;
        var rentalDate = (await context.RentalCopies.SingleAsync(x => x.BookCopyId == seed.CopyId)).RentalDate;
        return (created.Value, rentalId, rentalDate);
    }

    private sealed record MemberSeed(
        string Email,
        string UserId,
        Guid SubscriberId,
        Guid BookId,
        Guid CopyId,
        string BookTitle,
        string BookToken);
}
