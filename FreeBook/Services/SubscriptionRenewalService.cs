using System;
using System.Globalization;
using System.Net;
using System.Threading.Tasks;
using FreeBook.Resources;
using Infrastructure.Common;
using Infrastructure.Common.Configuration;
using Infrastructure.Common.Interfaces;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FreeBook.Services
{
    /// <summary>
    /// Runs a subscription renewal through the repository and then sends the localized
    /// confirmation email. Email delivery is best effort: a failure never rolls back the
    /// renewal or turns a successful renewal into an error response.
    /// </summary>
    public sealed class SubscriptionRenewalService
    {
        private readonly ISubscriptionRepository _subscriptions;
        private readonly IServiceRepository<SubscriberDto, SubscriberCommand> _subscribers;
        private readonly IEmailService _emailService;
        private readonly ILogger<SubscriptionRenewalService> _logger;
        private readonly SubscriptionSettings _settings;

        public SubscriptionRenewalService(
            ISubscriptionRepository subscriptions,
            IServiceRepository<SubscriberDto, SubscriberCommand> subscribers,
            IEmailService emailService,
            ILogger<SubscriptionRenewalService> logger,
            IOptions<SubscriptionSettings> settings)
        {
            _subscriptions = subscriptions;
            _subscribers = subscribers;
            _emailService = emailService;
            _logger = logger;
            _settings = settings.Value;
        }

        /// <summary>
        /// Renews the subscriber's latest subscription and emails the member.
        /// Returns the repository result; STALE_REQUEST means a concurrent renewal won.
        /// </summary>
        public async Task<Result<SubscriptionDto>> RenewAsync(Guid subscriberId, string createdById, string? culture)
        {
            var periodDays = _settings.RenewalPeriodDays > 0 ? _settings.RenewalPeriodDays : 30;

            var result = await _subscriptions.RenewAsync(
                subscriberId,
                createdById,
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

                if (subscriber is null || string.IsNullOrWhiteSpace(subscriber.Email))
                {
                    _logger.LogWarning(
                        "Renewal confirmation email skipped for subscriber {SubscriberId}: no email address",
                        subscriberId);
                    return result;
                }

                await SendConfirmationAsync(subscriber, subscription, renewedDays, NormalizeCulture(culture));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Renewal confirmation email failed for subscriber {SubscriberId}", subscriberId);
            }

            return result;
        }

        private async Task SendConfirmationAsync(
            SubscriberDto subscriber,
            SubscriptionDto subscription,
            int renewedDays,
            string culture)
        {
            var cultureInfo = new CultureInfo(culture);

            var subject = Localized("msgRenewalEmailSubject", cultureInfo);
            var body = string.Format(
                Localized("msgRenewalEmailBody", cultureInfo),
                WebUtility.HtmlEncode(subscriber.FullName),
                subscription.StartDate,
                subscription.EndDate,
                renewedDays);

            var textBody = string.Format(
                Localized("msgRenewalEmailText", cultureInfo),
                subscriber.FullName,
                subscription.StartDate,
                subscription.EndDate,
                renewedDays);

            await _emailService.SendAsync(subscriber.Email, subject, body, textBody);

            _logger.LogInformation(
                "Sent renewal confirmation email to {Email} for subscription {SubscriptionId}",
                subscriber.Email,
                subscription.Id);
        }

        // Explicit-culture lookup: the email must follow the requested language, not the
        // server thread culture that IStringLocalizerFactory would use.
        private static string Localized(string key, CultureInfo culture) =>
            ResourceWeb.ResourceManager.GetString(key, culture) ?? key;

        private static string NormalizeCulture(string? culture)
        {
            var language = culture?.Split('-')[0];
            return string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en";
        }
    }
}
