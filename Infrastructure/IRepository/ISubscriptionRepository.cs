using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Infrastructure.Common;
using Infrastructure.ViewModel;

namespace Infrastructure.IRepository
{
    public interface ISubscriptionRepository : IServiceRepository<SubscriptionDto, SubscriptionCommand>
    {
        Task<Result<List<SubscriptionDto>>> GetExpiringSubscriptionsAsync(int days);
        Task<Result<List<SubscriptionDto>>> GetBySubscriberAsync(Guid subscriberId);
        Task<Result<List<SubscriptionDto>>> GetActiveSubscriptionsAsync();
        Task<Result<List<SubscriptionDto>>> GetFilteredAsync(string? filter);

        /// <summary>
        /// Renews the subscriber's latest subscription by creating a new Subscription row
        /// that extends from the latest EndDate (or UtcNow if none exists) by the given periodDays.
        /// Also creates a PaymentIntent record for the renewal.
        /// </summary>
        Task<Result<SubscriptionDto>> RenewAsync(Guid subscriberId, string createdById, int periodDays, decimal amount, string currency = "USD", string provider = "Manual");
    }
}
