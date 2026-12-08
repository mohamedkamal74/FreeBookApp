using FreeBook.Resources;
using Infrastructure.Common;
using Microsoft.Extensions.Localization;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Maps subscription error codes to localized text for the admin save form,
    /// the member renewal button and the renewal confirmation email flow.
    /// </summary>
    public sealed class SubscriptionErrorMessageLocalizer
    {
        private readonly IStringLocalizer<ResourceWeb> _localizer;

        public SubscriptionErrorMessageLocalizer(IStringLocalizer<ResourceWeb> localizer)
        {
            _localizer = localizer;
        }

        /// <param name="fallbackKey">
        /// Generic message for unmapped failures; the create form and the edit form
        /// use different keys.
        /// </param>
        public string Save(string? code, string fallbackKey) => code switch
        {
            ErrorCodes.InvalidSubscriber or ErrorCodes.SubscriberNotFound =>
                Text("msgSubscriptionSubscriberMissing"),
            ErrorCodes.InvalidDateRange => Text("msgSubscriptionInvalidDate"),
            _ => Text(fallbackKey)
        };

        public string Renewal(string? code) => code switch
        {
            ErrorCodes.SubscriberNotLinked => Text("msgOrderNotLinked"),
            ErrorCodes.StaleRequest => Text("msgSubscriptionRenewalConflict"),
            _ => Text("msgSubscriptionRenewalFailed")
        };

        /// <summary>Renewal confirmation body with the number of days added.</summary>
        public string RenewalConfirmation(int renewedDays) =>
            string.Format(Text("msgSubscriptionRenewed"), renewedDays);

        private string Text(string key) => _localizer[key].Value;
    }
}
