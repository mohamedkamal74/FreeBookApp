using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Data;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FreeBook.Tests;

/// <summary>
/// End-to-end coverage for the self-service membership application, admin review,
/// profile editing, and the role gating that keeps admin-only accounts out of the
/// member portal.
/// </summary>
public class MembershipRequestTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string Password = "Membership@12345";
    private const string AdminEmail = "membership-admin@test.local";
    private const string AdminPassword = "Admin@12345";

    private static readonly byte[] PngBytes = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    private readonly CustomWebApplicationFactory _factory;

    public MembershipRequestTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Member_CanSubmitMembershipRequest_AndDuplicatePendingIsBlocked()
    {
        var seed = await SeedAsync();
        var client = await LoginAsync(seed.Email);

        var page = await client.GetStringAsync("/Member/Membership?culture=en");
        Assert.Contains("name=\"Request.FirstName\"", page);
        Assert.Contains("name=\"Request.GovernorateId\"", page);
        Assert.Contains($"data-governorate=\"{seed.GovernorateId}\"", page);

        var response = await client.PostAsync(
            "/Member/Membership?culture=en",
            BuildMembershipForm(
                ExtractToken(page),
                seed.GovernorateId,
                seed.AreaId,
                email: "attacker@example.com"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
            var request = await context.MembershipRequests
                .SingleAsync(x => x.ApplicationUserId == seed.UserId);
            Assert.Equal(MembershipRequestStatus.Pending, request.Status);
            Assert.Equal("Membership", request.FirstName);
            Assert.Equal("Tester", request.LastName);
            Assert.Equal("01234567", request.MobileNumber);
            Assert.True(request.HasWhatsApp);
            Assert.Equal(seed.Email, request.Email);
            Assert.Equal(seed.GovernorateId, request.GovernorateId);
            Assert.Equal(seed.AreaId, request.AreaId);
            Assert.Equal("Membership address", request.Address);
        }

        var pendingPage = WebUtility.HtmlDecode(
            await client.GetStringAsync("/Member/Membership?culture=en"));
        Assert.Contains("Your membership request is under review.", pendingPage);
        Assert.DoesNotContain("name=\"Request.FirstName\"", pendingPage);

        var home = await client.GetStringAsync("/?culture=en");
        var pendingMenuLink = Regex.Match(home, "<a[^>]*href=\"/Member/Membership\"[^>]*>");
        Assert.True(pendingMenuLink.Success, "Pending menu link was not rendered");
        Assert.DoesNotContain("is-disabled", pendingMenuLink.Value);

        var duplicate = await client.PostAsync(
            "/Member/Membership?culture=en",
            BuildMembershipForm(ExtractToken(await client.GetStringAsync("/Member/Membership?culture=en")),
                seed.GovernorateId, seed.AreaId));

        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Contains(
            "You already have a pending membership request.",
            WebUtility.HtmlDecode(await duplicate.Content.ReadAsStringAsync()));

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
            Assert.Equal(
                1,
                await context.MembershipRequests.CountAsync(x => x.ApplicationUserId == seed.UserId));
        }
    }

    [Fact]
    public async Task MembershipSubmit_WithInvalidField_ShowsValidationErrorAndCreatesNothing()
    {
        var seed = await SeedAsync();
        var client = await LoginAsync(seed.Email);
        var page = await client.GetStringAsync("/Member/Membership?culture=en");

        var response = await client.PostAsync(
            "/Member/Membership?culture=en",
            BuildMembershipForm(
                ExtractToken(page),
                seed.GovernorateId,
                seed.AreaId,
                mobile: "not-a-number"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("field-validation-error", html);
        Assert.Contains("value=\"Membership\"", html);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
        Assert.False(
            await context.MembershipRequests.AnyAsync(x => x.ApplicationUserId == seed.UserId));
    }

    [Fact]
    public async Task MembershipSubmit_WithFutureBirthDate_ShowsValidationErrorAndCreatesNothing()
    {
        var seed = await SeedAsync();
        var client = await LoginAsync(seed.Email);
        var page = await client.GetStringAsync("/Member/Membership?culture=en");
        var futureDate = DateTime.UtcNow.Date.AddYears(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var response = await client.PostAsync(
            "/Member/Membership?culture=en",
            BuildMembershipForm(
                ExtractToken(page),
                seed.GovernorateId,
                seed.AreaId,
                dateOfBirth: futureDate));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("field-validation-error", html);
        Assert.Contains("Date of birth must be a valid date not in the future", html);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
        Assert.False(
            await context.MembershipRequests.AnyAsync(x => x.ApplicationUserId == seed.UserId));
    }

    [Fact]
    public async Task AdminApproval_CreatesSubscriberAndSubscription_AndUnlocksOrdering()
    {
        var seed = await SeedAsync();
        var client = await LoginAsync(seed.Email);
        var page = await client.GetStringAsync("/Member/Membership?culture=en");
        var submitted = await client.PostAsync(
            "/Member/Membership?culture=en",
            BuildMembershipForm(ExtractToken(page), seed.GovernorateId, seed.AreaId));
        Assert.Equal(HttpStatusCode.Redirect, submitted.StatusCode);
        var requestId = await FindLatestRequestIdAsync(seed.UserId);

        await EnsureAdminAsync();
        var admin = await LoginAsync(AdminEmail, AdminPassword);
        var adminPage = await admin.GetStringAsync("/Admin/MembershipRequests/MembershipRequests?culture=en");
        Assert.Contains("Membership Tester", adminPage);
        Assert.Contains(seed.Email, adminPage);

        var startDate = DateTime.UtcNow.Date;
        var endDate = startDate.AddDays(30);
        var approve = await admin.PostAsync(
            "/Admin/MembershipRequests/Approve?culture=en",
            BuildForm(new[]
            {
                ("requestId", requestId.ToString()),
                ("StartDate", startDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                ("EndDate", endDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            }, ExtractToken(adminPage)));

        Assert.Equal(HttpStatusCode.Redirect, approve.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
            var request = await context.MembershipRequests.SingleAsync(x => x.Id == requestId);
            Assert.Equal(MembershipRequestStatus.Approved, request.Status);
            Assert.NotNull(request.ReviewedOn);
            Assert.NotNull(request.ReviewedByUserId);

            var subscriber = await context.Subscribers.SingleAsync(x => x.ApplicationUserId == seed.UserId);
            Assert.Equal("Membership", subscriber.FirstName);
            Assert.Equal("Tester", subscriber.LastName);
            var subscription = await context.Subscriptions.SingleAsync(x => x.SubscriberId == subscriber.Id);
            Assert.Equal(startDate, subscription.StartDate);
            Assert.True(subscription.EndDate > startDate.AddDays(29));
        }

        var approvedQueue = WebUtility.HtmlDecode(await admin.GetStringAsync(
            "/Admin/MembershipRequests/MembershipRequests?culture=en&status=Approved"));
        Assert.Contains(seed.Email, approvedQueue);
        Assert.Contains("aria-current=\"page\"", approvedQueue);

        var pendingQueue = WebUtility.HtmlDecode(await admin.GetStringAsync(
            "/Admin/MembershipRequests/MembershipRequests?culture=en&status=Pending"));
        Assert.DoesNotContain(seed.Email, pendingQueue);

        var ordersPage = await client.GetStringAsync("/Member/Orders?culture=en");
        Assert.Contains(seed.BookTitle, ordersPage);
        var orderButton = Regex.Match(
            ordersPage,
            $"<button[^>]*id=\"orderBook_{seed.BookId}\"[^>]*>");
        Assert.True(orderButton.Success, "Order button was not rendered");
        Assert.DoesNotContain("disabled", orderButton.Value);
        Assert.DoesNotContain("aria-disabled", orderButton.Value);

        var order = await client.PostAsync(
            "/Member/RequestBook?culture=en",
            BuildForm(new[] { ("BookId", seed.BookId.ToString()) }, ExtractToken(ordersPage)));
        Assert.Equal(HttpStatusCode.Redirect, order.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
            var subscriberId = await context.Subscribers
                .Where(x => x.ApplicationUserId == seed.UserId)
                .Select(x => x.Id)
                .SingleAsync();
            Assert.True(
                await context.RentalRequests.AnyAsync(x =>
                    x.SubscriberId == subscriberId && x.BookId == seed.BookId));
        }
    }

    [Fact]
    public async Task AdminRejection_ShowsReason_AndAllowsReapply()
    {
        var seed = await SeedAsync();
        var client = await LoginAsync(seed.Email);
        var page = await client.GetStringAsync("/Member/Membership?culture=en");
        var submitted = await client.PostAsync(
            "/Member/Membership?culture=en",
            BuildMembershipForm(ExtractToken(page), seed.GovernorateId, seed.AreaId));
        Assert.Equal(HttpStatusCode.Redirect, submitted.StatusCode);
        var requestId = await FindLatestRequestIdAsync(seed.UserId);

        await EnsureAdminAsync();
        var admin = await LoginAsync(AdminEmail, AdminPassword);
        var adminPage = await admin.GetStringAsync("/Admin/MembershipRequests/MembershipRequests?culture=en");
        var reject = await admin.PostAsync(
            "/Admin/MembershipRequests/Reject?culture=en",
            BuildForm(new[]
            {
                ("requestId", requestId.ToString()),
                ("Reason", "Incomplete documents")
            }, ExtractToken(adminPage)));
        Assert.Equal(HttpStatusCode.Redirect, reject.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
            var request = await context.MembershipRequests.SingleAsync(x => x.Id == requestId);
            Assert.Equal(MembershipRequestStatus.Rejected, request.Status);
            Assert.Equal("Incomplete documents", request.RejectionReason);
            Assert.NotNull(request.ReviewedByUserId);
        }

        var rejectedPage = WebUtility.HtmlDecode(
            await client.GetStringAsync("/Member/Membership?culture=en"));
        Assert.Contains("Your membership request was rejected.", rejectedPage);
        Assert.Contains("Incomplete documents", rejectedPage);
        Assert.Contains("name=\"Request.FirstName\"", rejectedPage);

        var rejectedQueue = WebUtility.HtmlDecode(await admin.GetStringAsync(
            "/Admin/MembershipRequests/MembershipRequests?culture=en&status=Rejected"));
        Assert.Contains(seed.Email, rejectedQueue);
        Assert.Contains("Incomplete documents", rejectedQueue);

        var ordersRejected = WebUtility.HtmlDecode(
            await client.GetStringAsync("/Member/Orders?culture=en"));
        Assert.Contains("Your membership request was rejected.", ordersRejected);
        Assert.Contains("Incomplete documents", ordersRejected);
        Assert.Contains("/Member/Membership", ordersRejected);

        var reapply = await client.PostAsync(
            "/Member/Membership?culture=en",
            BuildMembershipForm(
                ExtractToken(rejectedPage),
                seed.GovernorateId,
                seed.AreaId,
                firstName: "Reapplied",
                lastName: "Member"));

        Assert.Equal(HttpStatusCode.Redirect, reapply.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
            var requests = await context.MembershipRequests
                .Where(x => x.ApplicationUserId == seed.UserId)
                .ToListAsync();
            Assert.Equal(2, requests.Count);
            Assert.Contains(requests, x => x.Status == MembershipRequestStatus.Rejected);
            var latest = requests
                .OrderByDescending(x => x.CreatedOn)
                .ThenByDescending(x => x.Id)
                .First();
            Assert.Equal(MembershipRequestStatus.Pending, latest.Status);
            Assert.Equal("Reapplied", latest.FirstName);
        }
    }

    [Fact]
    public async Task Profile_UpdatesNameAndAvatar_WhileKeepingEmailAndRolesReadOnly()
    {
        var seed = await SeedAsync();
        var client = await LoginAsync(seed.Email);
        var page = await client.GetStringAsync("/Account/Profile?culture=en");
        Assert.Contains("You have not requested membership yet.", page);
        Assert.Contains("/Admin/Accounts/ChangePassword", page);

        var token = ExtractToken(page);
        HttpResponseMessage response;
        using (var content = new MultipartFormDataContent
        {
            { new StringContent(token), "__RequestVerificationToken" },
            { new StringContent("Updated Profile Name"), "Name" },
            { new StringContent("attacker@example.com"), "Email" }
        })
        {
            var image = new ByteArrayContent(PngBytes);
            image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            content.Add(image, "imageFile", "avatar.png");
            response = await client.PostAsync("/Account/Profile?culture=en", content);
        }

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        string? storedImage = null;
        try
        {
            using (var scope = _factory.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var user = await context.Users.SingleAsync(x => x.Id == seed.UserId);
                Assert.Equal("Updated Profile Name", user.Name);
                Assert.Equal(seed.Email, user.Email);
                Assert.True(user.ActiveUser);
                Assert.False(string.IsNullOrWhiteSpace(user.ImageUser));
                Assert.EndsWith(".png", user.ImageUser);
                storedImage = user.ImageUser;
                Assert.True(File.Exists(GetImagePath(storedImage!)));

                var roles = await userManager.GetRolesAsync(user);
                Assert.Single(roles);
                Assert.Equal("User", roles[0]);
            }

            var updated = WebUtility.HtmlDecode(
                await client.GetStringAsync("/Account/Profile?culture=en"));
            Assert.Contains("Updated Profile Name", updated);
            Assert.Contains("Profile updated.", updated);
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(storedImage))
            {
                var path = GetImagePath(storedImage!);
                if (File.Exists(path))
                    File.Delete(path);
            }
        }
    }

    [Fact]
    public async Task AdminOnlyAccount_DoesNotSeeMemberMembershipActions()
    {
        await EnsureAdminAsync();
        var admin = await LoginAsync(AdminEmail, AdminPassword);

        var home = WebUtility.HtmlDecode(await admin.GetStringAsync("/?culture=en"));
        Assert.DoesNotContain("/Member/Membership", home);
        Assert.DoesNotContain("Request Membership", home);

        var profile = await admin.GetStringAsync("/Account/Profile?culture=en");
        Assert.Contains("Profile", profile);
        Assert.DoesNotContain("/Member/Membership", profile);
        Assert.DoesNotContain("You have not requested membership yet.", profile);

        var anonymous = CreateClient();
        var memberResponse = await anonymous.GetAsync("/Member/Membership?culture=en");
        Assert.Equal(HttpStatusCode.Redirect, memberResponse.StatusCode);
        Assert.Contains("/Admin/Accounts/Login", memberResponse.Headers.Location!.ToString());
    }

    [Fact]
    public async Task MembershipSubmit_WithAreaFromAnotherGovernorate_ShowsErrorAndCreatesNothing()
    {
        var seed = await SeedAsync();
        var otherGovernorateId = Guid.NewGuid();
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
            context.Governorates.Add(new Governorate
            {
                Id = otherGovernorateId,
                Name = $"Other Gov {Guid.NewGuid():N}"
            });
            await context.SaveChangesAsync();
        }

        var client = await LoginAsync(seed.Email);
        var page = await client.GetStringAsync("/Member/Membership?culture=en");
        var response = await client.PostAsync(
            "/Member/Membership?culture=en",
            BuildMembershipForm(ExtractToken(page), otherGovernorateId, seed.AreaId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("Please select a valid governorate and an area that belongs to it.", html);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyContext = verifyScope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
        Assert.False(await verifyContext.MembershipRequests.AnyAsync(x => x.ApplicationUserId == seed.UserId));
    }

    [Fact]
    public async Task AdminApproval_OfMalformedLegacyRequest_ReturnsClearErrorAndCreatesNothing()
    {
        var seed = await SeedAsync();
        var requestId = Guid.NewGuid();
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
            context.MembershipRequests.Add(new MembershipRequest
            {
                Id = requestId,
                ApplicationUserId = seed.UserId,
                FirstName = string.Empty,
                LastName = string.Empty,
                DateOfBirth = DateTime.UtcNow.Date.AddYears(-20),
                NationalId = string.Empty,
                MobileNumber = string.Empty,
                Email = "legacy@invalid",
                AreaId = Guid.Empty,
                GovernorateId = Guid.Empty,
                CreatedOn = DateTime.UtcNow,
                Status = MembershipRequestStatus.Pending
            });
            await context.SaveChangesAsync();
        }

        var approve = await ApproveRequestAsync(requestId);
        Assert.Equal(HttpStatusCode.Redirect, approve.response.StatusCode);
        var queue = WebUtility.HtmlDecode(
            await approve.admin.GetStringAsync("/Admin/MembershipRequests/MembershipRequests?culture=en"));
        Assert.Contains(
            "The membership request data is incomplete or invalid. Reject the request and ask the member to submit a new one.",
            queue);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyContext = verifyScope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
        var stored = await verifyContext.MembershipRequests.SingleAsync(x => x.Id == requestId);
        Assert.Equal(MembershipRequestStatus.Pending, stored.Status);
        Assert.Null(stored.ReviewedOn);
        Assert.False(await verifyContext.Subscribers.AnyAsync(x => x.ApplicationUserId == seed.UserId));
    }

    [Fact]
    public async Task AdminApproval_OfRequestWithMismatchedArea_ReturnsClearErrorAndCreatesNothing()
    {
        var seed = await SeedAsync();
        var otherGovernorateId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
            context.Governorates.Add(new Governorate
            {
                Id = otherGovernorateId,
                Name = $"Mismatch Gov {Guid.NewGuid():N}"
            });
            context.MembershipRequests.Add(new MembershipRequest
            {
                Id = requestId,
                ApplicationUserId = seed.UserId,
                FirstName = "Legacy",
                LastName = "Applicant",
                DateOfBirth = DateTime.UtcNow.Date.AddYears(-20),
                NationalId = "1234567890",
                MobileNumber = "01234567",
                Email = seed.Email,
                AreaId = seed.AreaId,
                GovernorateId = otherGovernorateId,
                CreatedOn = DateTime.UtcNow,
                Status = MembershipRequestStatus.Pending
            });
            await context.SaveChangesAsync();
        }

        var approve = await ApproveRequestAsync(requestId);
        Assert.Equal(HttpStatusCode.Redirect, approve.response.StatusCode);
        var queue = WebUtility.HtmlDecode(
            await approve.admin.GetStringAsync("/Admin/MembershipRequests/MembershipRequests?culture=en"));
        Assert.Contains(
            "The membership request data is incomplete or invalid. Reject the request and ask the member to submit a new one.",
            queue);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyContext = verifyScope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
        var stored = await verifyContext.MembershipRequests.SingleAsync(x => x.Id == requestId);
        Assert.Equal(MembershipRequestStatus.Pending, stored.Status);
        Assert.False(await verifyContext.Subscribers.AnyAsync(x => x.ApplicationUserId == seed.UserId));
    }

    private async Task<(HttpClient admin, HttpResponseMessage response)> ApproveRequestAsync(Guid requestId)
    {
        await EnsureAdminAsync();
        var admin = await LoginAsync(AdminEmail, AdminPassword);
        var adminPage = await admin.GetStringAsync("/Admin/MembershipRequests/MembershipRequests?culture=en");
        var startDate = DateTime.UtcNow.Date;
        var response = await admin.PostAsync(
            "/Admin/MembershipRequests/Approve?culture=en",
            BuildForm(new[]
            {
                ("requestId", requestId.ToString()),
                ("StartDate", startDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                ("EndDate", startDate.AddDays(30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            }, ExtractToken(adminPage)));
        return (admin, response);
    }

    private HttpClient CreateClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false
    });

    private async Task<HttpClient> LoginAsync(string email, string password = Password)
    {
        var client = CreateClient();
        var token = ExtractToken(await client.GetStringAsync("/Admin?culture=en"));
        var response = await client.PostAsync("/Admin/Accounts/Login?culture=en", BuildForm(new[]
        {
            ("Email", email),
            ("Password", password),
            ("RememberMe", "false")
        }, token));
        Assert.True(
            response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.OK,
            $"Unexpected login status: {response.StatusCode}");
        return client;
    }

    private async Task EnsureAdminAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (!await roleManager.RoleExistsAsync("Admin"))
            Assert.True((await roleManager.CreateAsync(new IdentityRole("Admin"))).Succeeded);
        if (!await roleManager.RoleExistsAsync("User"))
            Assert.True((await roleManager.CreateAsync(new IdentityRole("User"))).Succeeded);

        if (await userManager.FindByEmailAsync(AdminEmail) is null)
        {
            var admin = new ApplicationUser
            {
                Id = $"membership-admin-{Guid.NewGuid():N}",
                UserName = AdminEmail,
                Email = AdminEmail,
                Name = "Membership Admin",
                ActiveUser = true,
                EmailConfirmed = true,
                ImageUser = string.Empty
            };
            Assert.True((await userManager.CreateAsync(admin, AdminPassword)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(admin, "Admin")).Succeeded);
        }
    }

    private async Task<MemberSeed> SeedAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var email = $"membership-{suffix}@test.local";
        var userId = $"membership-{suffix}";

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
            Name = "Membership User",
            ActiveUser = true,
            EmailConfirmed = true,
            ImageUser = string.Empty
        };
        Assert.True((await userManager.CreateAsync(user, Password)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, "User")).Succeeded);

        var governorateId = Guid.NewGuid();
        var areaId = Guid.NewGuid();
        var authorId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var copyId = Guid.NewGuid();
        var bookTitle = $"000 Membership Book {suffix}";

        context.AddRange(
            new Governorate { Id = governorateId, Name = $"Membership Gov {suffix}" },
            new Area { Id = areaId, Name = $"Membership Area {suffix}", GovernorateId = governorateId },
            new Author { Id = authorId, Name = $"Membership Author {suffix}" },
            new Category { Id = categoryId, Name = $"Membership Category {suffix}" },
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
            });
        await context.SaveChangesAsync();

        return new MemberSeed(email, userId, governorateId, areaId, bookId, copyId, bookTitle);
    }

    private async Task<Guid> FindLatestRequestIdAsync(string userId)
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FreeBookDbContext>();
        var request = await context.MembershipRequests
            .Where(x => x.ApplicationUserId == userId)
            .OrderByDescending(x => x.CreatedOn)
            .ThenByDescending(x => x.Id)
            .FirstAsync();
        return request.Id;
    }

    private static MultipartFormDataContent BuildMembershipForm(
        string token,
        Guid governorateId,
        Guid areaId,
        string firstName = "Membership",
        string lastName = "Tester",
        string mobile = "01234567",
        string email = "member@test.local",
        string dateOfBirth = "1990-01-01")
    {
        var content = new MultipartFormDataContent
        {
            { new StringContent(token), "__RequestVerificationToken" }
        };
        var fields = new Dictionary<string, string>
        {
            ["Request.FirstName"] = firstName,
            ["Request.LastName"] = lastName,
            ["Request.DateOfBirth"] = dateOfBirth,
            ["Request.NationalId"] = "1234567890",
            ["Request.MobileNumber"] = mobile,
            ["Request.HasWhatsApp"] = "true",
            ["Request.Email"] = email,
            ["Request.GovernorateId"] = governorateId.ToString(),
            ["Request.AreaId"] = areaId.ToString(),
            ["Request.Address"] = "Membership address"
        };
        foreach (var field in fields)
            content.Add(new StringContent(field.Value), field.Key);
        return content;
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

    private static string GetImagePath(string imageName) =>
        Path.Combine("wwwroot", Helper.PathSaveImageUser, imageName);

    private sealed record MemberSeed(
        string Email,
        string UserId,
        Guid GovernorateId,
        Guid AreaId,
        Guid BookId,
        Guid CopyId,
        string BookTitle);
}
