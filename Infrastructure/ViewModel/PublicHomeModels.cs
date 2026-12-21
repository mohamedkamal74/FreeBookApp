using System;
using System.Collections.Generic;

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

    /// <summary>Query parameters for the public catalog.</summary>
    public sealed class CatalogQuery
    {
        public const string SortTitle = "title";
        public const string SortNewest = "newest";
        public const string SortAuthor = "author";
        public const int DefaultPageSize = 12;
        public const int MaxPageSize = 48;

        public string? Q { get; set; }
        public Guid? CategoryId { get; set; }
        public string? Author { get; set; }
        public bool AvailableOnly { get; set; } = true;
        public string Sort { get; set; } = SortTitle;
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = DefaultPageSize;

        public CatalogQuery Normalize() => new()
        {
            Q = string.IsNullOrWhiteSpace(Q) ? null : Q.Trim(),
            CategoryId = CategoryId,
            Author = string.IsNullOrWhiteSpace(Author) ? null : Author.Trim(),
            AvailableOnly = AvailableOnly,
            Sort = NormalizeSort(Sort),
            Page = Page < 1 ? 1 : Page,
            PageSize = PageSize < 1 ? DefaultPageSize : Math.Min(PageSize, MaxPageSize)
        };

        public static string NormalizeSort(string? sort) =>
            string.IsNullOrWhiteSpace(sort)
                ? SortTitle
                : sort.Trim().ToLowerInvariant() switch
                {
                    SortNewest => SortNewest,
                    SortAuthor => SortAuthor,
                    _ => SortTitle
                };
    }

    public sealed class CatalogCategoryDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    /// <summary>One page of public catalog results plus filter options.</summary>
    public sealed class CatalogPageDto
    {
        public List<AvailableBookCardDto> Items { get; set; } = new();
        public List<CatalogCategoryDto> Categories { get; set; } = new();
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = CatalogQuery.DefaultPageSize;
        public int TotalCount { get; set; }

        public int TotalPages =>
            PageSize < 1 || TotalCount < 1
                ? 1
                : (int)Math.Ceiling(TotalCount / (double)PageSize);

        public bool HasPreviousPage => Page > 1;
        public bool HasNextPage => Page < TotalPages;
    }

    /// <summary>Public book details with availability and related titles.</summary>
    public sealed class BookDetailsDto
    {
        public Guid BookId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? AuthorName { get; set; }
        public Guid? CategoryId { get; set; }
        public string? CategoryName { get; set; }
        public string? Publisher { get; set; }
        public DateTime? PublishingDate { get; set; }
        public string? ImageUrl { get; set; }
        public string? ImageThumbnailUrl { get; set; }
        public bool IsAvailableForRental { get; set; }
        public int AvailableCopiesCount { get; set; }
        public int TotalCopiesCount { get; set; }
        public List<AvailableBookCardDto> RelatedBooks { get; set; } = new();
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
        public string? Currency { get; set; }
        public bool? IsPaid { get; set; }
    }

    /// <summary>Read-only model for the public home page.</summary>
    public sealed class PublicHomeViewModel
    {
        public CatalogPageDto Catalog { get; set; } = new();
        public CatalogQuery Query { get; set; } = new();
        public bool CatalogLoadFailed { get; set; }
        public MemberHomeSummaryDto? MemberSummary { get; set; }
        public List<AdminTimelineItemDto> AdminTimeline { get; set; } = new();
    }
}
