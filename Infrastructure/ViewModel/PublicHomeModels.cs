namespace Infrastructure.ViewModel
{
    /// <summary>Scalar card shown to everyone on the public home page.</summary>
    public sealed class AvailableBookCardDto
    {
        public Guid BookId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? AuthorName { get; set; }
        public string? CategoryName { get; set; }
        public string? ImageThumbnailUrl { get; set; }
        public string? ImageUrl { get; set; }
        public bool IsAvailableForRental { get; set; }
    }

    /// <summary>Compact summary for a signed-in normal user on the home page.</summary>
    public sealed class MemberHomeSummaryDto
    {
        public int PendingRequestsCount { get; set; }
        public int ActiveRentalsCount { get; set; }
        public int OverdueRentalsCount { get; set; }
        public bool HasActiveSubscription { get; set; }
        public DateTime? SubscriptionEndDate { get; set; }
    }

    public enum AdminTimelineEventType
    {
        NewSubscription = 0,
        Renewal = 1,
        Fine = 2
    }

    /// <summary>Single item in the admin home timeline.</summary>
    public sealed class AdminTimelineItemDto
    {
        public AdminTimelineEventType EventType { get; set; }
        public string SubscriberName { get; set; } = string.Empty;
        public DateTime OccurredOn { get; set; }
        public decimal? Amount { get; set; }
        public bool? IsPaid { get; set; }
    }

    /// <summary>Read-only model for the public home page.</summary>
    public sealed class PublicHomeViewModel
    {
        public List<AvailableBookCardDto> AvailableBooks { get; set; } = new();
        public MemberHomeSummaryDto? MemberSummary { get; set; }
        public List<AdminTimelineItemDto> AdminTimeline { get; set; } = new();
    }
}
