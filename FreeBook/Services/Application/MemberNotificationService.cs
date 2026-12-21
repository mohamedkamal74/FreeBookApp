using System;
using System.Threading.Tasks;
using FreeBook.Services.Notifications;
using Infrastructure.Common.Configuration;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Single write path for member-facing events. Every event persists an in-app row
    /// (when the subscriber has a linked account) and queues a localized email, so the
    /// member inbox and the mailbox never disagree. Delivery is best effort: a mail or
    /// persistence failure is logged and never breaks the rental/renewal that triggered it.
    /// </summary>
    public sealed class MemberNotificationService : IMemberNotificationService
    {
        private const string LoginUrl = "/Admin/Accounts/Login";
        private const string RentalsUrl = "/Member/MyRentals";
        private const string SubscriptionsUrl = "/Member/Subscriptions";
        private const string MembershipUrl = "/Member/Membership";

        private readonly IMemberNotificationRepository _memberNotifications;
        private readonly IEmailOutboxRepository _outbox;
        private readonly EmailSettings _settings;
        private readonly FineSettings _fineSettings;
        private readonly ILogger<MemberNotificationService> _logger;

        public MemberNotificationService(
            IMemberNotificationRepository memberNotifications,
            IEmailOutboxRepository outbox,
            IOptions<EmailSettings> settings,
            IOptions<FineSettings> fineSettings,
            ILogger<MemberNotificationService> logger)
        {
            _memberNotifications = memberNotifications;
            _outbox = outbox;
            _settings = settings.Value;
            _fineSettings = fineSettings.Value;
            _logger = logger;
        }

        /// <summary>Welcome for a subscriber that is visible on the members screen.</summary>
        public Task WelcomeAsync(SubscriberDto subscriber) =>
            DispatchAsync(
                subscriber,
                EmailTemplates.WelcomeKind,
                WelcomeKey(subscriber.Email),
                MemberNotificationKindDto.Welcome,
                LoginUrl,
                EmailTemplates.Welcome(ResolveCulture(subscriber), subscriber.FullName, Url(LoginUrl)),
                relatedEntityId: null);

        /// <summary>
        /// Welcome for a freshly created Identity account. Accounts are not subscribers
        /// yet, so this is email-only; the in-app row appears when the account is linked
        /// to a subscriber (same dedupe key, so the mailbox is not written twice).
        /// </summary>
        public Task WelcomeAccountAsync(string name, string? email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return Task.CompletedTask;

            var culture = EmailTemplates.NormalizeCulture(_settings.DefaultCulture);
            return EnqueueAsync(
                EmailTemplates.WelcomeKind,
                WelcomeKey(email),
                email,
                culture,
                EmailTemplates.Welcome(culture, name, Url(LoginUrl)),
                relatedEntityId: null);
        }

        /// <summary>Approval notification uses the linked account created by the same transaction.</summary>
        public Task MembershipApprovedAsync(SubscriberDto subscriber, DateTime startDate, DateTime endDate) =>
            DispatchAsync(
                subscriber,
                EmailTemplates.MembershipApprovedKind,
                $"membership:{subscriber.ApplicationUserId}:approved:{startDate:o}:{endDate:o}",
                MemberNotificationKindDto.MembershipApproved,
                SubscriptionsUrl,
                EmailTemplates.MembershipApproved(
                    ResolveCulture(subscriber), subscriber.FullName, startDate, endDate, Url(SubscriptionsUrl)),
                relatedEntityId: subscriber.Id);

        /// <summary>
        /// Rejection happens before a Subscriber exists, so the member inbox row cannot
        /// be written yet. The decision is delivered by e-mail and shown on the profile.
        /// </summary>
        public Task MembershipRejectedAsync(
            Guid requestId,
            string name,
            string email,
            string? reason,
            string? culture = null)
        {
            if (string.IsNullOrWhiteSpace(email))
                return Task.CompletedTask;

            var resolvedCulture = EmailTemplates.NormalizeCulture(
                string.IsNullOrWhiteSpace(culture) ? _settings.DefaultCulture : culture);
            return EnqueueAsync(
                EmailTemplates.MembershipRejectedKind,
                $"membership:{requestId}:rejected",
                email,
                resolvedCulture,
                EmailTemplates.MembershipRejected(
                    resolvedCulture, name, reason, Url(MembershipUrl)),
                relatedEntityId: requestId);
        }

        public Task RentalCreatedAsync(
            SubscriberDto subscriber,
            Guid rentalId,
            Guid bookCopyId,
            string bookTitle,
            int copySerial,
            DateTime dueDate) =>
            DispatchAsync(
                subscriber,
                EmailTemplates.RentalCreatedKind,
                $"rental:{rentalId}:{bookCopyId}:created",
                MemberNotificationKindDto.RentalCreated,
                RentalsUrl,
                EmailTemplates.RentalCreated(
                    ResolveCulture(subscriber), subscriber.FullName, bookTitle, CopyLabel(copySerial), dueDate, Url(RentalsUrl)),
                relatedEntityId: rentalId,
                bookTitle: bookTitle,
                days: DaysUntil(dueDate));

        public Task RentalApprovedAsync(
            SubscriberDto subscriber,
            Guid rentalId,
            Guid bookCopyId,
            string bookTitle,
            int copySerial,
            DateTime dueDate) =>
            DispatchAsync(
                subscriber,
                EmailTemplates.RentalApprovedKind,
                $"rental:{rentalId}:{bookCopyId}:approved",
                MemberNotificationKindDto.RentalApproved,
                RentalsUrl,
                EmailTemplates.RentalApproved(
                    ResolveCulture(subscriber), subscriber.FullName, bookTitle, CopyLabel(copySerial), dueDate, Url(RentalsUrl)),
                relatedEntityId: rentalId,
                bookTitle: bookTitle,
                days: DaysUntil(dueDate));

        public Task RentalRejectedAsync(
            SubscriberDto subscriber,
            Guid requestId,
            string bookTitle,
            string? reason) =>
            DispatchAsync(
                subscriber,
                EmailTemplates.RentalRejectedKind,
                $"request:{requestId}:rejected",
                MemberNotificationKindDto.RentalRejected,
                RentalsUrl,
                EmailTemplates.RentalRejected(
                    ResolveCulture(subscriber), subscriber.FullName, bookTitle, reason, Url(RentalsUrl)),
                relatedEntityId: requestId,
                bookTitle: bookTitle);

        public Task RentalCancelledAsync(
            SubscriberDto subscriber,
            Guid requestId,
            string bookTitle) =>
            DispatchAsync(
                subscriber,
                EmailTemplates.RentalCancelledKind,
                $"request:{requestId}:cancelled",
                MemberNotificationKindDto.RentalCancelled,
                RentalsUrl,
                EmailTemplates.RentalCancelled(
                    ResolveCulture(subscriber), subscriber.FullName, bookTitle, Url(RentalsUrl)),
                relatedEntityId: requestId,
                bookTitle: bookTitle);

        public Task RentalReturnedAsync(
            SubscriberDto subscriber,
            Guid rentalId,
            Guid bookCopyId,
            string bookTitle,
            DateTime returnedOn,
            decimal fine) =>
            DispatchAsync(
                subscriber,
                EmailTemplates.RentalReturnedKind,
                $"rental:{rentalId}:{bookCopyId}:returned",
                MemberNotificationKindDto.RentalReturned,
                RentalsUrl,
                EmailTemplates.RentalReturned(
                    ResolveCulture(subscriber), subscriber.FullName, bookTitle, returnedOn, fine, Currency, Url(RentalsUrl)),
                relatedEntityId: rentalId,
                bookTitle: bookTitle,
                amount: fine,
                currency: Currency);

        public Task RentalExtendedAsync(
            SubscriberDto subscriber,
            Guid rentalId,
            Guid bookCopyId,
            string bookTitle,
            DateTime newEndDate) =>
            DispatchAsync(
                subscriber,
                EmailTemplates.RentalExtendedKind,
                $"rental:{rentalId}:{bookCopyId}:extended:{newEndDate:o}",
                MemberNotificationKindDto.RentalExtended,
                RentalsUrl,
                EmailTemplates.RentalExtended(
                    ResolveCulture(subscriber), subscriber.FullName, bookTitle, newEndDate, Url(RentalsUrl)),
                relatedEntityId: rentalId,
                bookTitle: bookTitle);

        public Task SubscriptionRenewedAsync(
            SubscriberDto subscriber,
            SubscriptionDto subscription,
            int renewedDays,
            string? requestCulture = null) =>
            DispatchAsync(
                subscriber,
                EmailTemplates.RenewedKind,
                $"sub:{subscription.Id}:renewed:{subscription.EndDate:o}",
                MemberNotificationKindDto.SubscriptionRenewed,
                SubscriptionsUrl,
                EmailTemplates.SubscriptionRenewed(
                    ResolveCulture(subscriber, requestCulture), subscriber.FullName,
                    subscription.StartDate, subscription.EndDate, renewedDays),
                relatedEntityId: subscription.Id,
                days: renewedDays,
                requestCulture: requestCulture);

        public Task SubscriptionExpiringAsync(
            SubscriberDto subscriber,
            SubscriptionDto subscription,
            int stageDays) =>
            DispatchAsync(
                subscriber,
                EmailTemplates.ExpiryKind,
                $"sub:{subscription.Id}:{stageDays}",
                MemberNotificationKindDto.SubscriptionExpiring,
                SubscriptionsUrl,
                EmailTemplates.SubscriptionExpiring(
                    ResolveCulture(subscriber), subscriber.FullName,
                    subscription.EndDate, stageDays, Url(SubscriptionsUrl)),
                relatedEntityId: subscription.Id,
                days: stageDays);

        public Task OverdueAsync(
            SubscriberDto subscriber,
            Guid rentalId,
            Guid bookCopyId,
            string bookTitle,
            int copySerial,
            DateTime dueDate,
            int daysOverdue) =>
            DispatchAsync(
                subscriber,
                EmailTemplates.OverdueKind,
                $"overdue:{rentalId}:{bookCopyId}",
                MemberNotificationKindDto.RentalOverdue,
                RentalsUrl,
                EmailTemplates.Overdue(
                    ResolveCulture(subscriber), subscriber.FullName, bookTitle,
                    copySerial, dueDate, daysOverdue, Url(RentalsUrl)),
                relatedEntityId: rentalId,
                bookTitle: bookTitle,
                days: daysOverdue);

        public Task FineAppliedAsync(
            SubscriberDto subscriber,
            Guid rentalId,
            Guid bookCopyId,
            string bookTitle,
            int daysOverdue,
            decimal amount) =>
            DispatchAsync(
                subscriber,
                EmailTemplates.FineKind,
                $"fine:{rentalId}:{bookCopyId}",
                MemberNotificationKindDto.FineApplied,
                RentalsUrl,
                EmailTemplates.FineApplied(
                    ResolveCulture(subscriber), subscriber.FullName, bookTitle,
                    daysOverdue, amount, Currency, Url(RentalsUrl)),
                relatedEntityId: rentalId,
                bookTitle: bookTitle,
                days: daysOverdue,
                amount: amount,
                currency: Currency);

        /// <summary>
        /// Subscriber preference first, then an explicit request-culture hint, then the
        /// configured default. Background jobs pass no hint because they have no request.
        /// </summary>
        public string ResolveCulture(SubscriberDto subscriber, string? requestCulture = null)
        {
            if (!string.IsNullOrWhiteSpace(subscriber.PreferredCulture))
                return EmailTemplates.NormalizeCulture(subscriber.PreferredCulture);

            if (!string.IsNullOrWhiteSpace(requestCulture))
                return EmailTemplates.NormalizeCulture(requestCulture);

            return EmailTemplates.NormalizeCulture(_settings.DefaultCulture);
        }

        private string Currency =>
            string.IsNullOrWhiteSpace(_fineSettings.Currency) ? "USD" : _fineSettings.Currency;

        private async Task DispatchAsync(
            SubscriberDto subscriber,
            string templateKind,
            string dedupeKey,
            MemberNotificationKindDto inAppKind,
            string targetPath,
            EmailContent content,
            Guid? relatedEntityId,
            string? bookTitle = null,
            int? days = null,
            decimal? amount = null,
            string? currency = null,
            string? requestCulture = null)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(subscriber.ApplicationUserId))
                {
                    var saved = await _memberNotifications.UpsertAsync(new MemberNotificationCommand
                    {
                        SubscriberId = subscriber.Id,
                        ApplicationUserId = subscriber.ApplicationUserId,
                        Kind = inAppKind,
                        DedupeKey = dedupeKey,
                        BookTitle = bookTitle,
                        Days = days,
                        Amount = amount,
                        Currency = currency,
                        TargetUrl = targetPath
                    });

                    if (!saved.IsSuccess)
                    {
                        _logger.LogWarning(
                            "Failed to store member notification {Key}: {Error}",
                            dedupeKey,
                            saved.Error?.Message);
                    }
                }

                if (string.IsNullOrWhiteSpace(subscriber.Email))
                {
                    _logger.LogDebug("No email address for subscriber {SubscriberId}; skipping {Kind}", subscriber.Id, templateKind);
                    return;
                }

                await EnqueueAsync(
                    templateKind,
                    dedupeKey,
                    subscriber.Email,
                    ResolveCulture(subscriber, requestCulture),
                    content,
                    relatedEntityId);
            }
            catch (Exception ex)
            {
                // Notification failures must never roll back the business action.
                _logger.LogError(ex, "Member notification {Kind} failed for subscriber {SubscriberId}", templateKind, subscriber.Id);
            }
        }

        private async Task EnqueueAsync(
            string templateKind,
            string dedupeKey,
            string email,
            string culture,
            EmailContent content,
            Guid? relatedEntityId)
        {
            try
            {
                var queued = await _outbox.EnqueueAsync(new EmailOutboxCommand
                {
                    Kind = templateKind,
                    DedupeKey = dedupeKey,
                    ToEmail = email,
                    Subject = content.Subject,
                    HtmlBody = content.HtmlBody,
                    TextBody = content.TextBody,
                    Culture = culture,
                    RelatedEntityId = relatedEntityId
                });

                if (!queued.IsSuccess)
                {
                    _logger.LogWarning(
                        "Failed to queue {Kind} email to {Email}: {Error}",
                        templateKind,
                        email,
                        queued.Error?.Message);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to queue {Kind} email to {Email}", templateKind, email);
            }
        }

        private static string WelcomeKey(string? email) =>
            $"welcome:{(email ?? string.Empty).Trim().ToLowerInvariant()}";

        private static string CopyLabel(int serial) =>
            serial > 0 ? $"#{serial}" : string.Empty;

        private static int? DaysUntil(DateTime dueDate) =>
            Math.Max(0, (int)Math.Ceiling((dueDate.Date - DateTime.UtcNow.Date).TotalDays));

        private string Url(string path)
        {
            var baseUrl = string.IsNullOrWhiteSpace(_settings.BaseUrl)
                ? "http://localhost:5128"
                : _settings.BaseUrl.TrimEnd('/');
            return $"{baseUrl}{path}";
        }
    }
}
