using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Hangfire;
using Infrastructure.Common.Configuration;
using Infrastructure.Common.Interfaces;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FreeBook.Jobs
{
    /// <summary>
    /// Drains the durable email outbox. Rows are claimed in a batch, sent through the
    /// existing MailKit transport and resolved individually, so one bad address never
    /// blocks the rest of the batch. Failures back off per the configured schedule and
    /// are abandoned after the maximum attempt count.
    /// </summary>
    [Queue("emails")]
    [DisableConcurrentExecution(timeoutInSeconds: 120)]
    public class EmailDispatchJob
    {
        private readonly IEmailOutboxRepository _outbox;
        private readonly IEmailService _emailService;
        private readonly EmailSettings _emailSettings;
        private readonly EmailDispatchSettings _dispatchSettings;
        private readonly ILogger<EmailDispatchJob> _logger;

        public EmailDispatchJob(
            IEmailOutboxRepository outbox,
            IEmailService emailService,
            IOptions<EmailSettings> emailSettings,
            IOptions<EmailDispatchSettings> dispatchSettings,
            ILogger<EmailDispatchJob> logger)
        {
            _outbox = outbox;
            _emailService = emailService;
            _emailSettings = emailSettings.Value;
            _dispatchSettings = dispatchSettings.Value;
            _logger = logger;
        }

        public async Task ProcessPendingAsync()
        {
            if (!_emailSettings.Enabled)
            {
                _logger.LogInformation("Email dispatch is disabled; outbox rows stay pending");
                return;
            }

            var claimed = await _outbox.ClaimBatchAsync(Math.Max(1, _dispatchSettings.BatchSize));
            if (!claimed.IsSuccess)
            {
                _logger.LogError("Failed to claim email batch: {Error}", claimed.Error?.Message);
                return;
            }

            var batch = claimed.Value ?? new List<EmailOutboxDto>();
            if (batch.Count == 0)
                return;

            var sent = 0;
            foreach (var message in batch)
            {
                try
                {
                    await _emailService.SendAsync(message.ToEmail, message.Subject, message.HtmlBody, message.TextBody);
                    await _outbox.MarkSentAsync(message.Id);
                    sent++;
                }
                catch (Exception ex)
                {
                    var attempt = message.Attempts + 1;
                    var nextAttempt = attempt >= Math.Max(1, _dispatchSettings.MaxAttempts)
                        ? (DateTime?)null
                        : DateTime.UtcNow.AddMinutes(BackoffMinutes(attempt));

                    await _outbox.MarkFailedAsync(message.Id, ex.Message, nextAttempt);

                    _logger.LogWarning(
                        ex,
                        "Email {Kind} to {To} failed (attempt {Attempt}); next attempt: {Next}",
                        message.Kind,
                        message.ToEmail,
                        attempt,
                        nextAttempt?.ToString("u") ?? "abandoned");
                }
            }

            _logger.LogInformation("Email dispatch completed. Sent {Sent} of {Total}", sent, batch.Count);
        }

        private double BackoffMinutes(int attempt)
        {
            var schedule = _dispatchSettings.BackoffMinutes;
            if (schedule is null || schedule.Length == 0)
                return 5;

            var index = Math.Min(Math.Max(attempt - 1, 0), schedule.Length - 1);
            return Math.Max(1, schedule[index]);
        }
    }
}
