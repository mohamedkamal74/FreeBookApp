using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FreeBook.Services;
using Infrastructure.Common;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Use cases for the admin subscriptions screen. Save keeps the create/update
    /// split in one place; renew delegates to the shared renewal service and
    /// returns the number of days added so the controller only formats the message.
    /// </summary>
    public sealed class SubscriptionAdminService
    {
        private readonly ISubscriptionRepository _subscriptions;
        private readonly IServiceRepository<SubscriberDto, SubscriberCommand> _subscribers;
        private readonly SubscriptionRenewalService _renewalService;

        public SubscriptionAdminService(
            ISubscriptionRepository subscriptions,
            IServiceRepository<SubscriberDto, SubscriberCommand> subscribers,
            SubscriptionRenewalService renewalService)
        {
            _subscriptions = subscriptions;
            _subscribers = subscribers;
            _renewalService = renewalService;
        }

        public async Task<SubscriptionViewModel> GetPageAsync(string? filter = null)
        {
            var subscriptionsResult = await _subscriptions.GetFilteredAsync(filter);
            var subscribersResult = await _subscribers.GetAllAsync();

            return new SubscriptionViewModel
            {
                Subscriptions = subscriptionsResult.IsSuccess
                    ? subscriptionsResult.Value ?? new List<SubscriptionDto>()
                    : new List<SubscriptionDto>(),
                Subscribers = subscribersResult.IsSuccess
                    ? subscribersResult.Value ?? new List<SubscriberDto>()
                    : new List<SubscriberDto>(),
                NewSubscription = new NewSubscription()
            };
        }

        /// <returns>True when a subscription was created, false when one was updated.</returns>
        public async Task<Result<bool>> SaveAsync(NewSubscription input, string? adminUserId)
        {
            if (input is null)
                return Result.Failure<bool>(ErrorCodes.InvalidRequest, "Invalid subscription");

            var command = new SubscriptionCommand
            {
                SubscriberId = input.SubscriberId,
                StartDate = input.StartDate,
                EndDate = input.EndDate,
                CreatedById = adminUserId
            };

            var isUpdate = !string.IsNullOrWhiteSpace(input.SubscriptionId) &&
                input.SubscriptionId != Guid.Empty.ToString();

            if (!isUpdate)
            {
                var created = await _subscriptions.SaveAsync(command);
                return created.IsSuccess
                    ? Result.Success(true)
                    : Result.Failure<bool>(created.Error!);
            }

            if (!Guid.TryParse(input.SubscriptionId, out var subscriptionId))
                return Result.Failure<bool>(ErrorCodes.InvalidRequest, "Invalid subscription id");

            var existing = await _subscriptions.FindByIdAsync(subscriptionId);
            if (!existing.IsSuccess || existing.Value is null)
                return Result.Failure<bool>(ErrorCodes.NotFound, "Subscription not found");

            var updated = await _subscriptions.SaveAsync(command, existing.Value.Id);
            return updated.IsSuccess
                ? Result.Success(false)
                : Result.Failure<bool>(updated.Error!);
        }

        public async Task<Result> DeleteAsync(Guid subscriptionId) =>
            await _subscriptions.DeleteAsync(subscriptionId);

        /// <returns>The number of days added by the renewal.</returns>
        public async Task<Result<int>> RenewAsync(Guid subscriberId, string? adminUserId, string? culture)
        {
            if (string.IsNullOrWhiteSpace(adminUserId))
                return Result.Failure<int>(ErrorCodes.UserRequired, "An admin user is required");

            var result = await _renewalService.RenewAsync(subscriberId, adminUserId, culture);
            if (!result.IsSuccess || result.Value is null)
                return Result.Failure<int>(result.Error!);

            var days = Math.Max(
                1,
                (int)Math.Round((result.Value.EndDate - result.Value.StartDate).TotalDays));
            return Result.Success(days);
        }
    }
}
