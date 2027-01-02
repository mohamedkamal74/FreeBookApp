using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Domin.Entity;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FreeBook.Tests;

/// <summary>
/// Covers the server-side PDF export of the admin reports and the report
/// breadcrumb links back to the reports index.
/// </summary>
public class ReportPdfExportTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string AdminEmail = "report-pdf-admin@test.local";
    private const string UserEmail = "report-pdf-user@test.local";
    private const string Password = "Admin@12345";

    private static readonly string[] ReportSlugs =
    {
        "OverdueBooks",
        "PopularBooks",
        "ActiveSubscribers",
        "ExpiringSubscriptions",
        "RentalHistory",
        "BooksByCategory",
        "BooksByAuthor",
        "Books",
        "Fines"
    };

    private readonly CustomWebApplicationFactory _factory;

    public ReportPdfExportTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Admin_CanDownloadPdf_ForEveryReport_InBothCultures()
    {
        await SeedUserAsync(AdminEmail, "Admin", "Reports Administrator");
        var client = await CreateLoggedInClientAsync(AdminEmail);

        foreach (var slug in ReportSlugs)
        {
            foreach (var culture in new[] { "en", "ar" })
            {
                var response = await client.GetAsync(
                    $"/Admin/Reports/ExportPdf?report={slug}&culture={culture}");

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);

                var disposition = response.Content.Headers.ContentDisposition;
                Assert.NotNull(disposition);
                Assert.Equal("attachment", disposition!.DispositionType);
                Assert.EndsWith(".pdf", disposition.FileName?.Trim('"'), StringComparison.OrdinalIgnoreCase);

                var bytes = await response.Content.ReadAsByteArrayAsync();
                Assert.True(bytes.Length > 4, $"PDF for {slug} ({culture}) was empty.");
                Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
            }
        }
    }

    [Fact]
    public async Task Admin_CanDownloadFilteredPdfReports()
    {
        await SeedUserAsync(AdminEmail, "Admin", "Reports Administrator");
        var subscriberId = Guid.NewGuid();
        var client = await CreateLoggedInClientAsync(AdminEmail);

        var urls = new[]
        {
            $"/Admin/Reports/ExportPdf?report=PopularBooks&dateFrom=2026-01-01&dateTo=2026-12-31&categoryId={Guid.NewGuid()}&authorId={Guid.NewGuid()}&culture=en",
            $"/Admin/Reports/ExportPdf?report=Fines&dateFrom=2026-01-01&dateTo=2026-12-31&subscriberId={subscriberId}&paymentStatus=1&culture=en",
            $"/Admin/Reports/ExportPdf?report=RentalHistory&subscriberId={subscriberId}&culture=en",
            "/Admin/Reports/ExportPdf?report=ExpiringSubscriptions&days=14&culture=en",
            "/Admin/Reports/ExportPdf?report=Books&availableOnly=true&culture=en"
        };

        foreach (var url in urls)
        {
            var response = await client.GetAsync(url);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        }
    }

    [Fact]
    public async Task ExportPdf_UnknownReport_ReturnsNotFound()
    {
        await SeedUserAsync(AdminEmail, "Admin", "Reports Administrator");
        var client = await CreateLoggedInClientAsync(AdminEmail);

        var response = await client.GetAsync("/Admin/Reports/ExportPdf?report=DoesNotExist&culture=en");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ExportPdf_RequiresAdminRole()
    {
        await SeedUserAsync(AdminEmail, "Admin", "Reports Administrator");
        await SeedUserAsync(UserEmail, "User", "Regular User");

        var anonymous = CreateClient();
        var anonymousResponse = await anonymous.GetAsync("/Admin/Reports/ExportPdf?report=Fines&culture=en");
        Assert.Equal(HttpStatusCode.Redirect, anonymousResponse.StatusCode);
        Assert.Contains("/Admin", anonymousResponse.Headers.Location!.OriginalString);

        var user = await CreateLoggedInClientAsync(UserEmail);
        var userResponse = await user.GetAsync("/Admin/Reports/ExportPdf?report=Fines&culture=en");
        Assert.Equal(HttpStatusCode.Redirect, userResponse.StatusCode);
        Assert.Contains("/Admin/Home/Denied", userResponse.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task ReportPages_LinkBreadcrumbBackToReportsIndex()
    {
        await SeedUserAsync(AdminEmail, "Admin", "Reports Administrator");
        var client = await CreateLoggedInClientAsync(AdminEmail);

        foreach (var slug in ReportSlugs)
        {
            var html = await client.GetStringAsync($"/Admin/Reports/{slug}?culture=en");
            Assert.Contains("href=\"/Admin/Reports/Index\"", html);
            Assert.DoesNotContain("href=\"/Admin/Reports\"", html);
        }
    }

    private HttpClient CreateClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false
    });

    private async Task<HttpClient> CreateLoggedInClientAsync(string email)
    {
        var client = CreateClient();
        await LoginAsync(client, email);
        return client;
    }

    private async Task SeedUserAsync(string email, string role, string name)
    {
        using var scope = _factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (!await roleManager.RoleExistsAsync(role))
        {
            await roleManager.CreateAsync(new IdentityRole(role));
        }

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            return;
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            Name = name,
            ActiveUser = true,
            EmailConfirmed = true,
            ImageUser = string.Empty
        };
        var result = await userManager.CreateAsync(user, Password);
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
        await userManager.AddToRoleAsync(user, role);
    }

    private async Task LoginAsync(HttpClient client, string email)
    {
        var loginPage = await client.GetAsync("/Admin?culture=en");
        var token = Regex.Match(
            await loginPage.Content.ReadAsStringAsync(),
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
            RegexOptions.IgnoreCase).Groups[1].Value;
        Assert.False(string.IsNullOrWhiteSpace(token));

        var response = await client.PostAsync("/Admin/Accounts/Login?culture=en", new FormUrlEncodedContent(
            new Dictionary<string, string>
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
}
