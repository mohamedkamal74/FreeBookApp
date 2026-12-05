using System.Net;
using System.Text.RegularExpressions;
using Domin.Entity;
using FreeBook.Security;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FreeBook.Tests;

/// <summary>
/// Covers the high-priority account-security fixes: disabled accounts cannot sign
/// in (password or linked Google), deactivation rotates the security stamp, the
/// last Admin cannot be removed/deleted/deactivated, and a failed delete leaves
/// the account intact.
/// </summary>
public class AccountSecurityTests
{
    private const string Password = "Admin@12345";
    private const string NewPassword = "Dummy@12345";

    [Fact]
    public async Task InactiveUser_CannotSignInWithPassword()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = CreateClient(factory);
        var email = await SeedUserAsync(factory, "User", active: false);

        var response = await LoginAsync(client, email, Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var protectedResponse = await client.GetAsync("/Member/Orders");
        Assert.Equal(HttpStatusCode.Redirect, protectedResponse.StatusCode);
        Assert.Contains("/Admin/Accounts/Login", protectedResponse.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task InactiveLinkedGoogleUser_IsSignedOut()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = CreateClient(factory);
        await SeedUserAsync(
            factory,
            "User",
            active: false,
            email: FakeGoogleAuthHandler.Email,
            addGoogleLogin: true);

        var challenge = await client.GetAsync("/Admin/Accounts/ExternalLogin?culture=en");
        Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);

        var callback = await client.GetAsync(challenge.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);

        // The area route ({area}/{controller=Accounts}/{action=Login}) trims the
        // default controller/action, so the login URL is "/Admin".
        Assert.Equal("/Admin", callback.Headers.Location!.OriginalString);

        var protectedResponse = await client.GetAsync("/Member/Orders");
        Assert.Equal(HttpStatusCode.Redirect, protectedResponse.StatusCode);
    }

