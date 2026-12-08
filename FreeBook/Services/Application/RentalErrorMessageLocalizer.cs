using System;
using Domin.Entity;
using FreeBook.Resources;
using Infrastructure.Common;
using Microsoft.Extensions.Localization;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Single place where rental-related error codes become localized text. The
    /// admin and member screens used to carry their own copies of these switches,
    /// which drifted over time; both now resolve messages here.
    /// </summary>
    public sealed class RentalErrorMessageLocalizer
    {
        private readonly IStringLocalizer<ResourceWeb> _localizer;

        public RentalErrorMessageLocalizer(IStringLocalizer<ResourceWeb> localizer)
        {
            _localizer = localizer;
        }

        /// <summary>
        /// Maps a <see cref="RentalRuleError"/>; <paramref name="fallbackKey"/> keeps
        /// the caller-specific generic message for unmapped rules.
        /// </summary>
        public string Rule(RentalRuleError error, string fallbackKey) => error switch
        {
            RentalRuleError.SubscriberNotFound or RentalRuleError.SubscriberBlacklisted =>
                Text("msgRentalSubscriberUnavailable"),
            RentalRuleError.NoActiveSubscription => Text("msgRentalNoActiveSubscription"),
            RentalRuleError.NoCopiesSelected => Text("msgRentalSelectCopy"),
            RentalRuleError.TooManyCopies => Format(
                "msgRentalMaxCopies",
                (int)RentalsConfigurations.MaxAllowedCopies),
            RentalRuleError.CopyUnavailable => Text("msgRentalCopyUnavailable"),
            RentalRuleError.DurationExceeded => Format(
                "msgRentalMaxDuration",
                (int)RentalsConfigurations.MaxRentalDuration),
            _ => Text(fallbackKey)
        };

        /// <summary>Error shown to a member when creating or cancelling a request.</summary>
        public string MemberRequest(string? code)
        {
            if (TryParseRule(code, out var ruleError))
                return Rule(ruleError, "msgOrderFailed");

            return code switch
            {
                ErrorCodes.UserRequired or ErrorCodes.SubscriberNotLinked => Text("msgOrderNotLinked"),
                ErrorCodes.BookNotFound => Text("msgOrderBookNotFound"),
                ErrorCodes.CopyUnavailable => Text("msgRentalCopyUnavailable"),
                ErrorCodes.DuplicatePending => Text("msgRentalRequestDuplicate"),
                ErrorCodes.StaleRequest => Text("msgRentalStaleRequest"),
                ErrorCodes.CopyChanged => Text("msgRentalCopyChanged"),
                ErrorCodes.BookUnavailable => Text("msgRentalBookUnavailable"),
                ErrorCodes.SubscriberUnlinked => Text("msgRentalSubscriberUnlinked"),
                ErrorCodes.Forbidden or ErrorCodes.NotFound or ErrorCodes.InvalidRequest =>
                    Text("msgOrderRequestNotFound"),
                ErrorCodes.InvalidStatus => Text("msgOrderRequestNotPending"),
                _ => Text("msgOrderFailed")
            };
        }

        /// <summary>Error shown to an admin when approving or rejecting a request.</summary>
        public string AdminRequest(string? code)
        {
            if (TryParseRule(code, out var ruleError))
                return Rule(ruleError, "msgRentalCreateFailed");

            return code switch
            {
                ErrorCodes.NotFound or ErrorCodes.InvalidRequest or ErrorCodes.InvalidStatus =>
                    Text("msgRentalRequestNotFound"),
                ErrorCodes.RequestSelectCopy => Text("msgRentalRequestSelectCopy"),
                ErrorCodes.CopyBookMismatch or ErrorCodes.CopyUnavailable =>
                    Text("msgRentalCopyUnavailable"),
                ErrorCodes.CopyChanged => Text("msgRentalCopyChanged"),
                ErrorCodes.StaleRequest => Text("msgRentalStaleRequest"),
                ErrorCodes.BookUnavailable => Text("msgRentalBookUnavailable"),
                ErrorCodes.SubscriberUnlinked or ErrorCodes.SubscriberNotFound =>
                    Text("msgRentalSubscriberUnlinked"),
                ErrorCodes.ActiveCopies => Text("msgRentalActiveCopies"),
                ErrorCodes.DuplicatePending => Text("msgRentalRequestDuplicate"),
                ErrorCodes.SubscriberRequired => Text("msgRentalSelectSubscriber"),
                ErrorCodes.SubscriberUnavailable => Text("msgRentalSubscriberUnavailable"),
                ErrorCodes.CopiesLoadFailed => Text("msgRentalCopiesLoadFailed"),
                _ => Text("msgRentalRequestApproveFailed")
            };
        }

        /// <summary>
        /// Error shown for a rental action (create/return/extend/pay/delete).
        /// <paramref name="fallbackKey"/> is the caller's generic failure message.
        /// </summary>
        public string Action(string? code, string fallbackKey)
        {
            if (TryParseRule(code, out var ruleError))
                return Rule(ruleError, fallbackKey);

            return code switch
            {
                ErrorCodes.SubscriberRequired => Text("msgRentalSelectSubscriber"),
                ErrorCodes.SubscriberUnavailable => Text("msgRentalSubscriberUnavailable"),
                ErrorCodes.CopiesLoadFailed => Text("msgRentalCopiesLoadFailed"),
                ErrorCodes.TooManyCopies => Format(
                    "msgRentalMaxCopies",
                    (int)RentalsConfigurations.MaxAllowedCopies),
                ErrorCodes.InvalidCopy or ErrorCodes.CopyNotFound => Text("msgRentalInvalidCopy"),
                ErrorCodes.AlreadyReturned => Text("msgRentalCopyAlreadyReturned"),
                ErrorCodes.CopyChanged => Text("msgRentalCopyChanged"),
                ErrorCodes.StaleRequest => Text("msgRentalStaleRequest"),
                ErrorCodes.BookUnavailable => Text("msgRentalBookUnavailable"),
                ErrorCodes.SubscriberUnlinked or ErrorCodes.SubscriberNotFound =>
                    Text("msgRentalSubscriberUnlinked"),
                ErrorCodes.ActiveCopies => Text("msgRentalActiveCopies"),
                ErrorCodes.MaxDurationReached => Text("msgRentalMaxDurationReached"),
                ErrorCodes.InvalidEndDate => Text("msgRentalEndDateInvalid"),
                ErrorCodes.InvalidDateFormat => Text("msgOrderInvalidDate"),
                ErrorCodes.Overdue => Text("msgRentalOverdue"),
                ErrorCodes.NoPenalty => Text("msgRentalNoPenalty"),
                ErrorCodes.NotFound or ErrorCodes.Forbidden => Text("msgRentalNotFound"),
                ErrorCodes.UserRequired => Text("msgOrderNotLinked"),
                _ => Text(fallbackKey)
            };
        }

        private static bool TryParseRule(string? code, out RentalRuleError error)
        {
            error = default;
            return code is not null &&
                code.StartsWith(ErrorCodes.RulePrefix, StringComparison.Ordinal) &&
                Enum.TryParse(code[ErrorCodes.RulePrefix.Length..], out error);
        }

        private string Text(string key) => _localizer[key].Value;

        private string Format(string key, params object[] args) =>
            string.Format(Text(key), args);
    }
}
