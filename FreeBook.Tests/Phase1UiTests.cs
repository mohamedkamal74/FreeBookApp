using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FreeBook.Tests;

/// <summary>
/// Phase 1 UI foundation contract: shared design tokens and app.js on every
/// shell, the unified Bootstrap 5 auth layout, and server-rendered active
/// navigation for the public header and admin sidebar.
/// </summary>
public class Phase1UiTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string Password = "Phase1@12345";

    private readonly CustomWebApplicationFactory _factory;

    public Phase1UiTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PublicLayout_LoadsSharedTokensToastAndAppJs()
    {
        var client = _factory.CreateClient();

        var html = await client.GetStringAsync("/?culture=en");

        Assert.Contains("/web/styles/tokens.css", html);
        Assert.Contains("/web/styles/public-theme.css", html);
        Assert.Contains("id=\"bkToastRegion\"", html);
        Assert.Contains("/web/js/app.js", html);
        Assert.True(
            html.IndexOf("/web/styles/tokens.css", StringComparison.Ordinal)
                < html.IndexOf("/web/styles/public-theme.css", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/Admin/Accounts/Login?culture=en")]
    [InlineData("/Admin/Accounts/ForgotPassword?culture=en")]
    [InlineData("/Account/Register?culture=en")]
    public async Task AuthPages_UseSharedBootstrap5Shell(string url)
    {
        var client = _factory.CreateClient();

        var html = await client.GetStringAsync(url);

        Assert.Contains("/lib/bootstrap/dist/css/bootstrap.min.css", html);
        Assert.Contains("/web/styles/tokens.css", html);
        Assert.Contains("/web/styles/public-theme.css", html);
        Assert.Contains("/web/styles/auth.css", html);
        Assert.Contains("/web/js/app.js", html);
        Assert.Contains("id=\"bkToastRegion\"", html);
        Assert.Contains("id=\"themeToggle\"", html);
        Assert.Contains("class=\"lang-switcher\"", html);
        Assert.Contains("class=\"auth-card\"", html);
        Assert.DoesNotContain("adminlte", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("icheck-bootstrap", html, StringComparison.OrdinalIgnoreCase);

        Assert.True(
            html.IndexOf("/web/styles/tokens.css", StringComparison.Ordinal)
                < html.IndexOf("/web/styles/public-theme.css", StringComparison.Ordinal));
        Assert.True(
            html.IndexOf("/web/styles/public-theme.css", StringComparison.Ordinal)
                < html.IndexOf("/web/styles/auth.css", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AuthPages_UseRtlBootstrapForArabic()
    {
        var client = _factory.CreateClient();

        var html = await client.GetStringAsync("/Admin/Accounts/Login?culture=ar");

        Assert.Contains("/lib/bootstrap/dist/css/bootstrap.rtl.min.css", html);
        Assert.DoesNotContain("/lib/bootstrap/dist/css/bootstrap.min.css", html);
        Assert.Contains("dir=\"rtl\"", html);
    }

    [Fact]
    public async Task AuthPages_RenderPasswordTogglesAndLocalizedLabels()
    {
        var client = _factory.CreateClient();

        var html = await client.GetStringAsync("/Account/Register?culture=en");

        Assert.Contains("data-password-toggle=\"Password\"", html);
        Assert.Contains("data-password-toggle=\"ConfirmPassword\"", html);
        Assert.Contains("data-label-show=\"Show password\"", html);
        Assert.Contains("data-label-hide=\"Hide password\"", html);
        Assert.Contains("Use at least 8 characters", html);
    }

    [Fact]
    public async Task PublicHeader_MarksCurrentPageWithAriaCurrent()
    {
        var client = _factory.CreateClient();

        var html = await client.GetStringAsync("/?culture=en");

        Assert.Matches("<a[^>]*href=\"/\"[^>]*aria-current=\"page\"", html);
        Assert.DoesNotMatch("\\sbk-nav(?:[=\\s>])", html);
    }

    [Fact]
    public async Task AdminSidebar_OpensActiveTreeviewAndMarksCurrentLink()
    {
        var email = await SeedUserAsync("Admin");
        var client = CreateClient();
        await LoginAsync(client, email);

        var dashboard = await client.GetStringAsync("/Admin/Dashboard/Index?culture=en");

        Assert.Contains("has-treeview menu-open", dashboard);
        Assert.Matches("<a[^>]*href=\"#\"[^>]*class=\"nav-link active\"", dashboard);
        Assert.Contains("aria-current=\"page\"", dashboard);
        Assert.Contains("/web/styles/tokens.css", dashboard);
        Assert.Contains("/Admin/dist/css/theme.css", dashboard);
        Assert.True(
            dashboard.IndexOf("/web/styles/tokens.css", StringComparison.Ordinal)
                < dashboard.IndexOf("/Admin/dist/css/theme.css", StringComparison.Ordinal));

        var categories = await client.GetStringAsync("/Admin/Categories/Categories?culture=en");

        Assert.DoesNotContain("has-treeview menu-open", categories);
        Assert.Matches(
            "<a[^>]*href=\"/Admin/Categories/Categories\"[^>]*aria-current=\"page\"",
            categories);
    }

    [Fact]
    public async Task HomeFilterChips_RenderRemovableChipForActiveQuery()
    {
        var client = _factory.CreateClient();

        var html = await client.GetStringAsync("/?q=orange&culture=en");

        Assert.Contains("class=\"filter-chip\"", html);
        Assert.Contains("Search books: orange", html);
        Assert.Contains("class=\"filter-chip filter-chip-clear\"", html);
    }

    private HttpClient CreateClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false
    });

    private async Task LoginAsync(HttpClient client, string email)
    {
        var loginPage = await client.GetStringAsync("/Admin?culture=en");
        var token = ExtractToken(loginPage);
        var response = await client.PostAsync(
            "/Admin/Accounts/Login?culture=en",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = Password,
                ["RememberMe"] = "false",
                ["__RequestVerificationToken"] = token
            }));

        Assert.True(
            response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.OK,
            $"Unexpected login status: {response.StatusCode}");
    }

    private async Task<string> SeedUserAsync(string role)
    {
        var email = $"phase1-{Guid.NewGuid():N}@test.local";
        using var scope = _factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (!await roleManager.RoleExistsAsync(role))
        {
            await roleManager.CreateAsync(new IdentityRole(role));
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = email,
            Email = email,
            Name = $"Phase1 {role}",
            ActiveUser = true,
            EmailConfirmed = true,
            ImageUser = string.Empty
        };

        var created = await userManager.CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(error => error.Description)));
        Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);
        return email;
    }

    private static string ExtractToken(string html)
    {
        var match = Regex.Match(
            html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(match.Success, "Antiforgery token not found");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }
}
