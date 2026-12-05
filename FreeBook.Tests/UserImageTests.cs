using System.Net;
using System.Text.RegularExpressions;
using Domin.Entity;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FreeBook.Tests;

/// <summary>
/// Covers avatar handling in the admin user form: an update without a new file
/// must keep the stored image, a new upload replaces and removes the old file, a
/// rejected upload changes nothing, and a posted image name is never trusted.
/// </summary>
public class UserImageTests
{
    private const string AdminEmail = "image-admin@test.local";
    private const string AdminPassword = "Admin@12345";
    private const string NewPassword = "Dummy@12345";

    private static readonly byte[] PngBytes = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    [Fact]
    public async Task UpdateWithoutFile_KeepsExistingImageAndIgnoresPostedName()
    {
        using var factory = new CustomWebApplicationFactory();
        await SeedRolesAsync(factory);
        await SeedAdminAsync(factory);
        var oldImage = $"{Guid.NewGuid():N}.png";
        var email = await SeedUserAsync(factory, oldImage);

        using var client = await CreateLoggedInAdminClientAsync(factory);
        var userId = await GetUserIdAsync(factory, email);
        var token = await GetRegisterTokenAsync(client);

        using var content = BuildRegisterForm(userId, "Image User", email, "User", active: true, token);
        // A posted image name must never be trusted.
        content.Add(new StringContent("attacker.png"), "NewRegister.ImageUser");

        var response = await client.PostAsync("/Admin/Accounts/Register?culture=en", content);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var user = await FindUserAsync(factory, email);
        Assert.NotNull(user);
        Assert.Equal(oldImage, user!.ImageUser);
    }

    [Fact]
    public async Task UpdateWithNewFile_ReplacesImageAndDeletesOldFile()
    {
        using var factory = new CustomWebApplicationFactory();
        await SeedRolesAsync(factory);
        await SeedAdminAsync(factory);
        var oldImage = $"{Guid.NewGuid():N}.png";
        var oldPath = CreateImageFile(oldImage);
        var email = await SeedUserAsync(factory, oldImage);

        using var client = await CreateLoggedInAdminClientAsync(factory);
        var userId = await GetUserIdAsync(factory, email);
        var token = await GetRegisterTokenAsync(client);

        try
        {
            using var content = BuildRegisterForm(userId, "Image User", email, "User", active: true, token);
            content.Add(new ByteArrayContent(PngBytes), "imageFile", "avatar.PNG");

            var response = await client.PostAsync("/Admin/Accounts/Register?culture=en", content);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

            var user = await FindUserAsync(factory, email);
            Assert.NotNull(user);
            Assert.NotEqual(oldImage, user!.ImageUser);
            Assert.EndsWith(".png", user.ImageUser);
            Assert.True(File.Exists(GetImagePath(user.ImageUser!)));
            Assert.False(File.Exists(oldPath));
        }
        finally
        {
            DeleteFileQuietly(oldPath);
            var user = await FindUserAsync(factory, email);
            if (!string.IsNullOrWhiteSpace(user?.ImageUser))
                DeleteFileQuietly(GetImagePath(user!.ImageUser!));
        }
    }

    [Fact]
    public async Task UpdateWithInvalidFile_ChangesNothing()
    {
        using var factory = new CustomWebApplicationFactory();
        await SeedRolesAsync(factory);
        await SeedAdminAsync(factory);
        var oldImage = $"{Guid.NewGuid():N}.png";
        var oldPath = CreateImageFile(oldImage);
        var email = await SeedUserAsync(factory, oldImage);

        using var client = await CreateLoggedInAdminClientAsync(factory);
        var userId = await GetUserIdAsync(factory, email);
        var token = await GetRegisterTokenAsync(client);

        using var content = BuildRegisterForm(userId, "Image User", email, "User", active: true, token);
        content.Add(new ByteArrayContent(new byte[] { (byte)'x' }), "imageFile", "invalid.txt");

        var response = await client.PostAsync("/Admin/Accounts/Register?culture=en", content);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var user = await FindUserAsync(factory, email);
        Assert.NotNull(user);
        Assert.Equal(oldImage, user!.ImageUser);
        Assert.True(File.Exists(oldPath));
    }

