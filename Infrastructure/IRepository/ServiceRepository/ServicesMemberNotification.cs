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
    /// <summary>
    /// Member in-app inbox: one row per event, scoped to the Identity user. The dedupe
    /// key mirrors the e-mail dedupe key so the two channels stay in step.
    /// </summary>
    public class ServicesMemberNotification : IMemberNotificationRepository
    {
        private readonly FreeBookDbContext _context;
        private readonly ILogger<ServicesMemberNotification> _logger;

        public ServicesMemberNotification(FreeBookDbContext context, ILogger<ServicesMemberNotification> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<Result<List<MemberNotificationDto>>> GetForUserAsync(string applicationUserId, int take = 50)
        {
            if (string.IsNullOrWhiteSpace(applicationUserId))
                return Result.Success(new List<MemberNotificationDto>());

            try
            {
                var rows = await _context.MemberNotifications
                    .AsNoTracking()
                    .Where(x => x.ApplicationUserId == applicationUserId)
                    .OrderBy(x => x.IsRead)
                    .ThenByDescending(x => x.CreatedOn)
                    .Take(take)
                    .ToListAsync();

                return Result.Success(rows.Select(x => x.Adapt<MemberNotificationDto>()).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting member notifications for {UserId}", applicationUserId);
                return Result.Failure<List<MemberNotificationDto>>(
                    ErrorCodes.GetMemberNotificationsError,
                    "Failed to get member notifications",
                    ex.Message);
            }
        }

        public async Task<Result<int>> GetUnreadCountAsync(string applicationUserId)
        {
            if (string.IsNullOrWhiteSpace(applicationUserId))
                return Result.Success(0);

            try
            {
                var count = await _context.MemberNotifications
                    .CountAsync(x => x.ApplicationUserId == applicationUserId && !x.IsRead);
                return Result.Success(count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error counting member notifications for {UserId}", applicationUserId);
                return Result.Failure<int>(ErrorCodes.CountNotificationsError, "Failed to count member notifications", ex.Message);
            }
        }

        public async Task<Result<bool>> UpsertAsync(MemberNotificationCommand command)
        {
            try
            {
                var existing = await _context.MemberNotifications
                    .SingleOrDefaultAsync(x => x.DedupeKey == command.DedupeKey);

                if (existing is null)
                {
                    _context.MemberNotifications.Add(new MemberNotification
                    {
                        Id = Guid.NewGuid(),
                        SubscriberId = command.SubscriberId,
                        ApplicationUserId = command.ApplicationUserId,
                        Kind = command.Kind.Adapt<MemberNotificationKind>(),
                        DedupeKey = command.DedupeKey,
                        BookTitle = command.BookTitle,
                        Days = command.Days,
                        Amount = command.Amount,
                        Currency = command.Currency,
                        TargetUrl = command.TargetUrl,
                        CreatedOn = DateTime.UtcNow
                    });
                    await _context.SaveChangesAsync();
                    return Result.Success(true);
                }

                // Keep the original CreatedOn and read state; refresh the event details so
                // a re-run reflects the latest title/days/amount.
                existing.SubscriberId = command.SubscriberId;
                existing.ApplicationUserId = command.ApplicationUserId;
                existing.Kind = command.Kind.Adapt<MemberNotificationKind>();
                existing.BookTitle = command.BookTitle;
                existing.Days = command.Days;
                existing.Amount = command.Amount;
                existing.Currency = command.Currency;
                existing.TargetUrl = command.TargetUrl;
                await _context.SaveChangesAsync();
                return Result.Success(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving member notification {Key}", command.DedupeKey);
                return Result.Failure<bool>(
                    ErrorCodes.SaveMemberNotificationError,
                    "Failed to save member notification",
                    ex.Message);
            }
        }

        public async Task<Result<bool>> MarkReadAsync(Guid id, string applicationUserId)
        {
            try
            {
                var row = await _context.MemberNotifications
                    .FirstOrDefaultAsync(x => x.Id == id && x.ApplicationUserId == applicationUserId);
                if (row is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Member notification {id} not found");

                if (!row.IsRead)
                {
                    row.IsRead = true;
                    row.ReadOn = DateTime.UtcNow;
                    await _context.SaveChangesAsync();
                }

                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking member notification {Id} as read", id);
                return Result.Failure<bool>(ErrorCodes.ReadMemberNotificationError, "Failed to mark notification as read", ex.Message);
            }
        }

        public async Task<Result<int>> MarkAllReadAsync(string applicationUserId)
        {
            if (string.IsNullOrWhiteSpace(applicationUserId))
                return Result.Success(0);

            try
            {
                var unread = await _context.MemberNotifications
                    .Where(x => x.ApplicationUserId == applicationUserId && !x.IsRead)
                    .ToListAsync();
                if (unread.Count == 0)
                    return Result.Success(0);

                var now = DateTime.UtcNow;
                foreach (var row in unread)
                {
                    row.IsRead = true;
                    row.ReadOn = now;
                }

                await _context.SaveChangesAsync();
                return Result.Success(unread.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking all member notifications as read for {UserId}", applicationUserId);
                return Result.Failure<int>(ErrorCodes.ReadMemberNotificationsError, "Failed to mark notifications as read", ex.Message);
            }
        }

        public async Task<Result<int>> DeleteReadAsync(string applicationUserId)
        {
            if (string.IsNullOrWhiteSpace(applicationUserId))
                return Result.Success(0);

            try
            {
                var read = await _context.MemberNotifications
                    .Where(x => x.ApplicationUserId == applicationUserId && x.IsRead)
                    .ToListAsync();
                if (read.Count == 0)
                    return Result.Success(0);

                _context.MemberNotifications.RemoveRange(read);
                await _context.SaveChangesAsync();
                return Result.Success(read.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting read member notifications for {UserId}", applicationUserId);
                return Result.Failure<int>(ErrorCodes.DeleteMemberNotificationsError, "Failed to delete read notifications", ex.Message);
            }
        }
    }
}
