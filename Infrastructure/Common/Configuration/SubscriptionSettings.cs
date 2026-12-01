namespace Infrastructure.Common.Configuration
{
    public class SubscriptionSettings
    {
        public const string SectionName = "Subscription";

        /// <summary>
        /// Default renewal period in days when a member renews their subscription.
        /// </summary>
        public int RenewalPeriodDays { get; set; } = 30;

        /// <summary>
        /// Default amount for renewal payment intent stub.
        /// </summary>
        public decimal RenewalAmount { get; set; } = 0;

        /// <summary>
        /// Currency for renewal payment intent stub.
        /// </summary>
        public string RenewalCurrency { get; set; } = "USD";
    }
}
