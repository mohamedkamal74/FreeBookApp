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
    public class ServicesOverdueNotification : IOverdueNotificationRepository
    {
        private readonly FreeBookDbContext _context;
        private readonly ILogger<ServicesOverdueNotification> _logger;

        public ServicesOverdueNotification(FreeBookDbContext context, ILogger<ServicesOverdueNotification> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<Result<HashSet<Guid>>> GetNotifiedCopyIdsAsync(string channel = "Email")
        {
            try
            {
                var copyIds = await _context.OverdueNotifications
                    .AsNoTracking()
                    .Where(x => x.Channel == channel)
                    .Select(x => x.RentalCopyId)
                    .ToHashSetAsync();
                return Result.Success(copyIds);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting notified copy ids for channel {Channel}", channel);
                return Result.Failure<HashSet<Guid>>(ErrorCodes.GetNotifiedCopiesError, "Failed to get notified copy ids", ex.Message);
            }
        }

        public async Task<Result<bool>> RecordAsync(Guid rentalCopyId, string recipientEmail, string channel = "Email", string culture = "en")
        {
            if (rentalCopyId == Guid.Empty)
                return Result.Failure<bool>(ErrorCodes.InvalidCopy, "Invalid rental copy id");
            if (string.IsNullOrWhiteSpace(recipientEmail))
                return Result.Failure<bool>(ErrorCodes.InvalidEmail, "Recipient email is required");

            try
            {
                var notification = new OverdueNotification
                {
                    Id = Guid.NewGuid(),
                    RentalCopyId = rentalCopyId,
                    Channel = channel,
                    RecipientEmail = recipientEmail,
                    Culture = culture,
                    NotifiedOn = DateTime.UtcNow
                };
                _context.OverdueNotifications.Add(notification);
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex) when (IsUniqueViolation(ex))
            {
                // Already notified - this is expected in concurrent scenarios, treat as success
                _logger.LogDebug(ex, "Duplicate overdue notification for copy {CopyId} channel {Channel}", rentalCopyId, channel);
                return Result.Success(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error recording overdue notification for copy {CopyId}", rentalCopyId);
                return Result.Failure<bool>(ErrorCodes.SaveNotificationError, "Failed to record overdue notification", ex.Message);
            }
        }

        public async Task<Result<int>> DeleteOlderThanAsync(DateTime cutoffUtc)
        {
            try
            {
                var old = await _context.OverdueNotifications
                    .Where(x => x.NotifiedOn < cutoffUtc)
                    .ToListAsync();
                if (old.Count == 0)
                    return Result.Success(0);

                _context.OverdueNotifications.RemoveRange(old);
                await _context.SaveChangesAsync();
                return Result.Success(old.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting old overdue notifications before {Cutoff}", cutoffUtc);
                return Result.Failure<int>(ErrorCodes.DeleteNotificationsError, "Failed to delete old notifications", ex.Message);
            }
        }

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
