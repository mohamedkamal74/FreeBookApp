namespace Infrastructure.Common.Configuration
{
    public class EmailSettings
    {
        public string SmtpServer { get; set; } = "smtp.gmail.com";
        public int SmtpPort { get; set; } = 587;
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string FromEmail { get; set; } = "noreply@bookify.local";
        public string FromName { get; set; } = "Bookify Library";
        public bool EnableSsl { get; set; } = true;

        /// <summary>
        /// Master switch for outgoing mail. When false the dispatcher leaves rows in the
        /// outbox as <c>Pending</c> instead of attempting SMTP.
        /// </summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// Absolute application URL used to build links in emails. Falls back to the
        /// configured request base URL when empty.
        /// </summary>
        public string? BaseUrl { get; set; }

        public string AppName { get; set; } = "Bookify";
        public string? LogoUrl { get; set; }
        public string? SupportEmail { get; set; }

        /// <summary>Fallback language when a subscriber has no preference.</summary>
        public string DefaultCulture { get; set; } = "ar";
    }

    /// <summary>
    /// Retry/backoff policy for the Hangfire outbox drainer.
    /// </summary>
    public class EmailDispatchSettings
    {
        public const string SectionName = "Notifications:Dispatch";

        public string CronExpression { get; set; } = "* * * * *";

        public int BatchSize { get; set; } = 50;

        public int MaxAttempts { get; set; } = 5;

        /// <summary>Minutes to wait before each retry; the last value repeats.</summary>
        public int[] BackoffMinutes { get; set; } = { 1, 5, 15, 60 };
    }
}
