using System.Threading.Tasks;
using FreeBook.Services;
using Hangfire;
using Microsoft.Extensions.Logging;

namespace FreeBook.Jobs
{
    /// <summary>
    /// Compatibility entry point for manual/retried Hangfire jobs. The real work is
    /// handled by <see cref="SubscriptionExpiryNotificationService"/> so retries use
    /// the same localization and deduplication rules as the recurring schedule.
    /// </summary>
    [Queue("notifications")]
    public class ExpiryCheckJob
    {
        private readonly SubscriptionExpiryNotificationService _notificationService;
        private readonly ILogger<ExpiryCheckJob> _logger;

        public ExpiryCheckJob(
            SubscriptionExpiryNotificationService notificationService,
            ILogger<ExpiryCheckJob> logger)
        {
            _notificationService = notificationService;
            _logger = logger;
        }

        public async Task CheckExpiringSubscriptionsAsync()
        {
            _logger.LogInformation("Starting expiry check job");
            var sent = await _notificationService.SendExpiryNotificationsAsync();
            _logger.LogInformation("Expiry check job completed. Emails sent: {Count}", sent);
        }
    }
}