    [Fact]
    public async Task CreateWithImage_StoresFileAndName()
    {
        using var factory = new CustomWebApplicationFactory();
        await SeedRolesAsync(factory);
        await SeedAdminAsync(factory);
        var email = $"image-user-{Guid.NewGuid():N}@test.local";

        using var client = await CreateLoggedInAdminClientAsync(factory);
        var token = await GetRegisterTokenAsync(client);

        try
        {
            using var content = BuildRegisterForm(string.Empty, "New Image", email, "User", active: true, token);
            content.Add(new ByteArrayContent(PngBytes), "imageFile", "avatar.png");

            var response = await client.PostAsync("/Admin/Accounts/Register?culture=en", content);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

            var user = await FindUserAsync(factory, email);
            Assert.NotNull(user);
            Assert.False(string.IsNullOrWhiteSpace(user!.ImageUser));
            Assert.True(File.Exists(GetImagePath(user.ImageUser!)));
        }
        finally
        {
            var user = await FindUserAsync(factory, email);
            if (!string.IsNullOrWhiteSpace(user?.ImageUser))
                DeleteFileQuietly(GetImagePath(user!.ImageUser!));
        }
    }

    private static MultipartFormDataContent BuildRegisterForm(
        string id,
        string name,
        string email,
        string role,
        bool active,
        string token)
    {
        var content = new MultipartFormDataContent
        {
            { new StringContent(token), "__RequestVerificationToken" },
            { new StringContent(id), "NewRegister.Id" },
            { new StringContent(name), "NewRegister.Name" },
            { new StringContent(email), "NewRegister.Email" },
            { new StringContent(role), "NewRegister.RoleName" },
            { new StringContent(NewPassword), "NewRegister.Password" },
            { new StringContent(NewPassword), "NewRegister.ConfirmPassword" }
        };

        if (active)
            content.Add(new StringContent("true"), "NewRegister.ActiveUser");

        return content;
    }

    private static async Task SeedRolesAsync(CustomWebApplicationFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        foreach (var roleName in new[] { "Admin", "User" })
        {
            if (!await roleManager.RoleExistsAsync(roleName))
                await roleManager.CreateAsync(new IdentityRole(roleName));
        }
    }

    private static async Task SeedAdminAsync(CustomWebApplicationFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var admin = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = AdminEmail,
            Email = AdminEmail,
            Name = "Image Admin",
            ActiveUser = true,
            EmailConfirmed = true,
            ImageUser = string.Empty
        };

        var created = await userManager.CreateAsync(admin, AdminPassword);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(error => error.Description)));
        Assert.True((await userManager.AddToRoleAsync(admin, "Admin")).Succeeded);
    }

    private static async Task<string> SeedUserAsync(CustomWebApplicationFactory factory, string imageUser)
    {
        var email = $"image-user-{Guid.NewGuid():N}@test.local";

        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = email,
            Email = email,
            Name = "Image User",
            ActiveUser = true,
            EmailConfirmed = true,
            ImageUser = imageUser
        };

        var created = await userManager.CreateAsync(user, NewPassword);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(error => error.Description)));
        Assert.True((await userManager.AddToRoleAsync(user, "User")).Succeeded);

        return email;
    }

    private static async Task<HttpClient> CreateLoggedInAdminClientAsync(CustomWebApplicationFactory factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var token = ExtractToken(await client.GetStringAsync("/Admin?culture=en"));
        var response = await client.PostAsync(
            "/Admin/Accounts/Login?culture=en",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = AdminEmail,
                ["Password"] = AdminPassword,
                ["RememberMe"] = "false",
                ["__RequestVerificationToken"] = token
            }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return client;
    }

    private static async Task<string> GetRegisterTokenAsync(HttpClient client)
    {
        var html = await client.GetStringAsync("/Admin/Accounts/Register?culture=en");
        return ExtractToken(html);
    }

    private static async Task<ApplicationUser?> FindUserAsync(
        CustomWebApplicationFactory factory,
        string email)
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

    private static string GetImagePath(string imageName) =>
        Path.Combine("wwwroot", Helper.PathSaveImageUser, Path.GetFileName(imageName));

    private static string CreateImageFile(string imageName)
    {
        var path = GetImagePath(imageName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, PngBytes);
        return path;
    }

    private static void DeleteFileQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
            // Best-effort cleanup only.
        }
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
