using System;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Common;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Mapster;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Infrastructure.IRepository.ServiceRepository
{
    public sealed class ServicesSubscription : EfCrudRepositoryBase<Subscription, SubscriptionDto, SubscriptionCommand>, ISubscriptionRepository
    {
        public ServicesSubscription(FreeBookDbContext context, ILogger<ServicesSubscription> logger)
            : base(context, logger) { }

        protected override DbSet<Subscription> DbSet => _context.Subscriptions;

        protected override SubscriptionDto MapToDto(Subscription entity) => entity.Adapt<SubscriptionDto>();

        protected override Subscription CreateEntity(SubscriptionCommand command) => new Subscription
        {
            Id = Guid.NewGuid(),
            SubscriberId = command.SubscriberId,
            StartDate = command.StartDate,
            EndDate = command.EndDate,
            CreatedById = command.CreatedById,
            CreatedOn = DateTime.UtcNow
        };

        protected override void UpdateEntity(Subscription entity, SubscriptionCommand command)
        {
            entity.SubscriberId = command.SubscriberId;
            entity.StartDate = command.StartDate;
            entity.EndDate = command.EndDate;
            entity.CreatedById = command.CreatedById;
        }

        public override async Task<Result<bool>> SaveAsync(SubscriptionCommand command, Guid? id = null)
        {
            if (command.SubscriberId == Guid.Empty)
                return Result.Failure<bool>(ErrorCodes.InvalidSubscriber, "Subscriber is required");

            if (command.EndDate <= command.StartDate)
                return Result.Failure<bool>(ErrorCodes.InvalidDateRange, "End date must be after the start date");

            if (!await _context.Subscribers.AnyAsync(x => x.Id == command.SubscriberId))
                return Result.Failure<bool>(ErrorCodes.SubscriberNotFound, "Subscriber not found");

            return await base.SaveAsync(command, id);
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
                var subscriptions = await DbSet.AsNoTracking()
                    .Include(s => s.Subscriber)
                    .Where(s => s.SubscriberId == subscriberId)
                    .OrderByDescending(s => s.StartDate)
                    .ToListAsync();
                return Result.Success(subscriptions.Select(MapToDto).ToList());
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
                var subscriptions = await DbSet.AsNoTracking()
                    .Include(s => s.Subscriber)
                    .Where(s => s.StartDate <= now && s.EndDate >= now)
                    .OrderBy(s => s.EndDate)
                    .ToListAsync();
                return Result.Success(subscriptions.Select(MapToDto).ToList());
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
                var subscriptions = await DbSet.AsNoTracking()
                    .Include(s => s.Subscriber)
                    .Where(s => s.EndDate >= now && s.EndDate <= future)
                    .OrderBy(s => s.EndDate)
                    .ToListAsync();
                return Result.Success(subscriptions.Select(MapToDto).ToList());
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

                var latestSubscription = await _context.Subscriptions
                    .Where(s => s.SubscriberId == subscriberId)
                    .OrderByDescending(s => s.EndDate)
                    .FirstOrDefaultAsync();

                var now = DateTime.UtcNow;
                var startDate = latestSubscription?.EndDate > now ? latestSubscription.EndDate : now;
                var endDate = startDate.AddDays(periodDays);

                subscriber.LastRenewalOn = now;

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

                return Result.Success(newSubscription.Adapt<SubscriptionDto>());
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

        public override async Task<Result<SubscriptionDto?>> FindByAsync(string name)
            => await Task.FromResult(Result.Success<SubscriptionDto?>(null));

        public override async Task<Result<SubscriptionDto?>> FindByIdAsync(Guid id)
        {
            try
            {
                var entity = await DbSet.AsNoTracking()
                    .Include(s => s.Subscriber)
                    .FirstOrDefaultAsync(s => s.Id == id);
                return Result.Success<SubscriptionDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding subscription by id {Id}", id);
                return Result.Failure<SubscriptionDto?>(ErrorCodes.FindError, "Failed to find subscription", ex.Message);
            }
        }

        protected override IQueryable<Subscription> BuildQuery() => base.BuildQuery()
            .Include(s => s.Subscriber)
            .OrderByDescending(s => s.StartDate);
    }
}
