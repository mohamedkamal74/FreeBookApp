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

        /// <summary>
        /// Culture used for background emails. Background jobs have no request
        /// culture, so this is the only reliable language signal.
        /// </summary>
        public string Culture { get; set; } = "ar";

        /// <summary>
        /// Base URL for the member subscription link. Set this in non-local
        /// environments; the service falls back to the local app URL.
        /// </summary>
        public string? BaseUrl { get; set; }
    }
}
