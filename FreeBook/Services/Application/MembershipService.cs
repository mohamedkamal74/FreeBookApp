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
    /// Use cases for self-service membership applications and the admin review queue.
    /// Controllers supply the signed-in identity; this service enforces ownership,
    /// duplicate submissions and the notification that follows a decision.
    /// </summary>
    public sealed class MembershipService
    {
        private readonly IMembershipRequestRepository _requests;
        private readonly IServiceRepository<SubscriberDto, SubscriberCommand> _subscribers;
        private readonly ISubscriptionRepository _subscriptions;
        private readonly IServiceRepository<AreaDto, AreaCommand> _areas;
        private readonly IServiceRepository<GovernorateDto, GovernorateCommand> _governorates;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IMemberNotificationService _notifications;

        public MembershipService(
            IMembershipRequestRepository requests,
            IServiceRepository<SubscriberDto, SubscriberCommand> subscribers,
            ISubscriptionRepository subscriptions,
            IServiceRepository<AreaDto, AreaCommand> areas,
            IServiceRepository<GovernorateDto, GovernorateCommand> governorates,
            UserManager<ApplicationUser> userManager,
            IMemberNotificationService notifications)
        {
            _requests = requests;
            _subscribers = subscribers;
            _subscriptions = subscriptions;
            _areas = areas;
            _governorates = governorates;
            _userManager = userManager;
            _notifications = notifications;
        }

        public async Task<MemberMembershipViewModel> GetMemberPageAsync(string userId)
        {
            var existing = await GetLatestAsync(userId);
            var status = await ResolveStatusAsync(userId, existing);
            var form = existing is not null
                ? MembershipRequestForm.FromDto(existing)
                : await PrefillAsync(userId);

            return new MemberMembershipViewModel
            {
                Request = form,
                Existing = existing,
                Areas = await LoadAsync(_areas.GetAllAsync(), x => x.Value ?? new List<AreaDto>()),
                Governorates = await LoadAsync(_governorates.GetAllAsync(), x => x.Value ?? new List<GovernorateDto>()),
                State = status.State,
                RejectionReason = status.RejectionReason
            };
        }

        public async Task<MemberMembershipStatus> GetStatusAsync(string userId)
        {
            var request = await GetLatestAsync(userId);
            return await ResolveStatusAsync(userId, request);
        }

        public async Task<Result> SubmitAsync(string userId, MembershipRequestForm? input)
        {
            if (input is null)
                return Result.Failure(ErrorCodes.InvalidRequest, "Membership request is required");

            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return Result.Failure(ErrorCodes.UserNotFound, "User not found");

            if (await FindSubscriberAsync(userId) is not null)
                return Result.Failure(ErrorCodes.UserAlreadyLinked, "User already has a membership");

            if (!ValidBirthDateAttribute.IsValidDate(input.DateOfBirth))
                return Result.Failure(ErrorCodes.InvalidBirthDate, "Date of birth is invalid");

            var governorates = await LoadAsync(
                _governorates.GetAllAsync(),
                x => x.Value ?? new List<GovernorateDto>());
            if (governorates.All(x => x.Id != input.GovernorateId))
                return Result.Failure(ErrorCodes.InvalidRequest, "Governorate not found");

            var areas = await LoadAsync(
                _areas.GetAllAsync(),
                x => x.Value ?? new List<AreaDto>());
            var area = areas.FirstOrDefault(x => x.Id == input.AreaId);
            if (area is null || area.GovernorateId != input.GovernorateId)
                return Result.Failure(ErrorCodes.InvalidRequest, "Area does not belong to the selected governorate");

            return await _requests.SaveAsync(new MembershipRequestCommand
            {
                ApplicationUserId = userId,
                FirstName = input.FirstName?.Trim() ?? string.Empty,
                LastName = input.LastName?.Trim() ?? string.Empty,
                DateOfBirth = input.DateOfBirth,
                NationalId = input.NationalId?.Trim() ?? string.Empty,
                MobileNumber = input.MobileNumber?.Trim() ?? string.Empty,
                HasWhatsApp = input.HasWhatsApp,
                // The login e-mail is the verified contact address; the form must not
                // be able to redirect membership mail to someone else's inbox.
                Email = user.Email?.Trim() ?? string.Empty,
                GovernorateId = input.GovernorateId,
                AreaId = input.AreaId,
                Address = input.Address,
                PreferredCulture = System.Globalization.CultureInfo.CurrentUICulture.Name
            });
        }

        public async Task<AdminMembershipRequestsViewModel> GetAdminPageAsync(
            MembershipRequestStatusDto? status = null)
        {
            var result = status is null
                ? await _requests.GetAllAsync()
                : await _requests.GetByStatusAsync(status.Value);

            return new AdminMembershipRequestsViewModel
            {
                Requests = result?.IsSuccess == true
                    ? result.Value ?? new List<MembershipRequestDto>()
                    : new List<MembershipRequestDto>(),
                Status = status
            };
        }

        public async Task<Result> ApproveAsync(
            Guid requestId,
            MembershipApprovalCommand? command,
            string? adminUserId)
        {
            var input = command ?? new MembershipApprovalCommand();
            input.ReviewedById = adminUserId;
            var result = await _requests.ApproveAsync(requestId, input);
            if (!result.IsSuccess || result.Value is null)
                return result;

            var subscriber = result.Value;
            await _notifications.MembershipApprovedAsync(
                subscriber, input.StartDate.Date, input.EndDate.Date);
            return Result.Success();
        }

        public async Task<Result> RejectAsync(
            Guid requestId,
            MembershipRejectionCommand? command,
            string? adminUserId)
        {
            var requestResult = await _requests.FindByIdAsync(requestId);
            if (!requestResult.IsSuccess || requestResult.Value is null)
                return Result.Failure(ErrorCodes.NotFound, "Membership request not found");

            var request = requestResult.Value;
            var input = command ?? new MembershipRejectionCommand();
            input.ReviewedById = adminUserId;
            var result = await _requests.RejectAsync(requestId, input);
            if (!result.IsSuccess)
                return result;

            await _notifications.MembershipRejectedAsync(
                request.Id,
                request.FullName,
                request.Email,
                input.Reason,
                request.PreferredCulture);
            return Result.Success();
        }

        private async Task<MembershipRequestDto?> GetLatestAsync(string userId)
        {
            var result = await _requests.GetLatestByUserIdAsync(userId);
            return result?.IsSuccess == true ? result.Value : null;
        }

        private async Task<MemberMembershipStatus> ResolveStatusAsync(
            string userId,
            MembershipRequestDto? request)
        {
            var subscriber = await FindSubscriberAsync(userId);
            if (subscriber is not null)
            {
                var subscriptions = await _subscriptions.GetBySubscriberAsync(subscriber.Id);
                var hasActive = (subscriptions.IsSuccess ? subscriptions.Value : null)?.Any(x => x.IsActive) == true;
                return new MemberMembershipStatus(
                    hasActive ? MemberMembershipState.Active : MemberMembershipState.ApprovedInactive,
                    null);
            }

            return request?.Status switch
            {
                MembershipRequestStatusDto.Pending => new MemberMembershipStatus(MemberMembershipState.Pending, null),
                MembershipRequestStatusDto.Rejected => new MemberMembershipStatus(
                    MemberMembershipState.Rejected, request.RejectionReason),
                MembershipRequestStatusDto.Approved => new MemberMembershipStatus(
                    MemberMembershipState.ApprovedInactive, null),
                _ => new MemberMembershipStatus(MemberMembershipState.None, null)
            };
        }

        private async Task<MembershipRequestForm> PrefillAsync(string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            var fullName = user?.Name ?? user?.Email ?? string.Empty;
            var parts = fullName.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);

            return new MembershipRequestForm
            {
                FirstName = parts.Length > 0 ? parts[0] : "Bookify",
                LastName = parts.Length > 1 ? parts[1] : "Member",
                Email = user?.Email ?? string.Empty,
                DateOfBirth = DateTime.UtcNow.Date.AddYears(-18)
            };
        }

        private async Task<SubscriberDto?> FindSubscriberAsync(string userId)
        {
            var result = await _subscribers.GetAllAsync();
            return result?.IsSuccess == true
                ? (result.Value ?? new List<SubscriberDto>())
                    .FirstOrDefault(x => x.ApplicationUserId == userId)
                : null;
        }

        private static async Task<List<T>> LoadAsync<T>(
            Task<Result<List<T>>> task,
            Func<Result<List<T>>, List<T>> select)
        {
            var result = await task;
            return result.IsSuccess ? select(result) : new List<T>();
        }
    }
}
