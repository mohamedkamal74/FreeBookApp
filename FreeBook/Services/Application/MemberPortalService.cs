using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using FreeBook.Services;
using Infrastructure.Common;
using Infrastructure.Common.Configuration;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Options;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Self-service use cases for the signed-in member. Every operation is scoped to
    /// the Identity user id supplied by the controller; repositories still enforce
    /// the membership link.
    /// </summary>
    public sealed class MemberPortalService
    {
        private const string DateFormat = "yyyy-MM-dd";

        private readonly IPublicHomeQueryService _publicHomeQueries;
        private readonly IRentalRequestRepository _rentalRequests;
        private readonly IRentalRepository _rentals;
        private readonly ISubscriptionRepository _subscriptions;
        private readonly IServiceRepository<SubscriberDto, SubscriberCommand> _subscribers;
        private readonly SubscriptionRenewalService _renewalService;
        private readonly IMemberNotificationService _notifications;
        private readonly MembershipService _membership;
        private readonly SubscriptionSettings _settings;

        public MemberPortalService(
            IPublicHomeQueryService publicHomeQueries,
            IRentalRequestRepository rentalRequests,
            IRentalRepository rentals,
            ISubscriptionRepository subscriptions,
            IServiceRepository<SubscriberDto, SubscriberCommand> subscribers,
            SubscriptionRenewalService renewalService,
            IMemberNotificationService notifications,
            MembershipService membership,
            IOptions<SubscriptionSettings> settings)
        {
            _publicHomeQueries = publicHomeQueries;
            _rentalRequests = rentalRequests;
            _rentals = rentals;
            _subscriptions = subscriptions;
            _subscribers = subscribers;
            _renewalService = renewalService;
            _notifications = notifications;
            _membership = membership;
            _settings = settings.Value;
        }

        public async Task<MemberOrdersViewModel> GetOrdersAsync(
            string userId,
            Guid? selectedBookId,
            CatalogQuery? query = null)
        {
            var normalized = (query ?? new CatalogQuery()).Normalize();
            var booksResult = await _publicHomeQueries.GetCatalogAsync(normalized);
            var requestsResult = await _rentalRequests.GetByApplicationUserIdAsync(userId);
            var membership = await _membership.GetStatusAsync(userId);

            var catalog = booksResult.IsSuccess && booksResult.Value is not null
                ? booksResult.Value
                : new CatalogPageDto { Page = normalized.Page, PageSize = normalized.PageSize };
            normalized.Page = catalog.Page;

            return new MemberOrdersViewModel
            {
                Catalog = catalog,
                Query = normalized,
                Requests = requestsResult.IsSuccess
                    ? requestsResult.Value ?? new List<RentalRequestDto>()
                    : new List<RentalRequestDto>(),
                SelectedBookId = selectedBookId,
                BooksLoadFailed = !booksResult.IsSuccess,
                RequestsLoadFailed = !requestsResult.IsSuccess,
                MembershipState = membership.State,
                MembershipRejectionReason = membership.RejectionReason
            };
        }

        /// <summary>
        /// Loads only the member's rental requests for the AJAX requests-section
        /// refresh, without re-querying the catalog or membership status.
        /// </summary>
        public async Task<MemberOrdersViewModel> GetRequestsAsync(string userId)
        {
            var requestsResult = await _rentalRequests.GetByApplicationUserIdAsync(userId);
            return new MemberOrdersViewModel
            {
                Requests = requestsResult.IsSuccess
                    ? requestsResult.Value ?? new List<RentalRequestDto>()
                    : new List<RentalRequestDto>(),
                RequestsLoadFailed = !requestsResult.IsSuccess
            };
        }

        public async Task<Result> RequestBookAsync(string userId, MemberOrderCommand command)
        {
            if (command is null || command.BookId == Guid.Empty)
                return Result.Failure(ErrorCodes.BookNotFound, "Book not found");

            return await _rentalRequests.CreateForUserAsync(
                userId,
                command.BookId,
                command.BookCopyId);
        }

        public async Task<Result> CancelRequestAsync(string userId, MemberRequestAction command)
        {
            if (command is null || command.RequestId == Guid.Empty)
                return Result.Failure(ErrorCodes.InvalidRequest, "Rental request not found");

            var result = await _rentalRequests.CancelAsync(command.RequestId, userId);
            if (!result.IsSuccess)
                return result;

            var request = await _rentalRequests.FindByIdAsync(command.RequestId);
            if (request.IsSuccess && request.Value is not null)
            {
                var subscriber = await FindSubscriberAsync(request.Value.SubscriberId);
                if (subscriber is not null)
                {
                    await _notifications.RentalCancelledAsync(
                        subscriber, command.RequestId, request.Value.BookTitle);
                }
            }

            return result;
        }

        public async Task<MemberRentalsViewModel> GetRentalsAsync(string userId)
        {
            var result = await _rentals.GetByApplicationUserIdAsync(userId);
            return new MemberRentalsViewModel
            {
                Rentals = result.IsSuccess
                    ? result.Value ?? new List<RentalDto>()
                    : new List<RentalDto>(),
                LoadFailed = !result.IsSuccess
            };
        }

        public async Task<Result> ReturnCopyAsync(string userId, MemberRentalAction command)
        {
            var result = await _rentals.ReturnCopyForUserAsync(
                command.RentalId,
                command.BookCopyId,
                userId);

            if (result.IsSuccess)
                await NotifyReturnedAsync(command.RentalId, command.BookCopyId);

            return result;
        }

        public async Task<Result> ExtendCopyAsync(string userId, MemberRentalAction command)
        {
            DateTime? requestedEndDate = null;
            if (!string.IsNullOrWhiteSpace(command.NewEndDate))
            {
                if (!DateTime.TryParseExact(
                        command.NewEndDate,
                        DateFormat,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.None,
                        out var parsedDate))
                {
                    return Result.Failure(ErrorCodes.InvalidDateFormat, "Invalid end date");
                }

                requestedEndDate = DateTime.SpecifyKind(
                    parsedDate.Date.AddDays(1).AddTicks(-1),
                    DateTimeKind.Utc);
            }

            var result = await _rentals.ExtendCopyForUserAsync(
                command.RentalId,
                command.BookCopyId,
                userId,
                requestedEndDate);

            if (result.IsSuccess)
                await NotifyExtendedAsync(command.RentalId, command.BookCopyId, requestedEndDate);

            return result;
        }

        public async Task<Result<MemberSubscriptionsViewModel>> GetSubscriptionsAsync(string userId)
        {
            var subscriber = await FindSubscriberAsync(userId);
            if (subscriber is null)
                return Result.Failure<MemberSubscriptionsViewModel>(
                    ErrorCodes.SubscriberNotLinked,
                    "User is not linked to a subscriber");

            var subscriptionsResult = await _subscriptions.GetBySubscriberAsync(subscriber.Id);
            return Result.Success(new MemberSubscriptionsViewModel
            {
                Subscriptions = subscriptionsResult.IsSuccess
                    ? subscriptionsResult.Value ?? new List<SubscriptionDto>()
                    : new List<SubscriptionDto>(),
                Subscriber = subscriber,
                RenewalPeriodDays = _settings.RenewalPeriodDays > 0
                    ? _settings.RenewalPeriodDays
                    : 30
            });
        }

        public async Task<Result<SubscriptionDto>> RenewAsync(string userId, string? culture)
        {
            var subscriber = await FindSubscriberAsync(userId);
            if (subscriber is null)
                return Result.Failure<SubscriptionDto>(
                    ErrorCodes.SubscriberNotLinked,
                    "User is not linked to a subscriber");

            return await _renewalService.RenewAsync(subscriber.Id, userId, culture);
        }

        private async Task<SubscriberDto?> FindSubscriberAsync(string userId)
        {
            var result = await _subscribers.GetAllAsync();
            return result.IsSuccess
                ? (result.Value ?? new List<SubscriberDto>())
                    .FirstOrDefault(s => s.ApplicationUserId == userId)
                : null;
        }

        private async Task<SubscriberDto?> FindSubscriberAsync(Guid subscriberId)
        {
            var result = await _subscribers.FindByIdAsync(subscriberId);
            return result.IsSuccess ? result.Value : null;
        }

        private async Task NotifyReturnedAsync(Guid rentalId, Guid bookCopyId)
        {
            var rental = await _rentals.FindByIdAsync(rentalId);
            if (!rental.IsSuccess || rental.Value is null)
                return;

            var copy = rental.Value.RentalCopies.FirstOrDefault(x => x.BookCopyId == bookCopyId);
            if (copy is null)
                return;

            var subscriber = await FindSubscriberAsync(rental.Value.SubscriberId);
            if (subscriber is null)
                return;

            await _notifications.RentalReturnedAsync(
                subscriber,
                rentalId,
                bookCopyId,
                copy.BookCopy?.Book?.Name ?? string.Empty,
                copy.ReturnDate ?? DateTime.UtcNow,
                rental.Value.TotalFine ?? 0m);
        }

        private async Task NotifyExtendedAsync(Guid rentalId, Guid bookCopyId, DateTime? requestedEndDate)
        {
            var rental = await _rentals.FindByIdAsync(rentalId);
            if (!rental.IsSuccess || rental.Value is null)
                return;

            var copy = rental.Value.RentalCopies.FirstOrDefault(x => x.BookCopyId == bookCopyId);
            if (copy is null)
                return;

            var subscriber = await FindSubscriberAsync(rental.Value.SubscriberId);
            if (subscriber is null)
                return;

            var newEndDate = requestedEndDate.HasValue && requestedEndDate.Value > copy.EndDate
                ? requestedEndDate.Value
                : copy.EndDate;

            await _notifications.RentalExtendedAsync(
                subscriber,
                rentalId,
                bookCopyId,
                copy.BookCopy?.Book?.Name ?? string.Empty,
                newEndDate);
        }
    }
}
