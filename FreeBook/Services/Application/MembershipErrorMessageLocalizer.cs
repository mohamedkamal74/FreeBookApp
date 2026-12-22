using FreeBook.Resources;
using Infrastructure.Common;
using Microsoft.Extensions.Localization;

namespace FreeBook.Services.Application
{
    /// <summary>Maps membership workflow error codes to localized flash messages.</summary>
    public sealed class MembershipErrorMessageLocalizer
    {
        private readonly IStringLocalizer<ResourceWeb> _localizer;

        public MembershipErrorMessageLocalizer(IStringLocalizer<ResourceWeb> localizer)
        {
            _localizer = localizer;
        }

        public string Submit(string? code) => code switch
        {
            ErrorCodes.DuplicatePending => Text("msgMembershipDuplicatePending"),
            ErrorCodes.UserAlreadyLinked => Text("msgOrderNotLinked"),
            ErrorCodes.InvalidBirthDate => Text("msgMembershipInvalidBirthDate"),
            ErrorCodes.InvalidRequest => Text("msgMembershipInvalidArea"),
            _ => Text("msgMembershipSubmitFailed")
        };

        public string Review(string? code) => code switch
        {
            ErrorCodes.NotFound => Text("msgMembershipNotFound"),
            ErrorCodes.InvalidStatus => Text("msgMembershipAlreadyReviewed"),
            ErrorCodes.InvalidDateRange => Text("msgSubscriptionInvalidDate"),
            ErrorCodes.UserAlreadyLinked => Text("msgOrderNotLinked"),
            ErrorCodes.InvalidRequest => Text("msgMembershipInvalidRequestData"),
            _ => Text("msgMembershipReviewFailed")
        };

        private string Text(string key) => _localizer[key].Value;
    }
}
