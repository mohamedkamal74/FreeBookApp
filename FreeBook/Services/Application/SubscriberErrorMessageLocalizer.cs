using FreeBook.Resources;
using Infrastructure.Common;
using Microsoft.Extensions.Localization;

namespace FreeBook.Services.Application
{
    /// <summary>Localized messages for subscriber save failures.</summary>
    public sealed class SubscriberErrorMessageLocalizer
    {
        private readonly IStringLocalizer<ResourceWeb> _localizer;

        public SubscriberErrorMessageLocalizer(IStringLocalizer<ResourceWeb> localizer)
        {
            _localizer = localizer;
        }

        public string Save(string? code, string fallbackKey) => code switch
        {
            ErrorCodes.UserAlreadyLinked => Text("msgSubscriberUserAlreadyLinked"),
            ErrorCodes.NationalIdDuplicate => Text("msgDuplicateNationalId"),
            ErrorCodes.UserNotEligible => Text("msgSubscriberUserInvalid"),
            _ => Text(fallbackKey)
        };

        private string Text(string key) => _localizer[key].Value;
    }
}
