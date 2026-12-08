using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Common;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Infrastructure.IRepository.ServiceRepository
{
    public class ServicesSubscriptionExpiryNotification : ISubscriptionExpiryNotificationRepository
    {
        private readonly FreeBookDbContext _context;
        private readonly ILogger<ServicesSubscriptionExpiryNotification> _logger;

        public ServicesSubscriptionExpiryNotification(
            FreeBookDbContext context,
            ILogger<ServicesSubscriptionExpiryNotification> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<Result<HashSet<string>>> GetNotifiedKeysAsync(string channel = "Email")
        {
            try
            {
                var rows = await _context.SubscriptionExpiryNotifications
                    .AsNoTracking()
                    .Where(x => x.Channel == channel)
                    .Select(x => new { x.SubscriptionId, x.StageDays })
                    .ToListAsync();

                var keys = rows
                    .Select(x => BuildKey(x.SubscriptionId, x.StageDays))
                    .ToHashSet();

                return Result.Success(keys);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting subscription expiry notifications for channel {Channel}", channel);
                return Result.Failure<HashSet<string>>(
                    ErrorCodes.GetExpiryNotificationsError,
                    "Failed to get subscription expiry notifications",
                    ex.Message);
            }
        }

        public async Task<Result<bool>> RecordAsync(
            Guid subscriptionId,
            int stageDays,
            string recipientEmail,
            string channel = "Email",
            string culture = "en")
        {
            if (subscriptionId == Guid.Empty)
                return Result.Failure<bool>(ErrorCodes.InvalidSubscription, "Invalid subscription id");
            if (stageDays <= 0)
                return Result.Failure<bool>(ErrorCodes.InvalidStage, "Invalid expiry stage");
            if (string.IsNullOrWhiteSpace(recipientEmail))
                return Result.Failure<bool>(ErrorCodes.InvalidEmail, "Recipient email is required");

            try
            {
                var notification = new SubscriptionExpiryNotification
                {
                    Id = Guid.NewGuid(),
                    SubscriptionId = subscriptionId,
                    StageDays = stageDays,
                    Channel = channel,
                    RecipientEmail = recipientEmail,
                    Culture = culture,
                    NotifiedOn = DateTime.UtcNow
                };

                _context.SubscriptionExpiryNotifications.Add(notification);
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex) when (IsUniqueViolation(ex))
            {
                // Another worker recorded this stage first; this is expected.
                _logger.LogDebug(
                    ex,
                    "Duplicate subscription expiry notification for subscription {SubscriptionId} stage {StageDays} channel {Channel}",
                    subscriptionId,
                    stageDays,
                    channel);
                return Result.Success(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error recording subscription expiry notification for subscription {SubscriptionId}",
                    subscriptionId);
                return Result.Failure<bool>(
                    ErrorCodes.SaveExpiryNotificationError,
                    "Failed to record subscription expiry notification",
                    ex.Message);
            }
        }

        public async Task<Result<int>> DeleteOlderThanAsync(DateTime cutoffUtc)
        {
            try
            {
                var old = await _context.SubscriptionExpiryNotifications
                    .Where(x => x.NotifiedOn < cutoffUtc)
                    .ToListAsync();

                if (old.Count == 0)
                    return Result.Success(0);

                _context.SubscriptionExpiryNotifications.RemoveRange(old);
                await _context.SaveChangesAsync();
                return Result.Success(old.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error deleting subscription expiry notifications before {Cutoff}",
                    cutoffUtc);
                return Result.Failure<int>(
                    ErrorCodes.DeleteExpiryNotificationsError,
                    "Failed to delete subscription expiry notifications",
                    ex.Message);
            }
        }

        internal static string BuildKey(Guid subscriptionId, int stageDays) =>
            $"{subscriptionId}:{stageDays}";

        private static bool IsUniqueViolation(Exception ex)
        {
            for (Exception? current = ex; current is not null; current = current.InnerException)
            {
                if (current is Microsoft.Data.SqlClient.SqlException sql && (sql.Number == 2601 || sql.Number == 2627))
                    return true;
            }
            return false;
        }
    }
}
