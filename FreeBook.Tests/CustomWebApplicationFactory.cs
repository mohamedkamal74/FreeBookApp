using System.Threading.RateLimiting;
using FreeBook.Jobs;
using FreeBook.Services;
using FreeBook.Services.Application;
using Infrastructure.Common.Interfaces;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Infrastructure.IRepository.ServiceRepository;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace FreeBook.Tests;

public sealed class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseName = $"FreeBookTests_{Guid.NewGuid():N}";

    public FakeEmailService EmailService { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        // Tests must not depend on a SQL Server instance: CI runs on Linux where
        // LocalDB does not exist, and Hangfire's SQL storage is initialized on startup.
        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Hangfire:Enabled"] = "false",
                ["Startup:MigrateOnStartup"] = "false",
                ["Startup:SeedAdmin"] = "false",
                ["Authentication:Google:ClientId"] = "test-client-id",
                ["Authentication:Google:ClientSecret"] = "test-client-secret"
            }));
        builder.UseSetting("Hangfire:Enabled", "false");
        builder.UseSetting("Startup:MigrateOnStartup", "false");
        builder.UseSetting("Startup:SeedAdmin", "false");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<FreeBookDbContext>>();
            services.RemoveAll<DbContextOptions<FreeBookDbContext>>();
            services.RemoveAll<FreeBookDbContext>();
            services.AddDbContext<FreeBookDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName));
            services.RemoveAll<IEmailService>();
            services.AddSingleton<IEmailService>(EmailService);

            // Register new notification services for tests - remove existing first to avoid duplicates
            services.RemoveAll<IMemberNotificationRepository>();
            services.RemoveAll<IEmailOutboxRepository>();
            services.RemoveAll<IMemberNotificationService>();
            services.RemoveAll<MemberNotificationInboxService>();
            services.AddScoped<IMemberNotificationRepository, ServicesMemberNotification>();
            services.AddScoped<IEmailOutboxRepository, ServicesEmailOutbox>();
            services.AddScoped<IMemberNotificationService, MemberNotificationService>();
            services.AddScoped<MemberNotificationInboxService>();

            // Add other repositories needed by background jobs and admin services
            services.RemoveAll<INotificationRepository>();
            services.RemoveAll<IOverdueNotificationRepository>();
            services.RemoveAll<ISubscriptionExpiryNotificationRepository>();
            services.AddScoped<INotificationRepository, ServicesNotification>();
            services.AddScoped<IOverdueNotificationRepository, ServicesOverdueNotification>();
            services.AddScoped<ISubscriptionExpiryNotificationRepository, ServicesSubscriptionExpiryNotification>();

            // Add background services that depend on the new notification system
            // Note: These are already registered in Program.cs; we re-register to ensure test isolation
            services.RemoveAll<SubscriptionRenewalService>();
            services.RemoveAll<OverdueNotificationService>();
            services.RemoveAll<SubscriptionExpiryNotificationService>();
            services.AddScoped<SubscriptionRenewalService>();
            services.AddScoped<OverdueNotificationService>();
            services.AddScoped<SubscriptionExpiryNotificationService>();

            // Re-add EmailDispatchJob for tests that need to process the outbox
            services.RemoveAll<FreeBook.Jobs.EmailDispatchJob>();
            services.AddScoped<FreeBook.Jobs.EmailDispatchJob>();

            // Remove background jobs that have complex dependencies not needed for tests
            services.RemoveAll<FreeBook.Jobs.FineCalculationJob>();
            services.RemoveAll<FreeBook.Jobs.CleanupJob>();

            // Program registers the real Google handler because the test host sets
            // Authentication:Google credentials. Point the existing scheme at the
            // fake handler instead of registering a duplicate "Google" scheme.
            services.AddOptions<AuthenticationOptions>().PostConfigure(options =>
            {
                var existing = options.Schemes
                    .FirstOrDefault(scheme => scheme.Name == FakeGoogleAuthHandler.SchemeName);
                if (existing is null)
                {
                    options.AddScheme(FakeGoogleAuthHandler.SchemeName, builder =>
                        builder.HandlerType = typeof(FakeGoogleAuthHandler));
                }
                else
                {
                    existing.HandlerType = typeof(FakeGoogleAuthHandler);
                }
            });

            // All tests share one TestServer, so the production 5/minute policies
            // would reject later tests. Keep the middleware active but give the
            // test host policies that cannot be exhausted.
            services.RemoveAll<IConfigureOptions<RateLimiterOptions>>();
            services.Configure<RateLimiterOptions>(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                void AddTestPolicy(string name) => options.AddFixedWindowLimiter(name, limiter =>
                {
                    limiter.PermitLimit = 1000;
                    limiter.Window = TimeSpan.FromMinutes(1);
                    limiter.QueueLimit = 0;
                    limiter.AutoReplenishment = true;
                });

                AddTestPolicy("login");
                AddTestPolicy("register");
                AddTestPolicy("forgot-password");
                AddTestPolicy("reset-password");
            });
        });
    }
}
