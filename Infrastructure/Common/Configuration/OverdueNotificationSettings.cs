namespace Infrastructure.Common.Configuration
{
    public class OverdueNotificationSettings
    {
        public const string SectionName = "Notifications:Overdue";

        /// <summary>
        /// Whether the overdue notification job is enabled.
        /// </summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// Grace period in hours before sending an overdue notification.
        /// A rental copy must be overdue by at least this many hours before notification is sent.
        /// </summary>
        public int GracePeriodHours { get; set; } = 24;

        /// <summary>
        /// Cron expression for the Hangfire recurring job.
        /// Default: every 30 minutes.
        /// </summary>
        public string CronExpression { get; set; } = "*/30 * * * *";

        /// <summary>
        /// Base URL for generating return links in emails.
        /// If not set, uses the current request's base URL.
        /// </summary>
        public string? BaseUrl { get; set; }
    }
}
