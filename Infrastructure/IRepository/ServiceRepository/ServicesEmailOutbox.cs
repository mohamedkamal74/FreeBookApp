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
    /// Durable email queue. The Hangfire worker claims a batch (marking rows
    /// <c>Sending</c> with a short lease) and resolves each row afterwards, so a crash
    /// mid-send only delays delivery instead of losing the message.
    /// </summary>
    public class ServicesEmailOutbox : IEmailOutboxRepository
    {
        private static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(10);

        private readonly FreeBookDbContext _context;
        private readonly ILogger<ServicesEmailOutbox> _logger;

        public ServicesEmailOutbox(FreeBookDbContext context, ILogger<ServicesEmailOutbox> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<Result<bool>> EnqueueAsync(EmailOutboxCommand command)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(command.ToEmail))
                    return Result.Failure<bool>(ErrorCodes.InvalidEmail, "Recipient email is required");

                if (!string.IsNullOrWhiteSpace(command.DedupeKey) &&
                    await _context.EmailOutboxMessages.AnyAsync(x => x.DedupeKey == command.DedupeKey))
                {
                    return Result.Success(false);
                }

                _context.EmailOutboxMessages.Add(new EmailOutboxMessage
                {
                    Id = Guid.NewGuid(),
                    Kind = command.Kind,
                    DedupeKey = string.IsNullOrWhiteSpace(command.DedupeKey) ? null : command.DedupeKey,
                    ToEmail = command.ToEmail.Trim(),
                    Subject = command.Subject,
                    HtmlBody = command.HtmlBody,
                    TextBody = command.TextBody,
                    Culture = string.IsNullOrWhiteSpace(command.Culture) ? "ar" : command.Culture,
                    Status = EmailOutboxStatus.Pending,
                    CreatedOn = DateTime.UtcNow,
                    RelatedEntityId = command.RelatedEntityId
                });

                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error enqueueing email {Kind} to {To}", command.Kind, command.ToEmail);
                return Result.Failure<bool>(ErrorCodes.EnqueueEmailError, "Failed to queue email", ex.Message);
            }
        }

        public async Task<Result<List<EmailOutboxDto>>> ClaimBatchAsync(int batchSize)
        {
            if (batchSize <= 0)
                return Result.Success(new List<EmailOutboxDto>());

            try
            {
                var now = DateTime.UtcNow;
                var due = await _context.EmailOutboxMessages
                    .Where(x =>
                        ((x.Status == EmailOutboxStatus.Pending || x.Status == EmailOutboxStatus.Failed) &&
                         (x.NextAttemptOn == null || x.NextAttemptOn <= now)) ||
                        (x.Status == EmailOutboxStatus.Sending &&
                         (x.NextAttemptOn == null || x.NextAttemptOn <= now)))
                    .OrderBy(x => x.CreatedOn)
                    .Take(batchSize)
                    .ToListAsync();

                if (due.Count == 0)
                    return Result.Success(new List<EmailOutboxDto>());

                var lease = now.Add(ClaimLease);
                foreach (var row in due)
                {
                    row.Status = EmailOutboxStatus.Sending;
                    row.NextAttemptOn = lease;
                }

                await _context.SaveChangesAsync();
                return Result.Success(due.Select(x => x.Adapt<EmailOutboxDto>()).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error claiming email outbox batch");
                return Result.Failure<List<EmailOutboxDto>>(
                    ErrorCodes.ClaimEmailBatchError,
                    "Failed to claim email batch",
                    ex.Message);
            }
        }

        public async Task<Result<bool>> MarkSentAsync(Guid id)
        {
            try
            {
                var row = await _context.EmailOutboxMessages.FirstOrDefaultAsync(x => x.Id == id);
                if (row is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Email outbox row {id} not found");

                row.Status = EmailOutboxStatus.Sent;
                row.SentOn = DateTime.UtcNow;
                row.NextAttemptOn = null;
                row.LastError = null;
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking email {Id} as sent", id);
                return Result.Failure<bool>(ErrorCodes.MarkEmailSentError, "Failed to mark email as sent", ex.Message);
            }
        }

        public async Task<Result<bool>> MarkFailedAsync(Guid id, string error, DateTime? nextAttemptOn)
        {
            try
            {
                var row = await _context.EmailOutboxMessages.FirstOrDefaultAsync(x => x.Id == id);
                if (row is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Email outbox row {id} not found");

                row.Attempts++;
                row.LastError = Truncate(error, 2000);
                row.NextAttemptOn = nextAttemptOn;
                row.Status = nextAttemptOn.HasValue ? EmailOutboxStatus.Failed : EmailOutboxStatus.Abandoned;
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking email {Id} as failed", id);
                return Result.Failure<bool>(ErrorCodes.MarkEmailFailedError, "Failed to mark email as failed", ex.Message);
            }
        }

        public async Task<Result<int>> CountPendingAsync()
        {
            try
            {
                var now = DateTime.UtcNow;
                var count = await _context.EmailOutboxMessages
                    .CountAsync(x =>
                        (x.Status == EmailOutboxStatus.Pending || x.Status == EmailOutboxStatus.Failed) &&
                        (x.NextAttemptOn == null || x.NextAttemptOn <= now));
                return Result.Success(count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error counting pending outbox emails");
                return Result.Failure<int>(ErrorCodes.CountEmailsError, "Failed to count pending emails", ex.Message);
            }
        }

        private static string Truncate(string value, int maxLength) =>
            string.IsNullOrEmpty(value) || value.Length <= maxLength ? value : value[..maxLength];
    }
}
