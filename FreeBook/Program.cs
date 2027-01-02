using System.Globalization;
using Domin.Entity;
using FreeBook.Configuration;
using FreeBook.Data;
using FreeBook.Extensions;
using FreeBook.Jobs;
using FreeBook.Middleware;
using FreeBook.Security;
using FreeBook.Services;
using FreeBook.Services.Application;
using Hangfire;
using Infrastructure.Common.Configuration;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Infrastructure.IRepository.ServiceRepository;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(new ConfigurationBuilder()
        .AddJsonFile("appsettings.json")
        .AddJsonFile($"appsettings.{Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production"}.json", true)
        .Build())
    .Enrich.FromLogContext()
    .Enrich.WithCorrelationId()
    .WriteTo.Console()
    .WriteTo.File("logs/log-.txt", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 30)
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);
    builder.Host.UseSerilog();

    // Optional ignored local overrides for Development (for example Google OAuth
    // credentials). Appended last so this file wins over user-secrets and env vars.
    if (builder.Environment.IsDevelopment())
    {
        builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);
    }

    // Add services to the container.
    // NOTE: Do not set ResourcesPath here. The resource class is FreeBook.Resources.ResourceWeb
    // and the files live in Resources/, so the default lookup name already resolves to
    // "FreeBook.Resources.ResourceWeb". Setting ResourcesPath = "Resources" would make the
    // localizer look for "FreeBook.Resources.Resources.ResourceWeb" and fail.
    builder.Services.AddLocalization();

    builder.Services.AddControllersWithViews()
        .AddViewLocalization(LanguageViewLocationExpanderFormat.Suffix)
        .AddDataAnnotationsLocalization();

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
    builder.Services.AddProblemDetails();
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

        // One bucket per client address instead of one shared bucket for the whole
        // application. A single anonymous client can no longer exhaust the login
        // allowance for everybody else.
        options.AddPolicy<string>("login", ClientRateLimitPolicy.PerClient);
        options.AddPolicy<string>("register", ClientRateLimitPolicy.PerClient);
        options.AddPolicy<string>("forgot-password", ClientRateLimitPolicy.PerClient);
        options.AddPolicy<string>("reset-password", ClientRateLimitPolicy.PerClient);
    });
    builder.Services.AddHealthChecks().AddDbContextCheck<FreeBookDbContext>("database");

    builder.Services.AddDbContext<FreeBookDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("BookConnection")));
    builder.Services.AddIdentity<ApplicationUser, IdentityRole>()
        .AddEntityFrameworkStores<FreeBookDbContext>()
        .AddDefaultTokenProviders();

    // Deactivating an account rotates its security stamp. Validating the stamp
    // frequently means an existing cookie stops working shortly after the account
    // is deactivated instead of surviving until the cookie expires.
    builder.Services.Configure<SecurityStampValidatorOptions>(options =>
    {
        options.ValidationInterval = TimeSpan.FromMinutes(2);
    });

    builder.Services.AddScoped<IEmailSender<ApplicationUser>, IdentityEmailSender>();

    var googleAuthSection = builder.Configuration.GetSection("Authentication:Google");
    var googleClientId = googleAuthSection["ClientId"];
    var googleClientSecret = googleAuthSection["ClientSecret"];
    builder.Services.Configure<GoogleAuthSettings>(googleAuthSection);

    if (!string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret))
    {
        builder.Services.AddAuthentication()
            .AddGoogle(GoogleDefaults.AuthenticationScheme, options =>
            {
                options.ClientId = googleClientId!;
                options.ClientSecret = googleClientSecret!;
                options.CallbackPath = "/signin-google";
                options.AccessDeniedPath = "/Admin/Home/Denied";
                options.SignInScheme = IdentityConstants.ExternalScheme;
                options.SaveTokens = true;
            });
    }

    builder.Services.ConfigureApplicationCookie(options =>
    {
        options.LoginPath = "/Admin/Accounts/Login";
        options.AccessDeniedPath = "/Admin/Home/Denied";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = context =>
        {
            if (context.Request.IsAjaxRequest())
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            }

            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            if (context.Request.IsAjaxRequest())
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            }

            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
    });

    builder.Services.AddRazorPages();
    builder.Services.Configure<IdentityOptions>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Password.RequiredUniqueChars = 1;
    });

    builder.Services.AddScoped<IServiceRepository<CategoryDto, CategoryCommand>, ServicesCategory>();
    builder.Services.AddScoped<IServiceRepository<SubCategoryDto, SubCategoryCommand>, ServicesSubCategory>();
    builder.Services.AddScoped<IServiceRepositoryLog<LogCategoryDto>, ServiceLogCategory>();

    builder.Services.AddScoped<IAuthorRepository, ServicesAuthor>();
    builder.Services.AddScoped<IServiceRepository<AuthorDto, AuthorCommand>, ServicesAuthor>();
    builder.Services.AddScoped<IBookRepository, ServicesBook>();
    builder.Services.AddScoped<IServiceRepository<BookDto, BookCommand>, ServicesBook>();
    builder.Services.AddScoped<IBookCopyRepository, ServicesBookCopy>();
    builder.Services.AddScoped<IServiceRepository<BookCopyDto, BookCopyCommand>, ServicesBookCopy>();
    builder.Services.AddScoped<IRentalRepository, ServicesRental>();
    builder.Services.AddScoped<IRentalRequestRepository, ServicesRentalRequest>();
    builder.Services.AddScoped<ISubscriberRepository, ServicesSubscriber>();
    builder.Services.AddScoped<IServiceRepository<SubscriberDto, SubscriberCommand>, ServicesSubscriber>();
    builder.Services.AddScoped<IMembershipRequestRepository, ServicesMembershipRequest>();
    builder.Services.AddScoped<ISubscriptionRepository, ServicesSubscription>();
    builder.Services.AddScoped<IPaymentIntentRepository, ServicesPaymentIntent>();
    builder.Services.AddScoped<IServiceRepository<GovernorateDto, GovernorateCommand>, ServicesGovernorate>();
    builder.Services.AddScoped<IServiceRepository<AreaDto, AreaCommand>, ServicesArea>();
    builder.Services.AddScoped<INotificationRepository, ServicesNotification>();
    builder.Services.AddScoped<IMemberNotificationRepository, ServicesMemberNotification>();
    builder.Services.AddScoped<IEmailOutboxRepository, ServicesEmailOutbox>();
    builder.Services.AddScoped<FreeBook.Services.SubscriptionRenewalService>();
    builder.Services.AddScoped<MemberNotificationService>();
    builder.Services.AddScoped<IMemberNotificationService>(sp => sp.GetRequiredService<MemberNotificationService>());
    builder.Services.AddScoped<FreeBook.Services.Application.MemberNotificationInboxService>();
    builder.Services.AddScoped<FreeBook.Services.Application.RentalAdminService>();
    builder.Services.AddScoped<FreeBook.Services.Application.RentalErrorMessageLocalizer>();
    builder.Services.AddScoped<FreeBook.Services.Application.SubscriptionErrorMessageLocalizer>();
    builder.Services.AddScoped<FreeBook.Services.Application.MemberPortalService>();
    builder.Services.AddScoped<FreeBook.Services.Application.MembershipService>();
    builder.Services.AddScoped<FreeBook.Services.Application.AccountProfileService>();
    builder.Services.AddScoped<FreeBook.Services.Application.SubscriptionAdminService>();
    builder.Services.AddScoped<FreeBook.Services.Application.SubscriberAdminService>();
    builder.Services.AddScoped<FreeBook.Services.Application.MembershipErrorMessageLocalizer>();
    builder.Services.AddScoped<FreeBook.Services.Application.SubscriberErrorMessageLocalizer>();
    builder.Services.AddScoped<FreeBook.Services.Application.BookAdminService>();
    builder.Services.AddScoped<FreeBook.Services.Application.BookCopyAdminService>();
    builder.Services.AddScoped<FreeBook.Services.Application.BookErrorMessageLocalizer>();
    builder.Services.AddScoped<FreeBook.Services.Application.UserImageStorage>();
    builder.Services.AddScoped<FreeBook.Services.Application.UserManagementService>();
    builder.Services.AddScoped<FreeBook.Services.Application.RoleManagementService>();
    builder.Services.AddScoped<FreeBook.Services.Application.AccountAuthService>();
    builder.Services.AddScoped<FreeBook.Services.Application.AccountErrorMessageLocalizer>();
    builder.Services.AddScoped<FreeBook.Services.Application.FlashPresenter>();
    builder.Services.AddScoped<FreeBook.Services.Application.CategoryAdminService>();
    builder.Services.AddScoped<FreeBook.Services.Application.AuthorAdminService>();
    builder.Services.AddScoped<FreeBook.Services.Application.GovernorateAdminService>();
    builder.Services.AddScoped<FreeBook.Services.Application.AreaAdminService>();
    builder.Services.AddScoped<FreeBook.Services.Application.NotificationAdminService>();
    builder.Services.AddScoped<FreeBook.Services.Application.ReportAdminService>();
    builder.Services.AddScoped<FreeBook.Services.Application.ReportPdfService>();
    builder.Services.AddScoped<IAccountQueryService, ServicesAccount>();
    builder.Services.AddScoped<IDashboardRepository, ServicesDashboard>();
    builder.Services.AddScoped<IReportRepository, ServicesReports>();
    builder.Services.AddScoped<IPublicHomeQueryService, ServicesPublicHome>();

    // Core services
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<Infrastructure.Common.Interfaces.IFlashMessageService, FreeBook.Services.FlashMessageService>();
    builder.Services.AddScoped<Infrastructure.Common.Interfaces.IEmailService, Infrastructure.Services.EmailService>();
    builder.Services.AddScoped<Infrastructure.Common.Interfaces.IImageService, Infrastructure.Services.CloudinaryImageService>();
    builder.Services.AddScoped<Infrastructure.Common.Interfaces.ISmsService, Infrastructure.Services.TwilioSmsService>();

    // Mapster configuration
    Infrastructure.IRepository.ServiceRepository.MappingConfig.Register();

    // Background jobs
    builder.Services.AddScoped<FreeBook.Jobs.FineCalculationJob>();
    builder.Services.AddScoped<FreeBook.Jobs.EmailDispatchJob>();
    builder.Services.AddScoped<FreeBook.Jobs.CleanupJob>();

    // Configuration binding
    builder.Services.Configure<SiteContactOptions>(builder.Configuration.GetSection(SiteContactOptions.SectionName));
    builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("Email"));
    builder.Services.Configure<EmailDispatchSettings>(builder.Configuration.GetSection(EmailDispatchSettings.SectionName));
    builder.Services.Configure<CloudinarySettings>(builder.Configuration.GetSection("Cloudinary"));
    builder.Services.Configure<TwilioSettings>(builder.Configuration.GetSection("Twilio"));
    builder.Services.Configure<FineSettings>(builder.Configuration.GetSection("FineConfig"));
    builder.Services.Configure<OverdueNotificationSettings>(builder.Configuration.GetSection(OverdueNotificationSettings.SectionName));
    builder.Services.Configure<SubscriptionExpirySettings>(builder.Configuration.GetSection(SubscriptionExpirySettings.SectionName));
    builder.Services.Configure<SubscriptionSettings>(builder.Configuration.GetSection(SubscriptionSettings.SectionName));

    // Localization configuration
    var localizationSection = builder.Configuration.GetSection("Localization");
    var defaultCulture = localizationSection["DefaultCulture"] ?? "ar";
    var supportedCultures = localizationSection.GetSection("SupportedCultures").Get<string[]>() ?? new[] { "ar", "en" };
    builder.Services.Configure<RequestLocalizationOptions>(options =>
    {
        options.DefaultRequestCulture = new RequestCulture(defaultCulture);
        options.SupportedCultures = supportedCultures.Select(c => new CultureInfo(c)).ToList();
        options.SupportedUICultures = supportedCultures.Select(c => new CultureInfo(c)).ToList();
        options.RequestCultureProviders = new List<IRequestCultureProvider>
        {
        new CookieRequestCultureProvider(),
        new QueryStringRequestCultureProvider(),
        new AcceptLanguageHeaderRequestCultureProvider()
        };
    });

    // Hangfire configuration. Can be disabled with Hangfire:Enabled=false so the host
    // does not need a reachable SQL Server (tests run without LocalDB, e.g. on Linux CI).
    var hangfireEnabled = builder.Configuration.GetValue("Hangfire:Enabled", true);

    if (hangfireEnabled)
    {
        builder.Services.AddHangfire(config =>
            config.UseSqlServerStorage(builder.Configuration.GetConnectionString("BookConnection"),
                new Hangfire.SqlServer.SqlServerStorageOptions
                {
                    CommandBatchMaxTimeout = TimeSpan.FromMinutes(5),
                    SlidingInvisibilityTimeout = TimeSpan.FromMinutes(5),
                    QueuePollInterval = TimeSpan.Zero,
                    UseRecommendedIsolationLevel = true,
                    DisableGlobalLocks = true
                }));

        builder.Services.AddHangfireServer(options =>
        {
            options.ServerName = "Bookify.Server";
            options.WorkerCount = Environment.ProcessorCount;
            options.Queues = new[] { "default", "emails", "notifications", "fines", "reports" };
        });
    }


    var app = builder.Build();

    // Honour X-Forwarded-For/Proto from trusted (loopback by default) reverse
    // proxies so the per-client rate limiter sees the real caller address.
    // Configure ForwardedHeadersOptions.KnownProxies/KnownNetworks when the proxy
    // is remote.
    app.UseForwardedHeaders(new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
    });

    // Apply migrations before Hangfire resolves its SQL storage. The dashboard
    // middleware and recurring-job registration install Hangfire's schema on first
    // use, which fails with SQL 4060 on a fresh database volume if BookDb is missing.
    if (app.Configuration.GetValue<bool>("Startup:MigrateOnStartup")
        || app.Configuration.GetValue<bool>("Startup:SeedAdmin"))
    {
        await DatabaseInitializer.InitializeAsync(app.Services, app.Configuration, app.Logger);
    }

    app.UseMiddleware<SecurityHeadersMiddleware>();

    // Configure the HTTP request pipeline.
    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler();
        // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
        app.UseHsts();
    }
    else
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    if (app.Configuration.GetValue("Https:Redirect", true))
    {
        app.UseHttpsRedirection();
    }
    app.UseStaticFiles();
    app.UseRequestLocalization();
    app.UseRouting();
    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseAuthorization();

    // Hangfire Dashboard
    if (hangfireEnabled)
    {
        var hangfirePath = app.Configuration["Hangfire:DashboardPath"] ?? "/hangfire";
        app.UseHangfireDashboard(hangfirePath, new DashboardOptions
        {
            Authorization = new[] { new HangfireAdminAuthorizationFilter() },
            DashboardTitle = "Bookify Background Jobs",
            StatsPollingInterval = 30000
        });
    }

    app.MapRazorPages();
    app.MapHealthChecks("/health");


    app.UseEndpoints(endpoints =>
                        {
                            endpoints.MapControllerRoute(
                              name: "areas",
                              pattern: "{area:exists}/{controller=Accounts}/{action=Login}/{id?}"
                            );
                        });

    app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}");

    // Schedule recurring jobs
    if (hangfireEnabled)
    {
        using (var scope = app.Services.CreateScope())
        {
            var recurringJobManager = scope.ServiceProvider.GetRequiredService<IRecurringJobManager>();
            var overdueSettings = scope.ServiceProvider.GetRequiredService<IOptions<OverdueNotificationSettings>>().Value;
            var expirySettings = scope.ServiceProvider.GetRequiredService<IOptions<SubscriptionExpirySettings>>().Value;
            var dispatchSettings = scope.ServiceProvider.GetRequiredService<IOptions<EmailDispatchSettings>>().Value;

            var options = new RecurringJobOptions { TimeZone = TimeZoneInfo.Local };
            recurringJobManager.AddOrUpdate<FineCalculationJob>("fines", "daily-fines", x => x.CalculateDailyFinesAsync(), Cron.Daily(2, 0), options);
            recurringJobManager.AddOrUpdate<SubscriptionExpiryNotificationService>("notifications", "expiry-check", x => x.SendExpiryNotificationsAsync(), expirySettings.CronExpression, options);
            recurringJobManager.AddOrUpdate<OverdueNotificationService>("notifications", "overdue-notifications", x => x.SendOverdueNotificationsAsync(), overdueSettings.CronExpression, options);
            recurringJobManager.AddOrUpdate<EmailDispatchJob>("emails", "email-dispatch", x => x.ProcessPendingAsync(), dispatchSettings.CronExpression, options);
            recurringJobManager.AddOrUpdate<CleanupJob>("default", "cleanup-old-jobs", x => x.CleanupAsync(), Cron.Weekly(DayOfWeek.Sunday, 3, 0), options);
        }
    }

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program { }
