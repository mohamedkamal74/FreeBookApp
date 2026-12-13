using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Infrastructure.Common;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.AspNetCore.Identity;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Use cases for the admin subscribers screen: read-model assembly, eligibility
    /// of the optional Identity link, save, blacklist toggle and delete.
    /// </summary>
    public sealed class SubscriberAdminService
    {
        private const string EligibleRole = "User";

        private readonly ISubscriberRepository _subscribers;
        private readonly IServiceRepository<AreaDto, AreaCommand> _areas;
        private readonly IServiceRepository<GovernorateDto, GovernorateCommand> _governorates;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IMemberNotificationService _notifications;
        private readonly FlashPresenter _feedback;
        private readonly SubscriberErrorMessageLocalizer _messages;

        public SubscriberAdminService(
            ISubscriberRepository subscribers,
            IServiceRepository<AreaDto, AreaCommand> areas,
            IServiceRepository<GovernorateDto, GovernorateCommand> governorates,
            UserManager<ApplicationUser> userManager,
            IMemberNotificationService notifications,
            FlashPresenter feedback,
            SubscriberErrorMessageLocalizer messages)
        {
            _subscribers = subscribers;
            _areas = areas;
            _governorates = governorates;
            _userManager = userManager;
            _notifications = notifications;
            _feedback = feedback;
            _messages = messages;
        }

        public async Task<SubscriberViewModel> GetPageAsync(string? filter = null)
        {
            var model = new SubscriberViewModel();
            await PopulateAsync(model, filter);
            return model;
        }

        /// <summary>
        /// Fills the list/combo properties while keeping any values already bound
        /// to <see cref="SubscriberViewModel.NewSubscriber"/> (invalid-form redisplay).
        /// </summary>
        public async Task PopulateAsync(SubscriberViewModel model, string? filter = null)
        {
            var subscribersResult = await _subscribers.GetFilteredAsync(filter);
            var areasResult = await _areas.GetAllAsync();
            var governoratesResult = await _governorates.GetAllAsync();
            var users = await _userManager.GetUsersInRoleAsync(EligibleRole);

            model.Subscribers = subscribersResult.IsSuccess
                ? subscribersResult.Value ?? new List<SubscriberDto>()
                : new List<SubscriberDto>();
            model.Areas = areasResult.IsSuccess
                ? areasResult.Value ?? new List<AreaDto>()
                : new List<AreaDto>();
            model.Governorates = governoratesResult.IsSuccess
                ? governoratesResult.Value ?? new List<GovernorateDto>()
                : new List<GovernorateDto>();
            model.ApplicationUsers = users
                .Select(SubscriberMapping.ToUserDto)
                .OrderBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// Saves and reports the outcome. The create/update split decides the flash
        /// titles and fallback messages, so it is derived here instead of in the
        /// controller.
        /// </summary>
        public async Task SaveAsync(NewSubscriber? input)
        {
            var isUpdate = IsUpdate(input?.SubscriberId);
            var result = await EvaluateSaveAsync(input);

            if (result.IsSuccess)
            {
                var created = result.Value;
                _feedback.Success(
                    created ? "lbSave" : "lbUpdate",
                    created ? "lbMsgSavedOk" : "lbMsgUpdatedOk");
                return;
            }

            _feedback.Failure(
                result,
                isUpdate ? "lbNotUpdate" : "lbNotSave",
                code => _messages.Save(
                    code,
                    isUpdate ? "lbMsgNotUpdatedOk" : "lbMsgNotSavedOk"));
        }

        /// <returns>True when a subscriber was created, false when one was updated.</returns>
        private async Task<Result<bool>> EvaluateSaveAsync(NewSubscriber? input)
        {
            if (input is null)
                return Result.Failure<bool>(ErrorCodes.InvalidRequest, "Invalid subscriber");

            var selectedUserId = string.IsNullOrWhiteSpace(input.ApplicationUserId)
                ? null
                : input.ApplicationUserId;

            if (selectedUserId is not null)
            {
                var eligibleUsers = await _userManager.GetUsersInRoleAsync(EligibleRole);
                if (!eligibleUsers.Any(u => u.Id == selectedUserId))
                    return Result.Failure<bool>(ErrorCodes.UserNotEligible, "User is not eligible");
            }

            var command = SubscriberMapping.ToCommand(input);

            if (!IsUpdate(input.SubscriberId))
            {
                var created = await _subscribers.SaveAsync(command);
                if (!created.IsSuccess)
                    return Result.Failure<bool>(created.Error!);

                var saved = await _subscribers.FindByEmailAsync(command.Email);
                if (saved.IsSuccess && saved.Value is not null)
                    await _notifications.WelcomeAsync(saved.Value);

                return Result.Success(true);
            }

            if (!Guid.TryParse(input.SubscriberId, out var subscriberId))
                return Result.Failure<bool>(ErrorCodes.InvalidRequest, "Invalid subscriber id");

            var existing = await _subscribers.FindByIdAsync(subscriberId);
            if (!existing.IsSuccess || existing.Value is null)
                return Result.Failure<bool>(ErrorCodes.NotFound, "Subscriber not found");

            var updated = await _subscribers.SaveAsync(command, existing.Value.Id);
            return updated.IsSuccess
                ? Result.Success(false)
                : Result.Failure<bool>(updated.Error!);
        }

        public async Task<Result> ToggleBlacklistAsync(Guid subscriberId)
        {
            var existing = await _subscribers.FindByIdAsync(subscriberId);
            if (!existing.IsSuccess || existing.Value is null)
                return Result.Failure(ErrorCodes.NotFound, "Subscriber not found");

            var command = SubscriberMapping.ToCommand(existing.Value);
            command.IsBlackListed = !existing.Value.IsBlackListed;
            return await _subscribers.SaveAsync(command, existing.Value.Id);
        }

        public async Task<Result> DeleteAsync(Guid subscriberId) =>
            await _subscribers.DeleteAsync(subscriberId);

        private static bool IsUpdate(string? id) =>
            !string.IsNullOrWhiteSpace(id) && id != Guid.Empty.ToString();
    }
}
