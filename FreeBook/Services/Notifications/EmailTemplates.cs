using System;
using System.Globalization;
using System.Net;
using FreeBook.Resources;

namespace FreeBook.Services.Notifications
{
    /// <summary>Rendered email, ready for the outbox.</summary>
    public sealed record EmailContent(string Subject, string HtmlBody, string TextBody);

    /// <summary>
    /// Typed, localized email templates. Every subject/body/text comes from the resource
    /// files with an explicit culture (background jobs have no request culture), and every
    /// body is wrapped by <see cref="EmailLayout"/> so Arabic is right-to-left. Values that
    /// originate from user input (names, titles, reject reasons) are HTML-encoded for the
    /// HTML part and left raw for the plain-text part.
    /// </summary>
    public static class EmailTemplates
    {
        public const string WelcomeKind = "WelcomeEmail";
        public const string MembershipApprovedKind = "MembershipApprovedEmail";
        public const string MembershipRejectedKind = "MembershipRejectedEmail";
        public const string RentalCreatedKind = "RentalCreatedEmail";
        public const string RentalApprovedKind = "RentalApprovedEmail";
        public const string RentalRejectedKind = "RentalRejectedEmail";
        public const string RentalCancelledKind = "RentalCancelledEmail";
        public const string RentalReturnedKind = "RentalReturnedEmail";
        public const string RentalExtendedKind = "RentalExtendedEmail";
        public const string RenewedKind = "SubscriptionRenewedEmail";
        public const string ExpiryKind = "SubscriptionExpiryEmail";
        public const string OverdueKind = "OverdueEmail";
        public const string FineKind = "FineAppliedEmail";

        public static string NormalizeCulture(string? culture)
        {
            var language = culture?.Split('-')[0];
            return string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en";
        }

        public static EmailContent Welcome(string culture, string subscriberName, string loginUrl) =>
            Build(culture, "msgWelcomeEmailSubject", Array.Empty<object?>(),
                "msgWelcomeEmailBody", new object?[] { H(subscriberName), H(loginUrl) },
                "msgWelcomeEmailText", new object?[] { subscriberName, loginUrl });

        public static EmailContent MembershipApproved(
            string culture, string subscriberName, DateTime startDate, DateTime endDate, string url) =>
            Build(culture, "msgMembershipApprovedEmailSubject", new object?[] { H(subscriberName) },
                "msgMembershipApprovedEmailBody",
                new object?[] { H(subscriberName), startDate.ToString("yyyy-MM-dd"), endDate.ToString("yyyy-MM-dd"), H(url) },
                "msgMembershipApprovedEmailText",
                new object?[] { subscriberName, startDate.ToString("yyyy-MM-dd"), endDate.ToString("yyyy-MM-dd"), url });

        public static EmailContent MembershipRejected(
            string culture, string name, string? reason, string url) =>
            Build(culture, "msgMembershipRejectedEmailSubject", Array.Empty<object?>(),
                "msgMembershipRejectedEmailBody", new object?[] { H(name), H(reason ?? string.Empty), H(url) },
                "msgMembershipRejectedEmailText", new object?[] { name, reason ?? string.Empty, url });

        public static EmailContent RentalCreated(
            string culture, string subscriberName, string bookTitle, string copyLabel, DateTime dueDate, string url) =>
            Build(culture, "msgRentalCreatedEmailSubject", new object?[] { H(bookTitle) },
                "msgRentalCreatedEmailBody", new object?[] { H(subscriberName), H(bookTitle), H(copyLabel), dueDate, H(url) },
                "msgRentalCreatedEmailText", new object?[] { subscriberName, bookTitle, copyLabel, dueDate, url });

        public static EmailContent RentalApproved(
            string culture, string subscriberName, string bookTitle, string copyLabel, DateTime dueDate, string url) =>
            Build(culture, "msgRentalApprovedEmailSubject", new object?[] { H(bookTitle) },
                "msgRentalApprovedEmailBody", new object?[] { H(subscriberName), H(bookTitle), H(copyLabel), dueDate, H(url) },
                "msgRentalApprovedEmailText", new object?[] { subscriberName, bookTitle, copyLabel, dueDate, url });

        public static EmailContent RentalRejected(
            string culture, string subscriberName, string bookTitle, string? reason, string url) =>
            Build(culture, "msgRentalRejectedEmailSubject", new object?[] { H(bookTitle) },
                "msgRentalRejectedEmailBody", new object?[] { H(subscriberName), H(bookTitle), H(reason ?? string.Empty), H(url) },
                "msgRentalRejectedEmailText", new object?[] { subscriberName, bookTitle, reason ?? string.Empty, url });

