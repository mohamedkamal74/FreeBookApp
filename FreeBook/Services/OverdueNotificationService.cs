using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Domin.Entity;
using FreeBook.Resources;
using Infrastructure.Common.Configuration;
using Infrastructure.Common.Interfaces;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FreeBook.Services
{
    /// <summary>
    /// Orchestrates the overdue notification process:
    /// finds overdue rental copies, sends localized emails, and records notifications
    /// to prevent duplicates on subsequent runs.
    /// </summary>
    public class OverdueNotificationService
    {
        private readonly IRentalRepository _rentalRepo;
        private readonly IServiceRepository<SubscriberDto, SubscriberCommand> _subscriberRepo;
        private readonly IOverdueNotificationRepository _overdueNotificationRepo;
        private readonly IEmailService _emailService;
        private readonly ILogger<OverdueNotificationService> _logger;
        private readonly OverdueNotificationSettings _settings;
        private readonly IStringLocalizerFactory _localizerFactory;

        public OverdueNotificationService(
            IRentalRepository rentalRepo,
            IServiceRepository<SubscriberDto, SubscriberCommand> subscriberRepo,
            IOverdueNotificationRepository overdueNotificationRepo,
            IEmailService emailService,
            ILogger<OverdueNotificationService> logger,
            IOptions<OverdueNotificationSettings> settings,
            IStringLocalizerFactory localizerFactory)
        {
            _rentalRepo = rentalRepo;
            _subscriberRepo = subscriberRepo;
            _overdueNotificationRepo = overdueNotificationRepo;
            _emailService = emailService;
            _logger = logger;
            _settings = settings.Value;
            _localizerFactory = localizerFactory;
        }

        /// <summary>
        /// Executes the overdue notification job.
        /// Returns the number of emails sent.
        /// </summary>
        public async Task<int> SendOverdueNotificationsAsync()
        {
            if (!_settings.Enabled)
            {
                _logger.LogInformation("Overdue notifications are disabled via configuration");
                return 0;
            }

            _logger.LogInformation("Starting overdue notification job");

            // 1. Get overdue rentals
            var overdueResult = await _rentalRepo.GetOverdueRentalsAsync();
            if (!overdueResult.IsSuccess)
            {
                _logger.LogError("Failed to get overdue rentals: {Error}", overdueResult.Error?.Message);
                return 0;
            }

            var overdue = overdueResult.Value ?? new List<RentalDto>();
            if (overdue.Count == 0)
            {
                _logger.LogInformation("No overdue rentals found");
                return 0;
            }

            // 2. Get already notified copy IDs (idempotency)
            var notifiedResult = await _overdueNotificationRepo.GetNotifiedCopyIdsAsync("Email");
            var notifiedCopyIds = notifiedResult.IsSuccess ? notifiedResult.Value : new HashSet<Guid>();

            int emailsSent = 0;
            var now = DateTime.UtcNow;
            var gracePeriod = TimeSpan.FromHours(_settings.GracePeriodHours);

            foreach (var rental in overdue)
            {
                var subscriberResult = await _subscriberRepo.FindByIdAsync(rental.SubscriberId);
                if (!subscriberResult.IsSuccess || subscriberResult.Value == null)
                {
                    _logger.LogWarning("Subscriber {SubscriberId} not found for overdue rental {RentalId}", rental.SubscriberId, rental.Id);
                    continue;
                }

                var subscriber = subscriberResult.Value;
                if (string.IsNullOrWhiteSpace(subscriber.Email))
                {
                    _logger.LogWarning("Subscriber {SubscriberId} has no email", rental.SubscriberId);
                    continue;
                }

                // Get the user's culture (default to en)
                var culture = GetSubscriberCulture(subscriber);

                foreach (var copy in rental.RentalCopies.Where(c => c.ReturnDate == null && c.EndDate < now))
                {
                    // Skip if already notified
                    if (notifiedCopyIds.Contains(copy.BookCopyId))
                    {
                        _logger.LogDebug("Already notified for copy {CopyId}", copy.BookCopyId);
                        continue;
                    }

                    // Check grace period
                    var overdueDuration = now - copy.EndDate;
                    if (overdueDuration < gracePeriod)
                    {
                        _logger.LogDebug("Copy {CopyId} overdue by {Duration}, less than grace period {Grace}", copy.BookCopyId, overdueDuration, gracePeriod);
                        continue;
                    }

                    var daysOverdue = (int)Math.Ceiling(overdueDuration.TotalDays);
                    var bookTitle = copy.BookCopy?.Book?.Name ?? "Unknown Book";
                    var copySerial = copy.BookCopy?.SerialNumber ?? 0;

                    // Build return URL
                    var returnUrl = BuildReturnUrl(rental.Id, copy.BookCopyId);

                    // Send localized email
                    try
                    {
                        await SendOverdueEmailAsync(
                            subscriber.Email,
                            subscriber.FullName,
                            bookTitle,
                            copySerial,
                            copy.EndDate,
                            daysOverdue,
                            returnUrl,
                            culture);

                        // Record notification to prevent duplicates
                        await _overdueNotificationRepo.RecordAsync(copy.BookCopyId, subscriber.Email, "Email", culture);
                        emailsSent++;

                        _logger.LogInformation("Sent overdue notification to {Email} for rental {RentalId} copy {CopyId} ({Days} days overdue)",
                            subscriber.Email, rental.Id, copy.BookCopyId, daysOverdue);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to send overdue email to {Email} for rental {RentalId}", subscriber.Email, rental.Id);
                    }
                }
            }

            _logger.LogInformation("Overdue notification job completed. Emails sent: {Count}", emailsSent);
            return emailsSent;
        }

        private async Task SendOverdueEmailAsync(
            string toEmail,
            string subscriberName,
            string bookTitle,
            int copySerial,
            DateTime dueDate,
            int daysOverdue,
            string returnUrl,
            string culture)
        {
            var cultureInfo = new CultureInfo(culture);
            var localizer = _localizerFactory.Create("ResourceWeb", cultureInfo.Name);

            var subject = string.Format(localizer["msgOverdueSubject"].Value, bookTitle);
            var body = string.Format(
                localizer["msgOverdueBody"].Value,
                WebUtility.HtmlEncode(subscriberName),
                WebUtility.HtmlEncode(bookTitle),
                copySerial,
                dueDate,
                daysOverdue,
                WebUtility.HtmlEncode(returnUrl));

            var textBody = $"{subscriberName},\n\n" +
                $"The book \"{bookTitle}\" (Copy #{copySerial}) was due on {dueDate:yyyy-MM-dd} and is now {daysOverdue} day(s) overdue.\n" +
                $"Please return the book as soon as possible.\n\n" +
                $"View your rentals: {returnUrl}\n\n" +
                $"Thank you,\nBookify Library";

            await _emailService.SendAsync(toEmail, subject, body, textBody);
        }

        private string BuildReturnUrl(Guid rentalId, Guid copyId)
        {
            var baseUrl = _settings.BaseUrl?.TrimEnd('/') ?? "https://localhost:5128";
            // Point to member's rental page where they can see return options
            return $"{baseUrl}/Member/Books?rentalId={rentalId}&copyId={copyId}";
        }

        private string GetSubscriberCulture(SubscriberDto subscriber)
        {
            // Try to infer culture from email domain or default to 'en'
            // Could be extended to store preferred culture on subscriber
            return "en";
        }
    }
}
