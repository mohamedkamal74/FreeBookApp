using Domin.Entity;
using Infrastructure.Common;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Infrastructure.IRepository.ServiceRepository
{
    public sealed class ServicesPublicHome : IPublicHomeQueryService
    {
        private const int MaxTake = 24;
        private const int MaxTimelineTake = 20;

        private readonly FreeBookDbContext _context;
        private readonly ILogger<ServicesPublicHome> _logger;

        public ServicesPublicHome(FreeBookDbContext context, ILogger<ServicesPublicHome> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<Result<List<AvailableBookCardDto>>> GetAvailableBooksAsync(int take = 12)
        {
            try
            {
                var rows = await PublicHomeQueries.AvailableBooks(_context)
                    .Take(Math.Clamp(take, 1, MaxTake))
                    .ToListAsync();
                return Result.Success(rows);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading available books for the public home page");
                return Result.Failure<List<AvailableBookCardDto>>(
                    ErrorCodes.PublicHomeError,
                    "Failed to load available books",
                    ex.Message);
            }
        }

        public async Task<Result<CatalogPageDto>> GetCatalogAsync(CatalogQuery query)
        {
            try
            {
                var normalized = (query ?? new CatalogQuery()).Normalize();
                var filtered = PublicHomeQueries.FilteredBooks(_context, normalized);
                var totalCount = await filtered.CountAsync();
                var pageSize = normalized.PageSize;
                var totalPages = totalCount == 0
                    ? 1
                    : (int)Math.Ceiling(totalCount / (double)pageSize);
                var page = Math.Min(normalized.Page, totalPages);
                normalized.Page = page;

                var items = await PublicHomeQueries
                    .Catalog(_context, normalized)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync();
                var categories = await PublicHomeQueries.ActiveCategories(_context).ToListAsync();

                return Result.Success(new CatalogPageDto
                {
                    Items = items,
                    Categories = categories,
                    Page = page,
                    PageSize = pageSize,
                    TotalCount = totalCount
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading the public catalog");
                return Result.Failure<CatalogPageDto>(
                    ErrorCodes.PublicHomeError,
                    "Failed to load catalog",
                    ex.Message);
            }
        }

        public async Task<Result<BookDetailsDto?>> GetBookDetailsAsync(Guid bookId)
        {
            if (bookId == Guid.Empty)
                return Result.Success<BookDetailsDto?>(null);

            try
            {
                var details = await PublicHomeQueries.BookDetails(_context, bookId).FirstOrDefaultAsync();
                if (details is null)
                    return Result.Success<BookDetailsDto?>(null);

                var relatedQuery = details.CategoryId.HasValue
                    ? new CatalogQuery
                    {
                        CategoryId = details.CategoryId,
                        AvailableOnly = true,
                        PageSize = 4
                    }
                    : new CatalogQuery
                    {
                        Author = details.AuthorName,
                        AvailableOnly = true,
                        PageSize = 4
                    };

                details.RelatedBooks = await PublicHomeQueries
                    .Catalog(_context, relatedQuery, excludeBookId: details.BookId)
                    .Take(4)
                    .ToListAsync();

                return Result.Success<BookDetailsDto?>(details);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading public book details for {BookId}", bookId);
                return Result.Failure<BookDetailsDto?>(
                    ErrorCodes.PublicHomeError,
                    "Failed to load book details",
                    ex.Message);
            }
        }

        public async Task<Result<MemberHomeSummaryDto>> GetMemberSummaryAsync(string applicationUserId)
        {
            if (string.IsNullOrWhiteSpace(applicationUserId))
                return Result.Failure<MemberHomeSummaryDto>(ErrorCodes.NotFound, "User is required");

            try
            {
                var now = DateTime.UtcNow;
                var subscriber = await _context.Subscribers
                    .AsNoTracking()
                    .Where(x => x.ApplicationUserId == applicationUserId)
                    .Select(x => new { x.Id })
                    .FirstOrDefaultAsync();

                if (subscriber is null)
                {
                    return Result.Success(new MemberHomeSummaryDto());
                }

                var pendingRequests = await _context.RentalRequests
                    .AsNoTracking()
                    .CountAsync(x => x.SubscriberId == subscriber.Id && x.Status == RentalRequestStatus.Pending);

                var activeCopies = await _context.RentalCopies
                    .AsNoTracking()
                    .Where(x => x.ReturnDate == null && x.Rental != null && x.Rental.SubscriberId == subscriber.Id)
                    .Select(x => new { x.EndDate })
                    .ToListAsync();

                var activeSubscriptionEnd = await _context.Subscriptions
                    .AsNoTracking()
                    .Where(x => x.SubscriberId == subscriber.Id && x.StartDate <= now && x.EndDate >= now)
                    .OrderByDescending(x => x.EndDate)
                    .Select(x => (DateTime?)x.EndDate)
                    .FirstOrDefaultAsync();

                return Result.Success(new MemberHomeSummaryDto
                {
                    PendingRequestsCount = pendingRequests,
                    ActiveRentalsCount = activeCopies.Count,
                    OverdueRentalsCount = activeCopies.Count(x => x.EndDate < now),
                    HasActiveSubscription = activeSubscriptionEnd.HasValue,
                    SubscriptionEndDate = activeSubscriptionEnd
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading member home summary for {ApplicationUserId}", applicationUserId);
                return Result.Failure<MemberHomeSummaryDto>(ErrorCodes.PublicHomeError, "Failed to load member summary", ex.Message);
            }
        }

        public async Task<Result<List<AdminTimelineItemDto>>> GetAdminTimelineAsync(int take = 10)
        {
            try
            {
                var size = Math.Clamp(take, 1, MaxTimelineTake);

                var subscriptions = await _context.Subscriptions
                    .AsNoTracking()
                    .OrderByDescending(x => x.CreatedOn)
                    .Take(size)
                    .Select(x => new AdminTimelineItemDto
                    {
                        EventType = x.RenewalPaymentIntentId != null ? AdminTimelineEventType.Renewal : AdminTimelineEventType.NewSubscription,
                        SubscriberName = ((x.Subscriber!.FirstName ?? "") + " " + (x.Subscriber!.LastName ?? "")).Trim(),
                        OccurredOn = x.CreatedOn,
                        // Manual subscriptions have no price field, but renewals do:
                        // the linked payment intent keeps the real amount and result.
                        Amount = x.RenewalPaymentIntent != null ? x.RenewalPaymentIntent.Amount : (decimal?)null,
                        Currency = x.RenewalPaymentIntent != null ? x.RenewalPaymentIntent.Currency : null,
                        IsPaid = x.RenewalPaymentIntent != null
                            ? x.RenewalPaymentIntent.Status == "Succeeded"
                            : (bool?)null
                    })
                    .ToListAsync();

                var fines = await _context.Rentals
                    .AsNoTracking()
                    .Where(x => x.TotalFine.HasValue && x.TotalFine.Value > 0)
                    .OrderByDescending(x => x.FineAppliedOn ?? x.StartDate)
                    .Take(size)
                    .Select(x => new AdminTimelineItemDto
                    {
                        EventType = AdminTimelineEventType.Fine,
                        SubscriberName = ((x.Subscriber!.FirstName ?? "") + " " + (x.Subscriber!.LastName ?? "")).Trim(),
                        // Legacy rows have no application timestamp; fall back to
                        // the rental date until the fine job next stamps them.
                        OccurredOn = x.FineAppliedOn ?? x.StartDate,
                        Amount = x.TotalFine,
                        IsPaid = x.PenaltyPaid
                    })
                    .ToListAsync();

                var timeline = subscriptions
                    .Concat(fines)
                    .OrderByDescending(x => x.OccurredOn)
                    .Take(size)
                    .ToList();

                return Result.Success(timeline);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading admin home timeline");
                return Result.Failure<List<AdminTimelineItemDto>>(ErrorCodes.PublicHomeError, "Failed to load admin timeline", ex.Message);
            }
        }
    }
}
