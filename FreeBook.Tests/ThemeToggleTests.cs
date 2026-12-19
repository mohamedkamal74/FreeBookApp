using System;
using System.Collections.Generic;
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
/// Covers the light/dark theme toggle on both surfaces: the header button, the
/// anti-flash bootstrap script (light by default, dark only when saved), the
/// explicit dark-mode CSS selectors, and the admin navbar "Home" link that must
/// go to the public storefront instead of the dashboard.
/// </summary>
public class ThemeToggleTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string Password = "Theme@12345";

    private readonly CustomWebApplicationFactory _factory;

    public ThemeToggleTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task HomePage_RendersThemeToggleWithLightDefault()
    {
        var client = CreateClient();

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/?culture=en"));

        Assert.Contains("id=\"themeToggle\"", html);
        Assert.Contains("class=\"theme-toggle\"", html);
        Assert.Contains("aria-label=\"Toggle theme\"", html);

        // Anti-flash bootstrap script: light unless the visitor previously chose dark.
        Assert.Contains("bookify-theme", html);
        Assert.Contains("document.documentElement.setAttribute('data-theme'", html);
        Assert.Contains("saved === 'dark' ? 'dark' : 'light'", html);
    }

    [Fact]
    public async Task HomePage_ThemeToggleLabelIsLocalized()
    {
        var client = CreateClient();

        var arabic = WebUtility.HtmlDecode(await client.GetStringAsync("/?culture=ar"));

        Assert.Contains("id=\"themeToggle\"", arabic);
        Assert.Contains("aria-label=\"تبديل المظهر\"", arabic);
    }

    [Fact]
    public async Task ThemeCss_DefinesExplicitDarkSelector()
    {
        var client = CreateClient();

        var css = await client.GetStringAsync("/web/styles/public-theme.css");

        // Dark mode is opt-in via the attribute, not driven by prefers-color-scheme.
        Assert.Contains(":root[data-theme=\"dark\"]", css);
        Assert.DoesNotContain("@media (prefers-color-scheme: dark)", css);
    }

    [Fact]
    public async Task PublicThemeCss_StylesTablesForDarkMode()
    {
        var client = CreateClient();

        var css = await client.GetStringAsync("/web/styles/public-theme.css");

        // Bootstrap pins .table text to #212529; the theme must route it through
        // the tokens so the Recent Activity table stays readable in dark mode.
        Assert.Contains(".table {", css);
        Assert.Contains("border-bottom: 2px solid var(--bk-border-strong);", css);
    }

    [Fact]
    public async Task AdminPages_RenderThemeToggleWithSharedBootstrap()
    {
        var email = await SeedUserAsync("Admin");
        var client = await LoginAsync(email);

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Admin/Dashboard/Index?culture=en"));

        Assert.Contains("id=\"themeToggle\"", html);
        Assert.Contains("class=\"nav-link theme-toggle-btn\"", html);
        Assert.Contains("aria-label=\"Toggle theme\"", html);

        // Same bookify-theme key and data-theme bootstrap as the public site.
        Assert.Contains("bookify-theme", html);
        Assert.Contains("document.documentElement.setAttribute('data-theme'", html);

        var css = await client.GetStringAsync("/Admin/dist/css/theme.css");
        Assert.Contains("html[data-theme=\"dark\"]", css);
    }

    [Fact]
    public async Task AdminNavbar_HomeLinkGoesToPublicHomeNotDashboard()
    {
        var email = await SeedUserAsync("Admin");
        var client = await LoginAsync(email);

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Admin/Dashboard/Index?culture=en"));

        // The Razor renderer may inject scoped attributes (b-…) between <nav and class=….
        var navMatch = Regex.Match(
            html,
            "<nav[^>]*class=\"main-header[^>]*>[\\s\\S]*?</nav>",
            RegexOptions.IgnoreCase);
        Assert.True(navMatch.Success, "Admin main navbar not found");
        var navbar = navMatch.Value;

        // The navbar "Home" link points at the public storefront …
        Assert.Contains("href=\"/\"", navbar);
        // … and no longer at the dashboard. (value="/Admin/Dashboard/Index" can
        // legitimately appear as the language switcher's returnUrl input.)
        Assert.DoesNotContain("href=\"/Admin/Dashboard/Index\"", navbar);
        // … while the dashboard stays reachable from the sidebar.
        Assert.Contains("href=\"/Admin/Dashboard/Index\"", html);
    }

    private HttpClient CreateClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false
    });

    private async Task<HttpClient> LoginAsync(string email)
    {
        var client = CreateClient();
        var token = ExtractToken(await client.GetStringAsync("/Admin?culture=en"));
        var response = await client.PostAsync("/Admin/Accounts/Login?culture=en",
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
        return client;
    }

    private async Task<string> SeedUserAsync(string role)
    {
        var email = $"theme-{Guid.NewGuid():N}@test.local";
        using var scope = _factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (!await roleManager.RoleExistsAsync(role))
        {
            Assert.True((await roleManager.CreateAsync(new IdentityRole(role))).Succeeded);
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = email,
            Email = email,
            Name = $"Theme {role}",
            ActiveUser = true,
            EmailConfirmed = true,
            ImageUser = string.Empty
        };
        var created = await userManager.CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors));
        Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);
        return email;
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
}
