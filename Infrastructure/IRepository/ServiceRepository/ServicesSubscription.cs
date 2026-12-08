using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Common;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Infrastructure.IRepository.ServiceRepository
{
    public class ServicesSubscription : ISubscriptionRepository
    {
        private readonly FreeBookDbContext _context;
        private readonly ILogger<ServicesSubscription> _logger;

        public ServicesSubscription(FreeBookDbContext context, ILogger<ServicesSubscription> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<Result<bool>> DeleteAsync(Guid id)
        {
            try
            {
                var subscription = await _context.Subscriptions
                    .FirstOrDefaultAsync(x => x.Id == id);
                if (subscription is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Subscription with id {id} not found");

                _context.Subscriptions.Remove(subscription);
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting subscription {Id}", id);
                return Result.Failure<bool>(ErrorCodes.DeleteError, "Failed to delete subscription", ex.Message);
            }
        }

        public async Task<Result<SubscriptionDto?>> FindByAsync(string name)
        {
            // Not applicable for subscriptions
            return await Task.FromResult(Result.Success<SubscriptionDto?>(null));
        }

        public async Task<Result<SubscriptionDto?>> FindByIdAsync(Guid id)
        {
            try
            {
                var subscription = await _context.Subscriptions
                    .Include(x => x.Subscriber)
                    .FirstOrDefaultAsync(x => x.Id == id);
                return Result.Success<SubscriptionDto?>(subscription is null ? null : CrudMapping.ToDto(subscription));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding subscription by id {Id}", id);
                return Result.Failure<SubscriptionDto?>(ErrorCodes.FindError, "Failed to find subscription", ex.Message);
            }
        }

        public async Task<Result<List<SubscriptionDto>>> GetAllAsync()
        {
            try
            {
                var subscriptions = await _context.Subscriptions
                    .Include(x => x.Subscriber)
                    .OrderByDescending(x => x.StartDate)
                    .ToListAsync();
                return Result.Success(subscriptions.Select(s => CrudMapping.ToDto(s)).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting all subscriptions");
                return Result.Failure<List<SubscriptionDto>>(ErrorCodes.GetAllError, "Failed to get subscriptions", ex.Message);
            }
        }

        public async Task<Result<bool>> SaveAsync(SubscriptionCommand command, Guid? id = null)
        {
            if (command.SubscriberId == Guid.Empty)
                return Result.Failure<bool>(ErrorCodes.InvalidSubscriber, "Subscriber is required");

            // A subscription that ends before it starts is never active, so reject
            // it here instead of silently saving a row that behaves like an expired one.
            if (command.EndDate <= command.StartDate)
                return Result.Failure<bool>(ErrorCodes.InvalidDateRange, "End date must be after the start date");

            try
            {
                if (!await _context.Subscribers.AnyAsync(x => x.Id == command.SubscriberId))
                    return Result.Failure<bool>(ErrorCodes.SubscriberNotFound, "Subscriber not found");

                if (id is null || id == Guid.Empty)
                {
                    var subscription = new Subscription
                    {
                        Id = Guid.NewGuid(),
                        SubscriberId = command.SubscriberId,
                        StartDate = command.StartDate,
                        EndDate = command.EndDate,
                        CreatedById = command.CreatedById,
                        CreatedOn = DateTime.UtcNow
                    };
                    _context.Subscriptions.Add(subscription);
                }
                else
                {
                    var subscription = await _context.Subscriptions
                        .FirstOrDefaultAsync(x => x.Id == id.Value);
                    if (subscription is null)
                        return Result.Failure<bool>(ErrorCodes.NotFound, $"Subscription with id {id} not found");

                    subscription.SubscriberId = command.SubscriberId;
                    subscription.StartDate = command.StartDate;
                    subscription.EndDate = command.EndDate;
                    subscription.CreatedById = command.CreatedById;
                    _context.Subscriptions.Update(subscription);
                }

                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving subscription {Id}", id);
                return Result.Failure<bool>(ErrorCodes.SaveError, "Failed to save subscription", ex.Message);
            }
        }

        public async Task<Result<List<SubscriptionDto>>> GetFilteredAsync(string? filter)
        {
            if (ListFilters.Matches(filter, ListFilters.Active))
            {
                return await GetActiveSubscriptionsAsync();
            }

            if (ListFilters.Matches(filter, ListFilters.Expiring))
            {
                return await GetExpiringSubscriptionsAsync(Helper.ExpiringSubscriptionWindowDays);
            }

            return await GetAllAsync();
        }

        public async Task<Result<List<SubscriptionDto>>> GetBySubscriberAsync(Guid subscriberId)
        {
            try
            {
                var subscriptions = await _context.Subscriptions
                    .Include(x => x.Subscriber)
                    .Where(x => x.SubscriberId == subscriberId)
                    .OrderByDescending(x => x.StartDate)
                    .ToListAsync();
                return Result.Success(subscriptions.Select(s => CrudMapping.ToDto(s)).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting subscriptions for subscriber {SubscriberId}", subscriberId);
                return Result.Failure<List<SubscriptionDto>>(ErrorCodes.GetBySubscriberError, "Failed to get subscriptions", ex.Message);
            }
        }

        public async Task<Result<List<SubscriptionDto>>> GetActiveSubscriptionsAsync()
        {
            try
            {
                var now = DateTime.UtcNow;
                var subscriptions = await _context.Subscriptions
                    .Include(x => x.Subscriber)
                    .Where(x => x.StartDate <= now && x.EndDate >= now)
                    .OrderBy(x => x.EndDate)
                    .ToListAsync();
                return Result.Success(subscriptions.Select(s => CrudMapping.ToDto(s)).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting active subscriptions");
                return Result.Failure<List<SubscriptionDto>>(ErrorCodes.GetActiveError, "Failed to get active subscriptions", ex.Message);
            }
        }

        public async Task<Result<List<SubscriptionDto>>> GetExpiringSubscriptionsAsync(int days = 30)
        {
            try
            {
                var now = DateTime.UtcNow;
                var future = now.AddDays(days);
                var subscriptions = await _context.Subscriptions
                    .Include(x => x.Subscriber)
                    .Where(x => x.EndDate >= now && x.EndDate <= future)
                    .OrderBy(x => x.EndDate)
                    .ToListAsync();
                return Result.Success(subscriptions.Select(s => CrudMapping.ToDto(s)).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting expiring subscriptions for {Days} days", days);
                return Result.Failure<List<SubscriptionDto>>(ErrorCodes.GetExpiringError, "Failed to get expiring subscriptions", ex.Message);
            }
        }

        public async Task<Result<SubscriptionDto>> RenewAsync(Guid subscriberId, string createdById, int periodDays, decimal amount, string currency = "USD", string provider = "Manual")
        {
            if (subscriberId == Guid.Empty)
                return Result.Failure<SubscriptionDto>(ErrorCodes.InvalidSubscriber, "Subscriber is required");

            if (periodDays <= 0)
                return Result.Failure<SubscriptionDto>(ErrorCodes.InvalidPeriod, "Renewal period must be positive");

            if (amount < 0)
                return Result.Failure<SubscriptionDto>(ErrorCodes.InvalidAmount, "Amount cannot be negative");

            if (string.IsNullOrWhiteSpace(createdById))
                return Result.Failure<SubscriptionDto>(ErrorCodes.InvalidCreatedBy, "CreatedById is required");

            try
            {
                var subscriber = await _context.Subscribers
                    .FirstOrDefaultAsync(s => s.Id == subscriberId);

                if (subscriber is null)
                    return Result.Failure<SubscriptionDto>(ErrorCodes.SubscriberNotFound, "Subscriber not found");

                // Find the latest subscription for this subscriber (by EndDate desc)
                var latestSubscription = await _context.Subscriptions
                    .Where(s => s.SubscriberId == subscriberId)
                    .OrderByDescending(s => s.EndDate)
                    .FirstOrDefaultAsync();

                var now = DateTime.UtcNow;
                var startDate = latestSubscription?.EndDate > now ? latestSubscription.EndDate : now;
                var endDate = startDate.AddDays(periodDays);

                // Bump the concurrency marker in the same SaveChanges as the renewal rows.
                // A second concurrent renewal updates a stale rowversion and fails below.
                subscriber.LastRenewalOn = now;

                // Create PaymentIntent (stub: Manual/Succeeded)
                var paymentIntent = new PaymentIntent
                {
                    Id = Guid.NewGuid(),
                    SubscriberId = subscriberId,
                    Provider = provider,
                    Status = "Succeeded",
                    Amount = amount,
                    Currency = currency,
                    CreatedOn = now,
                    CompletedOn = now
                };
                _context.PaymentIntents.Add(paymentIntent);

                // Create new Subscription row (history-preserving)
                var newSubscription = new Subscription
                {
                    Id = Guid.NewGuid(),
                    SubscriberId = subscriberId,
                    StartDate = startDate,
                    EndDate = endDate,
                    CreatedById = createdById,
                    CreatedOn = now,
                    RenewalPaymentIntentId = paymentIntent.Id
                };
                _context.Subscriptions.Add(newSubscription);

                await _context.SaveChangesAsync();

                _logger.LogInformation("Renewed subscription for subscriber {SubscriberId}: new subscription {SubscriptionId}, payment intent {PaymentIntentId}",
                    subscriberId, newSubscription.Id, paymentIntent.Id);

                return Result.Success(CrudMapping.ToDto(newSubscription));
            }
            catch (DbUpdateConcurrencyException ex)
            {
                _logger.LogWarning(ex, "Concurrent renewal rejected for subscriber {SubscriberId}", subscriberId);
                return Result.Failure<SubscriptionDto>(ErrorCodes.StaleRequest, "Subscription was renewed by another request");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error renewing subscription for subscriber {SubscriberId}", subscriberId);
                return Result.Failure<SubscriptionDto>(ErrorCodes.RenewalError, "Failed to renew subscription", ex.Message);
            }
        }
    }
}