    [Fact]
    public async Task Admin_CannotDeleteSelf()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = CreateClient(factory);
        var adminEmail = await SeedUserAsync(factory, "Admin");
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, adminEmail, Password)).StatusCode);

        var adminId = await GetUserIdAsync(factory, adminEmail);
        var token = await GetRegisterTokenAsync(client);
        var response = await client.PostAsync(
            "/Admin/Accounts/DeleteUser?culture=en",
            BuildDeleteForm(adminId, token));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByEmailAsync(adminEmail);
        Assert.NotNull(admin);
        Assert.True(await userManager.IsInRoleAsync(admin!, "Admin"));
    }

    [Fact]
    public async Task Admin_CannotDeleteLastAdmin()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = CreateClient(factory);
        var firstAdminEmail = await SeedUserAsync(factory, "Admin");
        var signedInAdminEmail = await SeedUserAsync(factory, "Admin");
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, signedInAdminEmail, Password)).StatusCode);

        // Remove the signed-in admin's role behind its back. Its cookie still carries
        // the Admin claim, so it can attempt the delete, but the target is now the
        // only remaining Admin and must be protected.
        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var signedInAdmin = await userManager.FindByEmailAsync(signedInAdminEmail);
            Assert.NotNull(signedInAdmin);
            Assert.True((await userManager.RemoveFromRoleAsync(signedInAdmin!, "Admin")).Succeeded);
        }

        var firstAdminId = await GetUserIdAsync(factory, firstAdminEmail);
        var token = await GetRegisterTokenAsync(client);
        var response = await client.PostAsync(
            "/Admin/Accounts/DeleteUser?culture=en",
            BuildDeleteForm(firstAdminId, token));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var firstAdmin = await userManager.FindByEmailAsync(firstAdminEmail);
            Assert.NotNull(firstAdmin);
            Assert.True(await userManager.IsInRoleAsync(firstAdmin!, "Admin"));
        }
    }

    [Fact]
    public async Task Admin_CannotRemoveOwnAdminRole()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = CreateClient(factory);
        var adminEmail = await SeedUserAsync(factory, "Admin");
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, adminEmail, Password)).StatusCode);

        var adminId = await GetUserIdAsync(factory, adminEmail);
        var token = await GetRegisterTokenAsync(client);
        var response = await client.PostAsync(
            "/Admin/Accounts/Register?culture=en",
            BuildRegisterForm(adminId, "Security Admin", adminEmail, "User", active: true, token));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByEmailAsync(adminEmail);
        Assert.NotNull(admin);
        Assert.True(await userManager.IsInRoleAsync(admin!, "Admin"));
        Assert.False(await userManager.IsInRoleAsync(admin!, "User"));
        Assert.True(admin!.ActiveUser);
    }

    [Fact]
    public async Task Admin_CannotDeactivateLastActiveAdmin()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = CreateClient(factory);
        var adminEmail = await SeedUserAsync(factory, "Admin");
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, adminEmail, Password)).StatusCode);

        var adminId = await GetUserIdAsync(factory, adminEmail);
        var token = await GetRegisterTokenAsync(client);
        var response = await client.PostAsync(
            "/Admin/Accounts/Register?culture=en",
            BuildRegisterForm(adminId, "Security Admin", adminEmail, "Admin", active: false, token));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var admin = await FindUserAsync(factory, adminEmail);
        Assert.NotNull(admin);
        Assert.True(admin!.ActiveUser);
    }

    [Fact]
    public async Task DeactivatingUser_RotatesSecurityStamp()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = CreateClient(factory);
        var adminEmail = await SeedUserAsync(factory, "Admin");
        var userEmail = await SeedUserAsync(factory, "User");
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, adminEmail, Password)).StatusCode);

        var userId = await GetUserIdAsync(factory, userEmail);
        var before = await FindUserAsync(factory, userEmail);
        Assert.NotNull(before);

        var token = await GetRegisterTokenAsync(client);
        var response = await client.PostAsync(
            "/Admin/Accounts/Register?culture=en",
            BuildRegisterForm(userId, "Security User", userEmail, "User", active: false, token));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var after = await FindUserAsync(factory, userEmail);
        Assert.NotNull(after);
        Assert.False(after!.ActiveUser);
        Assert.NotEqual(before!.SecurityStamp, after.SecurityStamp);
    }

    [Fact]
    public async Task Admin_CanDeleteUser_AndImageIsRemovedAfterSuccess()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = CreateClient(factory);
        var adminEmail = await SeedUserAsync(factory, "Admin");
        var imageName = $"security-{Guid.NewGuid():N}.png";
        var userEmail = await SeedUserAsync(factory, "User", imageUser: imageName);

        var imagePath = Path.Combine("wwwroot", Helper.PathSaveImageUser, imageName);
        Directory.CreateDirectory(Path.GetDirectoryName(imagePath)!);
        await File.WriteAllBytesAsync(imagePath, new byte[] { 0x89, 0x50, 0x4E, 0x47 });

        try
        {
            Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, adminEmail, Password)).StatusCode);

            var userId = await GetUserIdAsync(factory, userEmail);
            var token = await GetRegisterTokenAsync(client);
            var response = await client.PostAsync(
                "/Admin/Accounts/DeleteUser?culture=en",
                BuildDeleteForm(userId, token));

            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Null(await FindUserAsync(factory, userEmail));
            Assert.False(File.Exists(imagePath));
        }
        finally
        {
            if (File.Exists(imagePath))
                File.Delete(imagePath);
        }
    }

    [Fact]
    public void RateLimiter_PartitionsByClientAddress()
    {
        var first = new DefaultHttpContext();
        first.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.10");

        var second = new DefaultHttpContext();
        second.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.11");

        var firstPartition = ClientRateLimitPolicy.PerClient(first);
        var secondPartition = ClientRateLimitPolicy.PerClient(second);

        Assert.Equal("203.0.113.10", firstPartition.PartitionKey);
        Assert.Equal("203.0.113.11", secondPartition.PartitionKey);
        Assert.NotEqual(firstPartition.PartitionKey, secondPartition.PartitionKey);
    }

    private static HttpClient CreateClient(CustomWebApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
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

    private static async Task<string> GetRegisterTokenAsync(HttpClient client)
    {
        var html = await client.GetStringAsync("/Admin/Accounts/Register?culture=en");
        return ExtractToken(html);
    }

    private static FormUrlEncodedContent BuildDeleteForm(string userId, string token) =>
        new(new Dictionary<string, string>
        {
            ["userId"] = userId,
            ["__RequestVerificationToken"] = token
        });

    private static FormUrlEncodedContent BuildRegisterForm(
        string id,
        string name,
        string email,
        string role,
        bool active,
        string token)
    {
        var values = new Dictionary<string, string>
        {
            ["NewRegister.Id"] = id,
            ["NewRegister.Name"] = name,
            ["NewRegister.Email"] = email,
            ["NewRegister.RoleName"] = role,
            ["NewRegister.Password"] = NewPassword,
            ["NewRegister.ConfirmPassword"] = NewPassword,
            ["__RequestVerificationToken"] = token
        };

        if (active)
            values["NewRegister.ActiveUser"] = "true";

        return new FormUrlEncodedContent(values);
    }

    private static async Task<string> SeedUserAsync(
        CustomWebApplicationFactory factory,
        string role,
        bool active = true,
        string? email = null,
        bool addGoogleLogin = false,
        string? imageUser = null)
    {
        email ??= $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local";

        using var scope = factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        foreach (var roleName in new[] { "Admin", "User" })
        {
            if (!await roleManager.RoleExistsAsync(roleName))
                await roleManager.CreateAsync(new IdentityRole(roleName));
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = email,
            Email = email,
            Name = $"Security {role}",
            ActiveUser = active,
            EmailConfirmed = true,
            ImageUser = imageUser ?? string.Empty
        };

        var created = await userManager.CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(error => error.Description)));
        Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);

        if (addGoogleLogin)
        {
            var login = new UserLoginInfo("Google", "google-test-provider-key", "Google");
            var added = await userManager.AddLoginAsync(user, login);
            Assert.True(added.Succeeded, string.Join("; ", added.Errors.Select(error => error.Description)));
        }

        return email;
    }

    private static async Task<ApplicationUser?> FindUserAsync(CustomWebApplicationFactory factory, string email)
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        return await userManager.FindByEmailAsync(email);
    }

    private static async Task<string> GetUserIdAsync(CustomWebApplicationFactory factory, string email)
    {
        var user = await FindUserAsync(factory, email);
        Assert.NotNull(user);
        return user!.Id;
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
