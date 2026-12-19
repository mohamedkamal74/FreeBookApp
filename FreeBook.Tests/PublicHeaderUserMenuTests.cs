using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FreeBook.Tests;

public class PublicHeaderUserMenuTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string Password = "Header@12345";

    private readonly CustomWebApplicationFactory _factory;

    public PublicHeaderUserMenuTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AnonymousHeader_ShowsSignInWithoutAccountMenu()
    {
        var client = CreateClient();

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/?culture=en"));

        Assert.DoesNotContain("class=\"header-user\"", html);
        Assert.DoesNotContain("class=\"user-menu\"", html);
        Assert.DoesNotContain("/Admin/Accounts/LogOut", html);
        var navStart = html.IndexOf("<nav", StringComparison.Ordinal);
        var navEnd = html.IndexOf("</nav>", navStart, StringComparison.Ordinal);
        Assert.True(navStart >= 0 && navEnd > navStart, "Main navigation not found");
        var nav = html[navStart..navEnd];
        Assert.Contains("Sign In", nav);
    }

    [Fact]
    public async Task SignedInHeader_ShowsAvatarNameAndAccountActions()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"header-avatar-{suffix}@test.local";
        var name = $"Header Member {suffix}";
        var imageFile = $"avatar-{suffix}.png";
        await SeedUserAsync(email, name, imageFile);
        var client = await LoginAsync(email);

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/?culture=en"));

        Assert.Contains("class=\"header-user\"", html);
        Assert.Contains("class=\"user-menu\"", html);
        Assert.Contains("aria-label=\"Account menu\"", html);
        Assert.Contains($"src=\"/Images/Users/{imageFile}\"", html);
        Assert.Contains(name, html);
        Assert.Contains("/Admin/Accounts/ChangePassword", html);
        Assert.Contains("/Admin/Accounts/LogOut", html);
        Assert.Contains("name=\"__RequestVerificationToken\"", html);

        var navStart = html.IndexOf("<nav", StringComparison.Ordinal);
        var navEnd = html.IndexOf("</nav>", navStart, StringComparison.Ordinal);
        Assert.True(navStart >= 0 && navEnd > navStart, "Main navigation not found");
        var nav = html[navStart..navEnd];
        Assert.DoesNotContain("/Admin/Accounts/ChangePassword", nav);
        Assert.DoesNotContain("/Admin/Accounts/LogOut", nav);

        var arabic = WebUtility.HtmlDecode(await client.GetStringAsync("/?culture=ar"));
        Assert.Contains("aria-label=\"قائمة الحساب\"", arabic);
        Assert.Contains(name, arabic);
    }

    [Fact]
    public async Task SignedInHeaderWithoutImage_ShowsPersonIcon()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"header-icon-{suffix}@test.local";
        var name = $"Header Icon {suffix}";
        await SeedUserAsync(email, name, imageUser: null);
        var client = await LoginAsync(email);

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/?culture=en"));

        Assert.Contains("class=\"header-user\"", html);
        Assert.Contains("class=\"fas fa-user\"", html);
        Assert.DoesNotContain("/Images/Users/", html);
        Assert.Contains(name, html);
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
            BuildForm(new[]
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

    private async Task SeedUserAsync(string email, string? name, string? imageUser)
    {
        using var scope = _factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (!await roleManager.RoleExistsAsync("User"))
            Assert.True((await roleManager.CreateAsync(new IdentityRole("User"))).Succeeded);

        var user = new ApplicationUser
        {
            Id = $"header-{Guid.NewGuid():N}",
            UserName = email,
            Email = email,
            Name = name,
            ImageUser = imageUser,
            ActiveUser = true,
            EmailConfirmed = true
        };
        var created = await userManager.CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors));
        Assert.True((await userManager.AddToRoleAsync(user, "User")).Succeeded);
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
}
