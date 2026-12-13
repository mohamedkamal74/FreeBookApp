using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FreeBook.Services.Application;
using Infrastructure.Common.Configuration;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FreeBook.Services
{
    /// <summary>
    /// Orchestrates the overdue notification process: finds overdue rental copies, writes
    /// the admin notification row, then hands the event to
    /// <see cref="MemberNotificationService"/> so the member gets an inbox row and a queued
    /// email in their preferred language. Copy ids are recorded to prevent duplicates on
    /// subsequent runs.
    /// </summary>
    public class OverdueNotificationService
    {
        private const string Channel = "Email";
        private const string AdminRentalsUrl = "/Admin/Rentals/Rentals";

        private readonly IRentalRepository _rentalRepo;
        private readonly IServiceRepository<SubscriberDto, SubscriberCommand> _subscriberRepo;
        private readonly IOverdueNotificationRepository _overdueNotificationRepo;
        private readonly INotificationRepository _notificationRepo;
        private readonly IMemberNotificationService _memberNotifications;
        private readonly ILogger<OverdueNotificationService> _logger;
        private readonly OverdueNotificationSettings _settings;

        public OverdueNotificationService(
            IRentalRepository rentalRepo,
            IServiceRepository<SubscriberDto, SubscriberCommand> subscriberRepo,
            IOverdueNotificationRepository overdueNotificationRepo,
            INotificationRepository notificationRepo,
            IMemberNotificationService memberNotifications,
            ILogger<OverdueNotificationService> logger,
            IOptions<OverdueNotificationSettings> settings)
        {
            _rentalRepo = rentalRepo;
            _subscriberRepo = subscriberRepo;
            _overdueNotificationRepo = overdueNotificationRepo;
            _notificationRepo = notificationRepo;
            _memberNotifications = memberNotifications;
            _logger = logger;
            _settings = settings.Value;
        }

        /// <summary>
        /// Executes the overdue notification job. Returns the number of emails queued.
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
            var notifiedResult = await _overdueNotificationRepo.GetNotifiedCopyIdsAsync(Channel);
            var notifiedCopyIds = notifiedResult.IsSuccess ? notifiedResult.Value : new HashSet<Guid>();

            int emailsQueued = 0;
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

                foreach (var copy in rental.RentalCopies.Where(c => c.ReturnDate == null && c.EndDate < now))
                {
                    var overdueDuration = now - copy.EndDate;
                    if (overdueDuration < gracePeriod)
                    {
                        _logger.LogDebug("Copy {CopyId} overdue by {Duration}, less than grace period {Grace}", copy.BookCopyId, overdueDuration, gracePeriod);
                        continue;
                    }

                    var daysOverdue = (int)Math.Ceiling(overdueDuration.TotalDays);
                    var bookTitle = copy.BookCopy?.Book?.Name ?? "Unknown Book";
                    var copySerial = copy.BookCopy?.SerialNumber ?? 0;

                    // Admin parity: the alert center sees the same event as the member.
                    await UpsertAdminNotificationAsync(rental.Id, copy.BookCopyId, subscriber, bookTitle, daysOverdue);

                    if (notifiedCopyIds.Contains(copy.BookCopyId))
                    {
                        _logger.LogDebug("Already notified for copy {CopyId}", copy.BookCopyId);
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(subscriber.Email))
                    {
                        _logger.LogWarning("Subscriber {SubscriberId} has no email", rental.SubscriberId);
                        continue;
                    }

                    await _memberNotifications.OverdueAsync(
                        subscriber,
                        rental.Id,
                        copy.BookCopyId,
                        bookTitle,
                        copySerial,
                        copy.EndDate,
                        daysOverdue);

                    var culture = _memberNotifications.ResolveCulture(subscriber);
                    await _overdueNotificationRepo.RecordAsync(copy.BookCopyId, subscriber.Email, Channel, culture);
                    emailsQueued++;

                    _logger.LogInformation(
                        "Queued overdue notification to {Email} for rental {RentalId} copy {CopyId} ({Days} days overdue)",
                        subscriber.Email, rental.Id, copy.BookCopyId, daysOverdue);
                }
            }

            _logger.LogInformation("Overdue notification job completed. Emails queued: {Count}", emailsQueued);
            return emailsQueued;
        }

        private async Task UpsertAdminNotificationAsync(
            Guid rentalId,
            Guid bookCopyId,
            SubscriberDto subscriber,
            string bookTitle,
            int daysOverdue)
        {
            var saved = await _notificationRepo.UpsertAsync(new NotificationCommand
            {
                Type = NotificationKindDto.RentalOverdue,
                DedupeKey = $"overdue:{rentalId}:{bookCopyId}",
                SubscriberName = subscriber.FullName,
                BookTitle = bookTitle,
                Days = daysOverdue,
                TargetUrl = AdminRentalsUrl
            });

            if (!saved.IsSuccess)
            {
                _logger.LogWarning(
                    "Failed to save overdue notification for rental {RentalId}: {Error}",
                    rentalId,
                    saved.Error?.Message);
            }
        }
    }
}
