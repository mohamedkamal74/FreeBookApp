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
    /// split and the flash wording in one place; renew delegates to the shared
    /// renewal service and reports how many days were added.
    /// </summary>
    public sealed class SubscriptionAdminService
    {
        private readonly ISubscriptionRepository _subscriptions;
        private readonly IServiceRepository<SubscriberDto, SubscriberCommand> _subscribers;
        private readonly SubscriptionRenewalService _renewalService;
        private readonly FlashPresenter _feedback;
        private readonly SubscriptionErrorMessageLocalizer _messages;

        public SubscriptionAdminService(
            ISubscriptionRepository subscriptions,
            IServiceRepository<SubscriberDto, SubscriberCommand> subscribers,
            SubscriptionRenewalService renewalService,
            FlashPresenter feedback,
            SubscriptionErrorMessageLocalizer messages)
        {
            _subscriptions = subscriptions;
            _subscribers = subscribers;
            _renewalService = renewalService;
            _feedback = feedback;
            _messages = messages;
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

        public async Task SaveAsync(NewSubscription? input, string? adminUserId)
        {
            // The action used to redirect without a message when no user claim was
            // available; keep that silent path.
            if (adminUserId is null)
                return;

            var isUpdate = IsUpdate(input?.SubscriptionId);
            var result = await EvaluateSaveAsync(input, adminUserId);

            if (result.IsSuccess)
            {
                _feedback.Success(
                    isUpdate ? "lbUpdate" : "lbSave",
                    isUpdate ? "lbMsgUpdatedOk" : "lbMsgSavedOk");
                return;
            }

            _feedback.Failure(
                result,
                isUpdate ? "lbNotUpdate" : "lbNotSave",
                code => _messages.Save(
                    code,
                    isUpdate ? "lbMsgNotUpdatedOk" : "lbMsgNotSavedOk"));
        }

        public async Task<Result> DeleteAsync(Guid subscriptionId) =>
            await _subscriptions.DeleteAsync(subscriptionId);

        public async Task RenewAsync(Guid subscriberId, string? adminUserId, string? culture)
        {
            if (adminUserId is null)
                return;

            var result = await EvaluateRenewAsync(subscriberId, adminUserId, culture);
            if (result.IsSuccess)
            {
                _feedback.SuccessMessage(
                    "lbRenewSubscription",
                    _messages.RenewalConfirmation(result.Value));
                return;
            }

            _feedback.Failure(result, "lbNotSave", _messages.Renewal);
        }

        /// <returns>True when a subscription was created, false when one was updated.</returns>
        private async Task<Result<bool>> EvaluateSaveAsync(NewSubscription? input, string adminUserId)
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

            if (!IsUpdate(input.SubscriptionId))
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

        /// <returns>The number of days added by the renewal.</returns>
        private async Task<Result<int>> EvaluateRenewAsync(Guid subscriberId, string? adminUserId, string? culture)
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

        private static bool IsUpdate(string? id) =>
            !string.IsNullOrWhiteSpace(id) && id != Guid.Empty.ToString();
    }
}