        public static EmailContent RentalCancelled(
            string culture, string subscriberName, string bookTitle, string url) =>
            Build(culture, "msgRentalCancelledEmailSubject", new object?[] { H(bookTitle) },
                "msgRentalCancelledEmailBody", new object?[] { H(subscriberName), H(bookTitle), H(url) },
                "msgRentalCancelledEmailText", new object?[] { subscriberName, bookTitle, url });

        public static EmailContent RentalReturned(
            string culture, string subscriberName, string bookTitle, DateTime returnedOn,
            decimal fine, string currency, string url) =>
            Build(culture, "msgRentalReturnedEmailSubject", new object?[] { H(bookTitle) },
                "msgRentalReturnedEmailBody", new object?[] { H(subscriberName), H(bookTitle), returnedOn, fine, H(currency), H(url) },
                "msgRentalReturnedEmailText", new object?[] { subscriberName, bookTitle, returnedOn, fine, currency, url });

        public static EmailContent RentalExtended(
            string culture, string subscriberName, string bookTitle, DateTime newEndDate, string url) =>
            Build(culture, "msgRentalExtendedEmailSubject", new object?[] { H(bookTitle) },
                "msgRentalExtendedEmailBody", new object?[] { H(subscriberName), H(bookTitle), newEndDate, H(url) },
                "msgRentalExtendedEmailText", new object?[] { subscriberName, bookTitle, newEndDate, url });

        public static EmailContent SubscriptionRenewed(
            string culture, string subscriberName, DateTime startDate, DateTime endDate, int days) =>
            Build(culture, "msgRenewalEmailSubject", Array.Empty<object?>(),
                "msgRenewalEmailBody", new object?[] { H(subscriberName), startDate, endDate, days },
                "msgRenewalEmailText", new object?[] { subscriberName, startDate, endDate, days });

        public static EmailContent SubscriptionExpiring(
            string culture, string subscriberName, DateTime endDate, int stageDays, string renewUrl) =>
            Build(culture, "msgExpiryEmailSubject", new object?[] { stageDays },
                "msgExpiryEmailBody", new object?[] { H(subscriberName), endDate, stageDays, H(renewUrl) },
                "msgExpiryEmailText", new object?[] { subscriberName, endDate, stageDays, renewUrl });

        public static EmailContent Overdue(
            string culture, string subscriberName, string bookTitle, int copySerial,
            DateTime dueDate, int daysOverdue, string url) =>
            Build(culture, "msgOverdueSubject", new object?[] { H(bookTitle) },
                "msgOverdueBody", new object?[] { H(subscriberName), H(bookTitle), copySerial, dueDate, daysOverdue, H(url) },
                "msgOverdueEmailText", new object?[] { subscriberName, bookTitle, copySerial, dueDate, daysOverdue, url });

        public static EmailContent FineApplied(
            string culture, string subscriberName, string bookTitle, int daysOverdue,
            decimal amount, string currency, string url) =>
            Build(culture, "msgFineEmailSubject", new object?[] { H(bookTitle) },
                "msgFineEmailBody", new object?[] { H(subscriberName), H(bookTitle), daysOverdue, amount, H(currency), H(url) },
                "msgFineEmailText", new object?[] { subscriberName, bookTitle, daysOverdue, amount, currency, url });

        private static EmailContent Build(
            string culture,
            string subjectKey,
            object?[] subjectArgs,
            string bodyKey,
            object?[] bodyArgs,
            string textKey,
            object?[] textArgs)
        {
            var cultureInfo = new CultureInfo(NormalizeCulture(culture));

            var subject = subjectArgs.Length == 0
                ? Localized(subjectKey, cultureInfo)
                : string.Format(Localized(subjectKey, cultureInfo), subjectArgs);

            var body = string.Format(Localized(bodyKey, cultureInfo), bodyArgs);
            var text = string.Format(Localized(textKey, cultureInfo), textArgs);

            return new EmailContent(subject, EmailLayout.Wrap(cultureInfo.Name, body), text);
        }

        private static string H(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

        private static string Localized(string key, CultureInfo culture) =>
            ResourceWeb.ResourceManager.GetString(key, culture) ?? key;
    }
}
