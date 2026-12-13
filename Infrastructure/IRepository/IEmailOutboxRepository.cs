using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Infrastructure.Common;
using Infrastructure.ViewModel;

namespace Infrastructure.IRepository
{
    /// <summary>
    /// Durable email queue. Writes are cheap and transactional with the caller; the
    /// Hangfire worker claims batches and drives the SMTP transport with retries.
    /// </summary>
    public interface IEmailOutboxRepository
    {
        /// <returns><c>true</c> when queued, <c>false</c> when the dedupe key already existed.</returns>
        Task<Result<bool>> EnqueueAsync(EmailOutboxCommand command);

        /// <summary>
        /// Marks up to <paramref name="batchSize"/> due rows as <c>Sending</c> and returns
        /// them. The caller must resolve each row with mark-sent or mark-failed.
        /// </summary>
        Task<Result<List<EmailOutboxDto>>> ClaimBatchAsync(int batchSize);

        Task<Result<bool>> MarkSentAsync(Guid id);

        Task<Result<bool>> MarkFailedAsync(Guid id, string error, DateTime? nextAttemptOn);

        Task<Result<int>> CountPendingAsync();
    }
}
