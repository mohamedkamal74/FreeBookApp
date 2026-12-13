namespace Infrastructure.Common.Configuration
{
    public class SubscriptionExpirySettings
    {
        public const string SectionName = "Notifications:Expiry";

        /// <summary>
        /// Whether the expiry reminder job is enabled.
        /// </summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// Warning windows, in days before the subscription EndDate. Repeated runs
        /// send at most one reminder per stage.
        /// </summary>
        public int[] StageDays { get; set; } = { 7, 3, 1 };

        /// <summary>
        /// Cron expression for the Hangfire recurring job. Default: daily at 08:00.
        /// </summary>
        public string CronExpression { get; set; } = "0 8 * * *";
    }
}
