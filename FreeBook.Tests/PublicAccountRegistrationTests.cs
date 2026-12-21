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

/// <summary>
/// Covers the two public sign-in upgrades: self-service email/password sign-up and
/// a first password for users whose account was provisioned by Google.
/// </summary>
public class PublicAccountRegistrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string Password = "Public@12345";
    private const string NewPassword = "GoogleUser@12345";

    private readonly CustomWebApplicationFactory _factory;

    public PublicAccountRegistrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PublicRegistration_CreatesUserRoleAndSignsInWithPassword()
    {
        var email = $"public-{Guid.NewGuid():N}@test.local";
        var client = CreateClient(_factory);

        var page = await client.GetStringAsync("/Account/Register?culture=en");
        Assert.Contains("Create account", page);
        Assert.Contains("/Admin", page);

        var response = await client.PostAsync(
            "/Account/Register?culture=en",
            BuildRegisterForm(email, ExtractToken(page)));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(email);
            Assert.NotNull(user);
            Assert.True(user!.ActiveUser);
            Assert.True(user.EmailConfirmed);
            Assert.True(await userManager.HasPasswordAsync(user));
            Assert.True(await userManager.IsInRoleAsync(user, "User"));
            Assert.False(await userManager.IsInRoleAsync(user, "Admin"));
        }

        var loginClient = CreateClient(_factory);
        var login = await LoginAsync(loginClient, email, Password);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal("/", login.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await loginClient.GetAsync("/Member/Orders?culture=en")).StatusCode);
    }

    [Fact]
    public async Task PublicRegistration_DuplicateEmailIsRejected()
    {
        var email = $"duplicate-{Guid.NewGuid():N}@test.local";
        await SeedUserAsync(_factory, email, Password, "User");

        var client = CreateClient(_factory);
        var page = await client.GetStringAsync("/Account/Register?culture=en");
        var response = await client.PostAsync(
            "/Account/Register?culture=en",
            BuildRegisterForm(email, ExtractToken(page)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("already exists", await response.Content.ReadAsStringAsync());

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Single(userManager.Users, x => x.Email == email);
    }

    [Fact]
    public async Task PublicRegistration_WeakPasswordIsRejected()
    {
        var email = $"weak-{Guid.NewGuid():N}@test.local";
        var client = CreateClient(_factory);

        var page = await client.GetStringAsync("/Account/Register?culture=en");
        var response = await client.PostAsync(
            "/Account/Register?culture=en",
            BuildRegisterForm(email, ExtractToken(page), "weakpassword"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await userManager.FindByEmailAsync(email));
    }

    [Fact]
    public async Task GoogleCreatedUser_CanSetFirstPasswordAndSignInWithEmail()
    {
        var client = CreateClient(_factory);

        var challenge = await client.GetAsync("/Admin/Accounts/ExternalLogin?culture=en");
        Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
        var callback = await client.GetAsync(challenge.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);

        var email = FakeGoogleAuthHandler.Email;
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(email);
            Assert.NotNull(user);
            Assert.False(await userManager.HasPasswordAsync(user!));
            Assert.True(await userManager.IsInRoleAsync(user!, "User"));
        }

        var page = await client.GetStringAsync("/Account/SetPassword?culture=en");
        Assert.Contains("Set password", page);
        var response = await client.PostAsync(
            "/Account/SetPassword?culture=en",
            BuildPasswordForm(ExtractToken(page)));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(email);
            Assert.NotNull(user);
            Assert.True(await userManager.HasPasswordAsync(user!));
        }

        var loginClient = CreateClient(_factory);
        var login = await LoginAsync(loginClient, email, NewPassword);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal("/", login.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task UserWithPassword_IsRedirectedFromSetPasswordToChangePassword()
    {
        var email = $"local-{Guid.NewGuid():N}@test.local";
        await SeedUserAsync(_factory, email, Password, "User");

        var client = CreateClient(_factory);
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, email, Password)).StatusCode);

        var response = await client.GetAsync("/Account/SetPassword?culture=en");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Admin/Accounts/ChangePassword", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task AnonymousPublicHome_LinksToRegistrationButNotSetPassword()
    {
        var html = await CreateClient(_factory).GetStringAsync("/?culture=en");

        Assert.Contains("/Account/Register", html);
        Assert.Contains("Create account", html);
        Assert.DoesNotContain("/Account/SetPassword", html);
    }

    private static HttpClient CreateClient(CustomWebApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

    private static FormUrlEncodedContent BuildRegisterForm(
        string email,
        string token,
        string password = Password) =>
        new(new Dictionary<string, string>
        {
            ["Name"] = "Public Tester",
            ["Email"] = email,
            ["Password"] = password,
            ["ConfirmPassword"] = password,
            ["__RequestVerificationToken"] = token
        });

    private static FormUrlEncodedContent BuildPasswordForm(string token) =>
        new(new Dictionary<string, string>
        {
            ["NewPassword"] = NewPassword,
            ["ConfirmPassword"] = NewPassword,
            ["__RequestVerificationToken"] = token
        });

    private static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password)
    {
        var token = ExtractToken(await client.GetStringAsync("/Admin?culture=en"));
        return await client.PostAsync(
            "/Admin/Accounts/Login?culture=en",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = password,
                ["RememberMe"] = "false",
                ["__RequestVerificationToken"] = token
            }));
    }

    private static async Task SeedUserAsync(
        CustomWebApplicationFactory factory,
        string email,
        string password,
        string role)
    {
        using var scope = factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (!await roleManager.RoleExistsAsync(role))
            await roleManager.CreateAsync(new IdentityRole(role));

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = email,
            Email = email,
            Name = "Public Test",
            ActiveUser = true,
            EmailConfirmed = true,
            ImageUser = string.Empty
        };

        var created = await userManager.CreateAsync(user, password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(x => x.Description)));
        Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);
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
