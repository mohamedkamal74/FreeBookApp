using System;
using System.Threading.Tasks;
using Infrastructure.Common;
using Infrastructure.ViewModel;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Single write path for member-facing events. Every event persists an in-app row
    /// (when the subscriber has a linked account) and queues a localized email, so the
    /// member inbox and the mailbox never disagree. Delivery is best effort: a mail or
    /// persistence failure is logged and never breaks the rental/renewal that triggered it.
    /// </summary>
    public interface IMemberNotificationService
    {
        Task WelcomeAsync(SubscriberDto subscriber);
        Task WelcomeAccountAsync(string name, string? email);
        Task MembershipApprovedAsync(SubscriberDto subscriber, DateTime startDate, DateTime endDate);
        Task MembershipRejectedAsync(Guid requestId, string name, string email, string? reason, string? culture = null);
        Task RentalCreatedAsync(SubscriberDto subscriber, Guid rentalId, Guid bookCopyId, string bookTitle, int copySerial, DateTime dueDate);
        Task RentalApprovedAsync(SubscriberDto subscriber, Guid rentalId, Guid bookCopyId, string bookTitle, int copySerial, DateTime dueDate);
        Task RentalRejectedAsync(SubscriberDto subscriber, Guid requestId, string bookTitle, string? reason);
        Task RentalCancelledAsync(SubscriberDto subscriber, Guid requestId, string bookTitle);
        Task RentalReturnedAsync(SubscriberDto subscriber, Guid rentalId, Guid bookCopyId, string bookTitle, DateTime returnedOn, decimal fine);
        Task RentalExtendedAsync(SubscriberDto subscriber, Guid rentalId, Guid bookCopyId, string bookTitle, DateTime newEndDate);
        Task SubscriptionRenewedAsync(SubscriberDto subscriber, SubscriptionDto subscription, int renewedDays, string? requestCulture = null);
        Task SubscriptionExpiringAsync(SubscriberDto subscriber, SubscriptionDto subscription, int stageDays);
        Task OverdueAsync(SubscriberDto subscriber, Guid rentalId, Guid bookCopyId, string bookTitle, int copySerial, DateTime dueDate, int daysOverdue);
        Task FineAppliedAsync(SubscriberDto subscriber, Guid rentalId, Guid bookCopyId, string bookTitle, int daysOverdue, decimal amount);
        string ResolveCulture(SubscriberDto subscriber, string? requestCulture = null);
    }
}
