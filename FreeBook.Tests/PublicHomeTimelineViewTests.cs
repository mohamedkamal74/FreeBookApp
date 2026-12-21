using System;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Data;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FreeBook.Tests;

public class PublicHomeTimelineViewTests
{
    private const string Password = "Timeline@12345";

    [Fact]
    public async Task AdminPublicHome_RendersRenewalAmountAndFineStatusFromTimeline()
    {
        using var factory = new CustomWebApplicationFactory();
        var email = await SeedAdminAsync(factory);
        await SeedTimelineAsync(factory);

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        var token = ExtractToken(await client.GetStringAsync("/Admin?culture=en"));
        var login = await client.PostAsync("/Admin/Accounts/Login?culture=en",
            new FormUrlEncodedContent(new System.Collections.Generic.Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = Password,
                ["RememberMe"] = "false",
                ["__RequestVerificationToken"] = token
            }));
        Assert.True(login.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.OK,
            $"Unexpected login status: {login.StatusCode}");

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/?culture=en"));
        var section = Regex.Match(
            html,
            "<section class=\"features\" aria-labelledby=\"admin-timeline-title\">[\\s\\S]*?</section>");
        Assert.True(section.Success, "Recent Activity section not rendered for admin");

        Assert.Contains("Recent Activity", section.Value);
        Assert.Contains("12.5 USD", section.Value);
        Assert.Contains("Paid", section.Value);
        Assert.Contains("7", section.Value);
        Assert.Contains("Unpaid", section.Value);
    }

    private static async Task<string> SeedAdminAsync(CustomWebApplicationFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (!await roleManager.RoleExistsAsync("Admin"))
        {
            await roleManager.CreateAsync(new IdentityRole("Admin"));
        }

        var email = $"timeline-admin-{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = email,
            Email = email,
            Name = "Timeline Admin",
            ActiveUser = true,
            EmailConfirmed = true,
            ImageUser = string.Empty
        };

        var created = await userManager.CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(x => x.Description)));
        Assert.True((await userManager.AddToRoleAsync(user, "Admin")).Succeeded);
        return email;
    }

    private static async Task SeedTimelineAsync(CustomWebApplicationFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();

        var subscriber = new Subscriber
        {
            Id = Guid.NewGuid(),
            FirstName = "Timeline",
            LastName = "Member",
            NationalId = "1234567890",
            MobileNumber = "12345678",
            Email = $"timeline-member-{Guid.NewGuid():N}@test.local",
            DateOfBirth = new DateTime(1990, 1, 1),
            AreaId = Guid.NewGuid(),
            GovernorateId = Guid.NewGuid()
        };

        var payment = new PaymentIntent
        {
            Id = Guid.NewGuid(),
            SubscriberId = subscriber.Id,
            Amount = 12.5m,
            Currency = "USD",
            Status = "Succeeded",
            CreatedOn = DateTime.UtcNow.AddHours(-1)
        };
        var renewal = new Subscription
        {
            Id = Guid.NewGuid(),
            SubscriberId = subscriber.Id,
            StartDate = DateTime.UtcNow.AddHours(-1),
            EndDate = DateTime.UtcNow.AddDays(29),
            CreatedOn = DateTime.UtcNow.AddHours(-1),
            RenewalPaymentIntentId = payment.Id
        };
        var fine = new Rental
        {
            Id = Guid.NewGuid(),
            SubscriberId = subscriber.Id,
            StartDate = DateTime.UtcNow.AddDays(-10),
            TotalFine = 7m,
            FineAppliedOn = DateTime.UtcNow.AddHours(-2)
        };

        context.AddRange(subscriber, payment, renewal, fine);
        await context.SaveChangesAsync();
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
