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
    /// Sends subscription expiry reminders at the configured warning stages and keeps
    /// the admin notification center in sync. Each stage produces one member inbox row,
    /// one queued email (<see cref="MemberNotificationService"/>) and one admin row;
    /// emails are deduplicated independently so refreshing an admin row never resends mail.
    /// </summary>
    public sealed class SubscriptionExpiryNotificationService
    {
        private const string Channel = "Email";
        private const string AdminSubscriptionsUrl = "/Admin/Subscriptions/Subscriptions";

        private readonly ISubscriptionRepository _subscriptions;
        private readonly IServiceRepository<SubscriberDto, SubscriberCommand> _subscribers;
        private readonly INotificationRepository _notifications;
        private readonly ISubscriptionExpiryNotificationRepository _expiryNotifications;
        private readonly IMemberNotificationService _memberNotifications;
        private readonly ILogger<SubscriptionExpiryNotificationService> _logger;
        private readonly SubscriptionExpirySettings _settings;

        public SubscriptionExpiryNotificationService(
            ISubscriptionRepository subscriptions,
            IServiceRepository<SubscriberDto, SubscriberCommand> subscribers,
            INotificationRepository notifications,
            ISubscriptionExpiryNotificationRepository expiryNotifications,
            IMemberNotificationService memberNotifications,
            ILogger<SubscriptionExpiryNotificationService> logger,
            IOptions<SubscriptionExpirySettings> settings)
        {
            _subscriptions = subscriptions;
            _subscribers = subscribers;
            _notifications = notifications;
            _expiryNotifications = expiryNotifications;
            _memberNotifications = memberNotifications;
            _logger = logger;
            _settings = settings.Value;
        }

        /// <summary>
        /// Runs the expiry reminder pass and returns the number of emails queued.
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

                await _memberNotifications.SubscriptionExpiringAsync(
                    subscriber,
                    subscription,
                    stage.Value);

                var culture = _memberNotifications.ResolveCulture(subscriber);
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

            _logger.LogInformation("Subscription expiry notification job completed. Emails queued: {Count}", sent);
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

        private static string BuildKey(Guid subscriptionId, int stageDays) =>
            $"{subscriptionId}:{stageDays}";
    }
}
