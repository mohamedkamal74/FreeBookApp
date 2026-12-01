using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using FreeBook.Resources;
using Infrastructure.Common.Configuration;
using Infrastructure.Common.Interfaces;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FreeBook.Services
{
    /// <summary>
    /// Sends subscription expiry reminders at the configured warning stages and keeps
    /// the admin notification center in sync. Emails are deduplicated independently
    /// from admin notifications, so refreshing an admin row never resends mail.
    /// </summary>
    public sealed class SubscriptionExpiryNotificationService
    {
        private const string Channel = "Email";
        private const string AdminSubscriptionsUrl = "/Admin/Subscriptions/Subscriptions";

        private readonly ISubscriptionRepository _subscriptions;
        private readonly IServiceRepository<SubscriberDto, SubscriberCommand> _subscribers;
        private readonly INotificationRepository _notifications;
        private readonly ISubscriptionExpiryNotificationRepository _expiryNotifications;
        private readonly IEmailService _emailService;
        private readonly ILogger<SubscriptionExpiryNotificationService> _logger;
        private readonly SubscriptionExpirySettings _settings;

        public SubscriptionExpiryNotificationService(
            ISubscriptionRepository subscriptions,
            IServiceRepository<SubscriberDto, SubscriberCommand> subscribers,
            INotificationRepository notifications,
            ISubscriptionExpiryNotificationRepository expiryNotifications,
            IEmailService emailService,
            ILogger<SubscriptionExpiryNotificationService> logger,
            IOptions<SubscriptionExpirySettings> settings)
        {
            _subscriptions = subscriptions;
            _subscribers = subscribers;
            _notifications = notifications;
            _expiryNotifications = expiryNotifications;
            _emailService = emailService;
            _logger = logger;
            _settings = settings.Value;
        }

        /// <summary>
        /// Runs the expiry reminder pass and returns the number of emails sent.
        /// </summary>
        public async Task<int> SendExpiryNotificationsAsync()
        {
            if (!_settings.Enabled)
            {
                _logger.LogInformation("Subscription expiry notifications are disabled via configuration");
                return 0;
            }

            var stages = NormalizeStages(_settings.StageDays);
            var maxStage = stages.Max();
            var culture = NormalizeCulture(_settings.Culture);

            var expiringResult = await _subscriptions.GetExpiringSubscriptionsAsync(maxStage);
            if (!expiringResult.IsSuccess)
            {
                _logger.LogError(
                    "Failed to get expiring subscriptions: {Error}",
                    expiringResult.Error?.Message);
                return 0;
            }

            var expiring = expiringResult.Value ?? new List<SubscriptionDto>();
            if (expiring.Count == 0)
            {
                _logger.LogInformation("No expiring subscriptions found");
                return 0;
            }

            var notifiedResult = await _expiryNotifications.GetNotifiedKeysAsync(Channel);
            if (!notifiedResult.IsSuccess)
            {
                _logger.LogWarning(
                    "Could not load already-notified expiry stages; relying on unique index for dedupe: {Error}",
                    notifiedResult.Error?.Message);
            }

            var notified = notifiedResult.IsSuccess
                ? notifiedResult.Value
                : new HashSet<string>();

            var now = DateTime.UtcNow;
            var sent = 0;

            foreach (var subscription in expiring)
            {
                if (subscription.StartDate > now)
                    continue;

                var daysLeft = (subscription.EndDate.Date - now.Date).Days;
                var stage = ResolveStage(daysLeft, stages);
                if (stage is null)
                    continue;

                var subscriberResult = await _subscribers.FindByIdAsync(subscription.SubscriberId);
                if (!subscriberResult.IsSuccess || subscriberResult.Value is null)
                {
                    _logger.LogWarning(
                        "Subscriber {SubscriberId} not found for expiring subscription {SubscriptionId}",
                        subscription.SubscriberId,
                        subscription.Id);
                    continue;
                }

                var subscriber = subscriberResult.Value;
                await UpsertAdminNotificationAsync(subscription, subscriber, stage.Value);

                var key = BuildKey(subscription.Id, stage.Value);
                if (notified.Contains(key))
                {
                    _logger.LogDebug(
                        "Already emailed expiry stage {StageDays} for subscription {SubscriptionId}",
                        stage.Value,
                        subscription.Id);
                    continue;
                }

                if (string.IsNullOrWhiteSpace(subscriber.Email))
                {
                    _logger.LogWarning(
                        "Subscriber {SubscriberId} has no email for subscription expiry reminder",
                        subscriber.Id);
                    continue;
                }

                try
                {
                    await SendExpiryEmailAsync(
                        subscriber,
                        subscription,
                        stage.Value,
                        culture);

                    var record = await _expiryNotifications.RecordAsync(
                        subscription.Id,
                        stage.Value,
                        subscriber.Email,
                        Channel,
                        culture);

                    if (record.IsSuccess)
                    {
                        notified.Add(key);
                        if (record.Value)
                            sent++;
                    }
                    else
                    {
                        _logger.LogWarning(
                            "Failed to record expiry reminder for subscription {SubscriptionId}: {Error}",
                            subscription.Id,
                            record.Error?.Message);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Failed to send expiry email to {Email} for subscription {SubscriptionId}",
                        subscriber.Email,
                        subscription.Id);
                }
            }

            _logger.LogInformation("Subscription expiry notification job completed. Emails sent: {Count}", sent);
            return sent;
        }

        private async Task UpsertAdminNotificationAsync(
            SubscriptionDto subscription,
            SubscriberDto subscriber,
            int stageDays)
        {
            var saved = await _notifications.UpsertAsync(new NotificationCommand
            {
                Type = NotificationKindDto.SubscriptionExpiring,
                DedupeKey = $"sub:{subscription.Id}:{stageDays}",
                SubscriberName = subscriber.FullName,
                Days = stageDays,
                TargetUrl = AdminSubscriptionsUrl
            });

            if (!saved.IsSuccess)
            {
                _logger.LogWarning(
                    "Failed to save expiry notification for subscription {SubscriptionId}: {Error}",
                    subscription.Id,
                    saved.Error?.Message);
            }
        }

        private async Task SendExpiryEmailAsync(
            SubscriberDto subscriber,
            SubscriptionDto subscription,
            int stageDays,
            string culture)
        {
            var cultureInfo = new CultureInfo(culture);
            var renewUrl = BuildRenewUrl();

            var subject = string.Format(
                Localized("msgExpiryEmailSubject", cultureInfo),
                stageDays);
            var body = string.Format(
                Localized("msgExpiryEmailBody", cultureInfo),
                WebUtility.HtmlEncode(subscriber.FullName),
                subscription.EndDate,
                stageDays,
                WebUtility.HtmlEncode(renewUrl));
            var textBody = string.Format(
                Localized("msgExpiryEmailText", cultureInfo),
                subscriber.FullName,
                subscription.EndDate,
                stageDays,
                renewUrl);

            await _emailService.SendAsync(subscriber.Email, subject, body, textBody);
        }

        private string BuildRenewUrl()
        {
            var baseUrl = string.IsNullOrWhiteSpace(_settings.BaseUrl)
                ? "http://localhost:5128"
                : _settings.BaseUrl.TrimEnd('/');

            return $"{baseUrl}/Member/Subscriptions";
        }

        private static int[] NormalizeStages(IEnumerable<int>? stages)
        {
            var normalized = (stages ?? Array.Empty<int>())
                .Where(x => x > 0)
                .Distinct()
                .OrderByDescending(x => x)
                .ToArray();

            return normalized.Length > 0 ? normalized : new[] { 7, 3, 1 };
        }

        /// <summary>
        /// Maps remaining days to the smallest configured warning window that still
        /// covers them. For example 2 days falls into the 3-day stage, and 0 days
        /// falls into the 1-day stage, matching the previous job's stage buckets.
        /// </summary>
        private static int? ResolveStage(int daysLeft, int[] stages)
        {
            if (daysLeft < 0)
                return null;

            var stage = stages
                .Where(x => daysLeft <= x)
                .DefaultIfEmpty(0)
                .Min();

            return stage > 0 ? stage : null;
        }

        private static string NormalizeCulture(string? culture)
        {
            var language = culture?.Split('-')[0];
            return string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en";
        }

        private static string Localized(string key, CultureInfo culture) =>
            ResourceWeb.ResourceManager.GetString(key, culture) ?? key;

        private static string BuildKey(Guid subscriptionId, int stageDays) =>
            $"{subscriptionId}:{stageDays}";
    }
}
