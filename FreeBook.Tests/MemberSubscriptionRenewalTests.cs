using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Domin.Entity;
using FreeBook.Jobs;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FreeBook.Tests;

/// <summary>
/// Covers the self-service renewal flow end to end: reachability, the write itself
/// (subscription history + payment intent), the flash round trip and the localized
/// confirmation email captured by <see cref="FakeEmailService"/>.
/// </summary>
public class MemberSubscriptionRenewalTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string Password = "Admin@12345";
    private const int RenewalPeriodDays = 30;

    private readonly CustomWebApplicationFactory _factory;

    public MemberSubscriptionRenewalTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task ProcessEmailOutboxAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var job = scope.ServiceProvider.GetRequiredService<EmailDispatchJob>();
        await job.ProcessPendingAsync();
    }

    [Fact]
    public async Task MemberNavigation_LinksToSubscriptionsPage()
    {
        var seed = await SeedMemberAsync();
        var client = await LoginAsync(seed.Email);

        var page = await client.GetStringAsync("/Member/Orders?culture=en");

        Assert.Contains("href=\"/Member/Subscriptions\"", page);
        Assert.Contains("My Subscriptions", page);
    }

    [Fact]
    public async Task SubscriptionsPage_ListsHistoryAndRenewAction()
    {
        var seed = await SeedMemberAsync();
        var client = await LoginAsync(seed.Email);

        var page = WebUtility.HtmlDecode(await client.GetStringAsync("/Member/Subscriptions?culture=en"));

        Assert.Contains("id=\"tableMemberSubscriptions\"", page);
        Assert.Contains("action=\"/Member/RenewSubscription\"", page);
        Assert.Contains("data-confirm-title=\"Renew Subscription\"", page);
        Assert.Contains("sweetalert2.all.min.js", page);
        Assert.Contains("data-confirm-accept=\"Confirm\"", page);
        Assert.Contains("data-confirm-cancel=\"Cancel\"", page);
        Assert.DoesNotContain("id=\"confirmActionModal\"", page);
        Assert.Contains(
            $"data-confirm=\"Renew your subscription now for {RenewalPeriodDays} day(s)?",
            WebUtility.HtmlDecode(page));
        Assert.Contains(
            $"Renewing extends your latest subscription immediately for {RenewalPeriodDays} day(s)",
            WebUtility.HtmlDecode(page));
        Assert.Contains(seed.SubscriptionStartDate.ToString("yyyy-MM-dd"), page);
        Assert.Contains(seed.SubscriptionEndDate.ToString("yyyy-MM-dd"), page);
    }

    [Fact]
    public async Task RenewSubscription_AppendsPeriodAndCreatesPaymentIntent()
    {
        var seed = await SeedMemberAsync();
        var client = await LoginAsync(seed.Email);
        var page = await client.GetStringAsync("/Member/Subscriptions?culture=en");
        var emailsBefore = _factory.EmailService.Messages.Count;

        var response = await client.PostAsync(
            "/Member/RenewSubscription?culture=en",
            BuildForm(Array.Empty<(string, string)>(), ExtractToken(page)));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var afterRenew = await client.GetStringAsync("/Member/Subscriptions?culture=en");
        Assert.Contains(
            $"Subscription renewed successfully for {RenewalPeriodDays} day(s)",
            WebUtility.HtmlDecode(afterRenew));

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();

        var subscriptions = await context.Subscriptions
            .Where(x => x.SubscriberId == seed.SubscriberId)
            .OrderBy(x => x.StartDate)
            .ToListAsync();
        Assert.Equal(2, subscriptions.Count);

        var renewed = subscriptions[^1];
        Assert.Equal(seed.SubscriptionEndDate, renewed.StartDate);
        Assert.Equal(seed.SubscriptionEndDate.AddDays(RenewalPeriodDays), renewed.EndDate);
        Assert.NotNull(renewed.RenewalPaymentIntentId);

        var paymentIntents = await context.PaymentIntents
            .Where(x => x.SubscriberId == seed.SubscriberId)
            .ToListAsync();
        var paymentIntent = Assert.Single(paymentIntents);
        Assert.Equal("Manual", paymentIntent.Provider);
        Assert.Equal("Succeeded", paymentIntent.Status);
        Assert.Equal(renewed.RenewalPaymentIntentId, paymentIntent.Id);

        var subscriber = await context.Subscribers.SingleAsync(x => x.Id == seed.SubscriberId);
        Assert.NotNull(subscriber.LastRenewalOn);

        // Process the email outbox so the confirmation email is sent and captured by FakeEmailService
        await ProcessEmailOutboxAsync();

        var sent = _factory.EmailService.Messages
            .Skip(emailsBefore)
            .Single(x => x.To == seed.SubscriberEmail);
        Assert.Equal("Your Bookify subscription has been renewed", sent.Subject);
        Assert.Contains(seed.SubscriptionEndDate.AddDays(RenewalPeriodDays).ToString("yyyy-MM-dd"), sent.HtmlBody);
    }

    [Fact]
    public async Task RenewSubscription_IsLocalizedInArabic()
    {
        var seed = await SeedMemberAsync();
        var client = await LoginAsync(seed.Email);
        var page = await client.GetStringAsync("/Member/Subscriptions?culture=ar");
        var emailsBefore = _factory.EmailService.Messages.Count;

        var response = await client.PostAsync(
            "/Member/RenewSubscription?culture=ar",
            BuildForm(Array.Empty<(string, string)>(), ExtractToken(page)));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var afterRenew = WebUtility.HtmlDecode(
            await client.GetStringAsync("/Member/Subscriptions?culture=ar"));
        Assert.Contains("تم تجديد الاشتراك بنجاح", afterRenew);

        // Process the email outbox so the confirmation email is sent and captured by FakeEmailService
        await ProcessEmailOutboxAsync();

        var sent = _factory.EmailService.Messages
            .Skip(emailsBefore)
            .Single(x => x.To == seed.SubscriberEmail);
        Assert.Equal("تم تجديد اشتراكك في Bookify", sent.Subject);
    }

    [Fact]
    public async Task RenewSubscription_WithoutAntiforgeryToken_IsRejected()
    {
        var seed = await SeedMemberAsync();
        var client = await LoginAsync(seed.Email);

        var response = await client.PostAsync(
            "/Member/RenewSubscription?culture=en",
            new FormUrlEncodedContent(new Dictionary<string, string>()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
        Assert.Equal(1, await context.Subscriptions.CountAsync(x => x.SubscriberId == seed.SubscriberId));
    }

    [Fact]
    public async Task UnlinkedMember_CannotReachOrUseSubscriptions()
    {
        var seed = await SeedMemberAsync(linked: false);
        var client = await LoginAsync(seed.Email);

        var pageResponse = await client.GetAsync("/Member/Subscriptions?culture=en");
        Assert.Equal(HttpStatusCode.Redirect, pageResponse.StatusCode);
        Assert.Contains("/Member/Orders", pageResponse.Headers.Location!.ToString());

        var orders = await client.GetStringAsync("/Member/Orders?culture=en");
        Assert.Contains(
            "Your account is not linked to a library membership with an active subscription",
            WebUtility.HtmlDecode(orders));

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
        var subscriptionsBefore = await context.Subscriptions
            .CountAsync(x => x.SubscriberId == seed.SubscriberId);

        var renewResponse = await client.PostAsync(
            "/Member/RenewSubscription?culture=en",
            BuildForm(Array.Empty<(string, string)>(), ExtractToken(orders)));
        Assert.Equal(HttpStatusCode.Redirect, renewResponse.StatusCode);

        Assert.Equal(
            subscriptionsBefore,
            await context.Subscriptions.CountAsync(x => x.SubscriberId == seed.SubscriberId));
        Assert.Equal(0, await context.PaymentIntents.CountAsync(x => x.SubscriberId == seed.SubscriberId));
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

    private async Task<RenewalSeed> SeedMemberAsync(bool linked = true)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var email = $"member-renewal-{suffix}@test.local";
        var userId = $"member-renewal-{suffix}";
        var subscriberEmail = $"subscriber-renewal-{suffix}@test.local";
        var now = DateTime.UtcNow;
        var subscriptionStart = now.AddDays(-1);
        var subscriptionEnd = now.AddDays(9);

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
            Name = $"Renewal {suffix}",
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
            new Governorate { Id = governorateId, Name = $"Renewal Gov {suffix}" },
            new Area { Id = areaId, Name = $"Renewal Area {suffix}", GovernorateId = governorateId },
            new Subscriber
            {
                Id = subscriberId,
                FirstName = "Renewal",
                LastName = suffix,
                DateOfBirth = now.AddYears(-30),
                NationalId = $"34{suffix}",
                MobileNumber = $"011{suffix}",
                Email = subscriberEmail,
                GovernorateId = governorateId,
                AreaId = areaId,
                ApplicationUserId = linked ? userId : null
            },
            new Subscription
            {
                Id = Guid.NewGuid(),
                SubscriberId = subscriberId,
                StartDate = subscriptionStart,
                EndDate = subscriptionEnd
            });
        await context.SaveChangesAsync();

        return new RenewalSeed(email, userId, subscriberId, subscriberEmail, subscriptionStart, subscriptionEnd);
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

    private sealed record RenewalSeed(
        string Email,
        string UserId,
        Guid SubscriberId,
        string SubscriberEmail,
        DateTime SubscriptionStartDate,
        DateTime SubscriptionEndDate);
}
