using System;
using System.Collections.Generic;
using System.Linq;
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
    public class ServicesPaymentIntent : IPaymentIntentRepository
    {
        private readonly FreeBookDbContext _context;
        private readonly ILogger<ServicesPaymentIntent> _logger;

        public ServicesPaymentIntent(FreeBookDbContext context, ILogger<ServicesPaymentIntent> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<Result<PaymentIntentDto?>> FindByIdAsync(Guid id)
        {
            try
            {
                var paymentIntent = await _context.PaymentIntents
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == id);
                return Result.Success<PaymentIntentDto?>(paymentIntent is null ? null : paymentIntent.Adapt<PaymentIntentDto>());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding payment intent by id {Id}", id);
                return Result.Failure<PaymentIntentDto?>(ErrorCodes.FindError, "Failed to find payment intent", ex.Message);
            }
        }

        public async Task<Result<List<PaymentIntentDto>>> GetBySubscriberAsync(Guid subscriberId)
        {
            try
            {
                var paymentIntents = await _context.PaymentIntents
                    .AsNoTracking()
                    .Where(x => x.SubscriberId == subscriberId)
                    .OrderByDescending(x => x.CreatedOn)
                    .ToListAsync();
                return Result.Success(paymentIntents.Select(p => p.Adapt<PaymentIntentDto>()).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting payment intents for subscriber {SubscriberId}", subscriberId);
                return Result.Failure<List<PaymentIntentDto>>(ErrorCodes.GetBySubscriberError, "Failed to get payment intents", ex.Message);
            }
        }

        public async Task<Result<bool>> CreateAsync(PaymentIntentCommand command)
        {
            if (command.SubscriberId == Guid.Empty)
                return Result.Failure<bool>(ErrorCodes.InvalidSubscriber, "Subscriber is required");

            if (command.Amount < 0)
                return Result.Failure<bool>(ErrorCodes.InvalidAmount, "Amount cannot be negative");

            try
            {
                var paymentIntent = new PaymentIntent
                {
                    Id = Guid.NewGuid(),
                    SubscriberId = command.SubscriberId,
                    Provider = command.Provider,
                    Status = command.Status,
                    Amount = command.Amount,
                    Currency = command.Currency,
                    ExternalId = command.ExternalId,
                    FailureReason = command.FailureReason,
                    CreatedOn = DateTime.UtcNow
                };

                _context.PaymentIntents.Add(paymentIntent);
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating payment intent for subscriber {SubscriberId}", command.SubscriberId);
                return Result.Failure<bool>(ErrorCodes.CreateError, "Failed to create payment intent", ex.Message);
            }
        }

        public async Task<Result<bool>> UpdateStatusAsync(Guid id, string status, DateTime? completedOn = null, string? failureReason = null)
        {
            try
            {
                var paymentIntent = await _context.PaymentIntents
                    .FirstOrDefaultAsync(x => x.Id == id);

                if (paymentIntent is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Payment intent with id {id} not found");

                paymentIntent.Status = status;
                if (completedOn.HasValue)
                    paymentIntent.CompletedOn = completedOn.Value;
                if (!string.IsNullOrWhiteSpace(failureReason))
                    paymentIntent.FailureReason = failureReason;

                _context.PaymentIntents.Update(paymentIntent);
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating payment intent status {Id}", id);
                return Result.Failure<bool>(ErrorCodes.UpdateError, "Failed to update payment intent status", ex.Message);
            }
        }
    }
}
