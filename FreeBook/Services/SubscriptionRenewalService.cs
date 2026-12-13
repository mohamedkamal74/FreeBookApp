using System;
using System.Threading.Tasks;
using FreeBook.Services.Application;
using Infrastructure.Common;
using Infrastructure.Common.Configuration;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FreeBook.Services
{
    /// <summary>
    /// Runs a subscription renewal through the repository and then hands the event to
    /// <see cref="MemberNotificationService"/>, which writes the member inbox row and
    /// queues the localized email. Delivery is best effort: a notification failure never
    /// rolls back the renewal or turns a successful renewal into an error response.
    /// </summary>
    public sealed class SubscriptionRenewalService
    {
        private readonly ISubscriptionRepository _subscriptions;
        private readonly IServiceRepository<SubscriberDto, SubscriberCommand> _subscribers;
        private readonly IMemberNotificationService _notifications;
        private readonly ILogger<SubscriptionRenewalService> _logger;
        private readonly SubscriptionSettings _settings;

        public SubscriptionRenewalService(
            ISubscriptionRepository subscriptions,
            IServiceRepository<SubscriberDto, SubscriberCommand> subscribers,
            IMemberNotificationService notifications,
            ILogger<SubscriptionRenewalService> logger,
            IOptions<SubscriptionSettings> settings)
        {
            _subscriptions = subscriptions;
            _subscribers = subscribers;
            _notifications = notifications;
            _logger = logger;
            _settings = settings.Value;
        }

        /// <summary>
        /// Renews the subscriber's latest subscription and notifies the member.
        /// Returns the repository result; STALE_REQUEST means a concurrent renewal won.
        /// </summary>
        public async Task<Result<SubscriptionDto>> RenewAsync(Guid subscriberId, string? createdById, string? culture)
        {
            var periodDays = _settings.RenewalPeriodDays > 0 ? _settings.RenewalPeriodDays : 30;

            var result = await _subscriptions.RenewAsync(
                subscriberId,
                createdById ?? string.Empty,
                periodDays,
                _settings.RenewalAmount,
                _settings.RenewalCurrency,
                "Manual");

            if (!result.IsSuccess || result.Value is null)
                return result;

            var subscription = result.Value;
            var renewedDays = Math.Max(
                1,
                (int)Math.Round((subscription.EndDate - subscription.StartDate).TotalDays));

            try
            {
                var subscriberResult = await _subscribers.FindByIdAsync(subscriberId);
                var subscriber = subscriberResult.IsSuccess ? subscriberResult.Value : null;

                if (subscriber is null)
                {
                    _logger.LogWarning(
                        "Renewal confirmation skipped for subscriber {SubscriberId}: subscriber not found",
                        subscriberId);
                    return result;
                }

                await _notifications.SubscriptionRenewedAsync(
                    subscriber, subscription, renewedDays, culture);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Renewal confirmation failed for subscriber {SubscriberId}", subscriberId);
            }

            return result;
        }
    }
}
