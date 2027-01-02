using System;
using Domin.Entity;
using Infrastructure.Data;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.IRepository.ServiceRepository
{
    /// <summary>
    /// Read-only EF projections for the Reports area. Every query materializes a scalar
    /// report DTO; no entity instances are returned to the web layer.
    /// </summary>
    internal static class ReportQueries
    {
        internal static IQueryable<OverdueBookReport> OverdueBooks(FreeBookDbContext context, DateTime now) =>
            from rental in context.Rentals.AsNoTracking()
            from copy in rental.RentalCopies
            where copy.ReturnDate == null && copy.EndDate < now
            orderby rental.StartDate, copy.RentalDate
            select new OverdueBookReport
            {
                SubscriberName = rental.Subscriber != null
                    ? rental.Subscriber.FirstName + " " + rental.Subscriber.LastName
                    : null,
                BookName = copy.BookCopy != null && copy.BookCopy.Book != null
                    ? copy.BookCopy.Book.Name
                    : null,
                RentalDate = copy.RentalDate,
                EndDate = copy.EndDate,
                PenaltyPaid = rental.PenaltyPaid
            };

        internal static IQueryable<PopularBookReport> PopularBooks(
            FreeBookDbContext context,
            DateTime? dateFrom = null,
            DateTime? dateTo = null,
            Guid? categoryId = null,
            Guid? authorId = null)
        {
            var query = from rentalCopy in context.RentalCopies.AsNoTracking()
                        join bookCopy in context.BookCopies.AsNoTracking() on rentalCopy.BookCopyId equals bookCopy.Id
                        join book in context.books.AsNoTracking() on bookCopy.BookId equals book.Id
                        join rental in context.Rentals.AsNoTracking() on rentalCopy.RentalId equals rental.Id
                        select new { rentalCopy, bookCopy, book, rental };

            if (dateFrom.HasValue)
            {
                var fromUtc = DateTime.SpecifyKind(dateFrom.Value.Date, DateTimeKind.Utc);
                query = query.Where(x => x.rental.StartDate >= fromUtc);
            }

            if (dateTo.HasValue)
            {
                var toUtc = DateTime.SpecifyKind(dateTo.Value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);
                query = query.Where(x => x.rental.StartDate <= toUtc);
            }

            if (categoryId.HasValue)
            {
                query = query.Where(x => x.book.CategoryId == categoryId.Value);
            }

            if (authorId.HasValue)
            {
                query = query.Where(x => x.book.AuthorId == authorId.Value);
            }

            return from x in query
                   group x by new
                   {
                       x.book.Id,
                       x.book.Name,
                       AuthorName = x.book.Author != null ? x.book.Author.Name : null,
                       CategoryName = x.book.Category != null ? x.book.Category.Name : null
                   }
                   into grouped
                   select new PopularBookReport
                   {
                       BookId = grouped.Key.Id,
                       BookName = grouped.Key.Name,
                       AuthorName = grouped.Key.AuthorName,
                       CategoryName = grouped.Key.CategoryName,
                       RentalCount = grouped.Count()
                   };
        }

        internal static IQueryable<PopularBookReport> PopularBooks(FreeBookDbContext context) =>
            PopularBooks(context, null, null, null, null);

        internal static IQueryable<ActiveSubscriberReport> ActiveSubscribers(FreeBookDbContext context, DateTime now) =>
            from subscriber in context.Subscribers.AsNoTracking()
            where subscriber.Subscriptions.Any(subscription =>
                subscription.StartDate <= now && subscription.EndDate >= now)
            orderby subscriber.FirstName, subscriber.LastName
            select new ActiveSubscriberReport
            {
                Id = subscriber.Id,
                FullName = subscriber.FirstName + " " + subscriber.LastName,
                NationalId = subscriber.NationalId,
                MobileNumber = subscriber.MobileNumber,
                Email = subscriber.Email,
                AreaName = subscriber.Area != null ? subscriber.Area.Name : null,
                GovernorateName = subscriber.Governorate != null ? subscriber.Governorate.Name : null,
                ActiveSubscriptionEndDate = subscriber.Subscriptions
                    .Where(subscription => subscription.StartDate <= now && subscription.EndDate >= now)
                    .Select(subscription => (DateTime?)subscription.EndDate)
                    .Max()
            };

        internal static IQueryable<ExpiringSubscriptionReport> ExpiringSubscriptions(
            FreeBookDbContext context,
            DateTime now,
            DateTime future) =>
            from subscription in context.Subscriptions.AsNoTracking()
            where subscription.EndDate >= now && subscription.EndDate <= future
            orderby subscription.EndDate
            select new ExpiringSubscriptionReport
            {
                SubscriberName = subscription.Subscriber != null
                    ? subscription.Subscriber.FirstName + " " + subscription.Subscriber.LastName
                    : null,
                NationalId = subscription.Subscriber != null ? subscription.Subscriber.NationalId : null,
                MobileNumber = subscription.Subscriber != null ? subscription.Subscriber.MobileNumber : null,
                Email = subscription.Subscriber != null ? subscription.Subscriber.Email : null,
                StartDate = subscription.StartDate,
                EndDate = subscription.EndDate
            };

        internal static IQueryable<RentalHistoryReportRow> RentalHistoryRows(
            FreeBookDbContext context,
            Guid? subscriberId) =>
            from rental in context.Rentals.AsNoTracking()
            where !subscriberId.HasValue || rental.SubscriberId == subscriberId.Value
            from copy in rental.RentalCopies
            orderby rental.StartDate descending, copy.RentalDate
            select new RentalHistoryReportRow
            {
                RentalId = rental.Id,
                SubscriberName = rental.Subscriber != null
                    ? rental.Subscriber.FirstName + " " + rental.Subscriber.LastName
                    : null,
                BookName = copy.BookCopy != null && copy.BookCopy.Book != null
                    ? copy.BookCopy.Book.Name
                    : null,
                RentalDate = copy.RentalDate,
                EndDate = copy.EndDate,
                ReturnDate = copy.ReturnDate
            };

        internal static IQueryable<ReportFilterOption> RentalHistoryOptions(FreeBookDbContext context) =>
            ReportFilterQueries.SubscriberOptions(context);

        internal static IQueryable<BooksByCategoryReport> BooksByCategoryRows(FreeBookDbContext context) =>
            from book in context.books.AsNoTracking()
                .Where(book => book.CurrentState > 0 && book.CategoryId.HasValue)
            join category in context.categories.AsNoTracking()
                .Where(category => category.Currentstste > 0)
                on book.CategoryId equals category.Id
            group book by new { category.Id, category.Name } into grouped
            select new BooksByCategoryReport
            {
                CategoryName = grouped.Key.Name,
                Count = grouped.Count()
            };

        internal static IQueryable<BooksByAuthorReport> BooksByAuthorRows(FreeBookDbContext context) =>
            from book in context.books.AsNoTracking()
                .Where(book => book.CurrentState > 0 && book.AuthorId != Guid.Empty)
            join author in context.Authors.AsNoTracking()
                .Where(author => !author.IsDeleted)
                on book.AuthorId equals author.Id
            group book by new { author.Id, author.Name } into grouped
            select new BooksByAuthorReport
            {
                AuthorName = grouped.Key.Name,
                Count = grouped.Count()
            };

        /// <summary>
        /// Optimized implementation using multiple queries combined in memory.
        /// Works with both InMemory and SQL Server providers.
        /// </summary>
        internal static async Task<List<BookInventoryReport>> GetBookInventoryAsync(
            FreeBookDbContext context,
            BookInventoryQuery query)
        {
            var bookIds = await context.books.AsNoTracking()
                .Where(b => b.CurrentState > 0)
                .Where(b => !query.AuthorId.HasValue || b.AuthorId == query.AuthorId.Value)
                .Where(b => !query.CategoryId.HasValue || b.CategoryId == query.CategoryId.Value)
                .Where(b => !query.AvailableOnly || b.IsAvailableForRental)
                .Select(b => b.Id)
                .ToListAsync();

            var copyStats = await context.BookCopies.AsNoTracking()
                .Where(c => bookIds.Contains(c.BookId))
                .GroupBy(c => c.BookId)
                .Select(g => new
                {
                    BookId = g.Key,
                    TotalCopies = g.Count(),
                    AvailableCopies = g.Count(c => c.IsAvailableForRental)
                })
                .ToDictionaryAsync(x => x.BookId);

            var rentalStats = await context.RentalCopies.AsNoTracking()
                .Where(rc => rc.BookCopy != null && bookIds.Contains(rc.BookCopy.BookId))
                .GroupBy(rc => rc.BookCopy!.BookId)
                .Select(g => new { BookId = g.Key, RentalCount = g.Count() })
                .ToDictionaryAsync(x => x.BookId);

            var books = await context.books.AsNoTracking()
                .Where(b => bookIds.Contains(b.Id))
                .Include(b => b.Author)
                .Include(b => b.Category)
                .Include(b => b.SubCategory)
                .ToListAsync();

            return books.Select(b =>
            {
                copyStats.TryGetValue(b.Id, out var cs);
                rentalStats.TryGetValue(b.Id, out var rs);
                return new BookInventoryReport
                {
                    BookId = b.Id,
                    BookName = b.Name,
                    ImageThumbnailUrl = b.ImageThumbnailUrl,
                    ImageUrl = b.ImageUrl,
                    AuthorName = b.Author?.Name,
                    CategoryName = b.Category?.Name,
                    SubCategoryName = b.SubCategory?.Name,
                    Publisher = b.Publisher,
                    Hall = b.Hall,
                    IsAvailableForRental = b.IsAvailableForRental,
                    CopyCount = cs?.TotalCopies ?? 0,
                    AvailableCopyCount = cs?.AvailableCopies ?? 0,
                    RentalCount = rs?.RentalCount ?? 0
                };
            }).ToList();
        }

        // IQueryable version for SQL translation test only.
        // Uses a simplified query structure that translates to SQL.
        internal static IQueryable<BookInventoryReport> BookInventoryRows(
            FreeBookDbContext context,
            BookInventoryQuery query)
        {
            var baseBooks = context.books.AsNoTracking()
                .Where(b => b.CurrentState > 0)
                .Where(b => !query.AuthorId.HasValue || b.AuthorId == query.AuthorId.Value)
                .Where(b => !query.CategoryId.HasValue || b.CategoryId == query.CategoryId.Value)
                .Where(b => !query.AvailableOnly || b.IsAvailableForRental);

            // Simplified projection that translates to SQL with LEFT JOINs.
            return from b in baseBooks
                   join a in context.Authors.AsNoTracking() on b.AuthorId equals a.Id into authorGroup
                   from a in authorGroup.DefaultIfEmpty()
                   join c in context.categories.AsNoTracking() on b.CategoryId equals c.Id into categoryGroup
                   from c in categoryGroup.DefaultIfEmpty()
                   join sc in context.Subcategories.AsNoTracking() on b.SubCategoryId equals sc.Id into subCategoryGroup
                   from sc in subCategoryGroup.DefaultIfEmpty()
                   select new BookInventoryReport
                   {
                       BookId = b.Id,
                       BookName = b.Name,
                       ImageThumbnailUrl = b.ImageThumbnailUrl,
                       ImageUrl = b.ImageUrl,
                       AuthorName = a != null ? a.Name : null,
                       CategoryName = c != null ? c.Name : null,
                       SubCategoryName = sc != null ? sc.Name : null,
                       Publisher = b.Publisher,
                       Hall = b.Hall,
                       IsAvailableForRental = b.IsAvailableForRental,
                       CopyCount = context.BookCopies.AsNoTracking().Count(c => c.BookId == b.Id),
                       AvailableCopyCount = context.BookCopies.AsNoTracking().Count(c => c.BookId == b.Id && c.IsAvailableForRental),
                       RentalCount = context.RentalCopies.AsNoTracking().Count(r => r.BookCopy != null && r.BookCopy.BookId == b.Id)
                   };
        }

        internal static IQueryable<ReportFilterOption> AuthorOptions(FreeBookDbContext context) =>
            ReportFilterQueries.AuthorOptions(context);

        internal static IQueryable<ReportFilterOption> CategoryOptions(FreeBookDbContext context) =>
            ReportFilterQueries.CategoryOptions(context);

        /// <summary>
        /// Fines report rows with full details per rental.
        /// </summary>
        internal static IQueryable<FineReportRow> FineReportRows(
            FreeBookDbContext context,
            DateTime? dateFrom,
            DateTime? dateTo,
            Guid? subscriberId,
            FinePaymentStatus? paymentStatus)
        {
            var query = from rental in context.Rentals.AsNoTracking()
                        where rental.TotalFine.HasValue && rental.TotalFine.Value > 0
                        select rental;

            if (dateFrom.HasValue)
            {
                var fromUtc = DateTime.SpecifyKind(dateFrom.Value.Date, DateTimeKind.Utc);
                query = query.Where(r => r.StartDate >= fromUtc);
            }

            if (dateTo.HasValue)
            {
                var toUtc = DateTime.SpecifyKind(dateTo.Value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);
                query = query.Where(r => r.StartDate <= toUtc);
            }

            if (subscriberId.HasValue)
            {
                query = query.Where(r => r.SubscriberId == subscriberId.Value);
            }

            if (paymentStatus.HasValue)
            {
                if (paymentStatus == FinePaymentStatus.Paid)
                    query = query.Where(r => r.PenaltyPaid);
                else if (paymentStatus == FinePaymentStatus.Pending)
                    query = query.Where(r => !r.PenaltyPaid);
            }

            return from rental in query
                   join subscriber in context.Subscribers.AsNoTracking()
                       on rental.SubscriberId equals subscriber.Id
                   from copy in rental.RentalCopies.DefaultIfEmpty()
                   join bookCopy in context.BookCopies.AsNoTracking()
                       on copy.BookCopyId equals bookCopy.Id into bookCopyGroup
                   from bookCopy in bookCopyGroup.DefaultIfEmpty()
                   join book in context.books.AsNoTracking()
                       on bookCopy.BookId equals book.Id into bookGroup
                   from book in bookGroup.DefaultIfEmpty()
                   join author in context.Authors.AsNoTracking()
                       on book.AuthorId equals author.Id into authorGroup
                   from author in authorGroup.DefaultIfEmpty()
                   join category in context.categories.AsNoTracking()
                       on book.CategoryId equals category.Id into categoryGroup
                   from category in categoryGroup.DefaultIfEmpty()
                   orderby rental.StartDate descending
                   select new FineReportRow
                   {
                       RentalId = rental.Id,
                       SubscriberName = subscriber.FirstName + " " + subscriber.LastName,
                       SubscriberNationalId = subscriber.NationalId,
                       SubscriberMobile = subscriber.MobileNumber,
                       BookName = book != null ? book.Name : null,
                       AuthorName = author != null ? author.Name : null,
                       CategoryName = category != null ? category.Name : null,
                       RentalDate = rental.StartDate,
                       EndDate = copy.EndDate,
                       ReturnDate = copy.ReturnDate,
                       DaysOverdue = copy.ReturnDate.HasValue
                           ? (int)(copy.ReturnDate.Value - copy.EndDate).TotalDays
                           : (int)(DateTime.UtcNow - copy.EndDate).TotalDays,
                       FineAmount = rental.TotalFine.Value,
                       PenaltyPaid = rental.PenaltyPaid,
                       FineAppliedOn = rental.FineAppliedOn,
                       PenaltyPaidOn = rental.PenaltyPaidOn
                   };
        }

        /// <summary>
        /// Subscriber options for fines report filter dropdown.
        /// </summary>
        internal static IQueryable<ReportFilterOption> FineSubscriberOptions(FreeBookDbContext context) =>
            from subscriber in context.Subscribers.AsNoTracking()
            where subscriber.Subscriptions.Any()
            orderby subscriber.FirstName, subscriber.LastName
            select new ReportFilterOption
            {
                Id = subscriber.Id,
                Name = subscriber.FirstName + " " + subscriber.LastName
            };

        /// <summary>
        /// Category options for popular books report filter dropdown.
        /// </summary>
        internal static IQueryable<ReportFilterOption> PopularBooksCategoryOptions(FreeBookDbContext context) =>
            from category in context.categories.AsNoTracking()
            where category.Currentstste > 0
            orderby category.Name
            select new ReportFilterOption
            {
                Id = category.Id,
                Name = category.Name
            };

        /// <summary>
        /// Author options for popular books report filter dropdown.
        /// </summary>
        internal static IQueryable<ReportFilterOption> PopularBooksAuthorOptions(FreeBookDbContext context) =>
            from author in context.Authors.AsNoTracking()
            where !author.IsDeleted
            orderby author.Name
            select new ReportFilterOption
            {
                Id = author.Id,
                Name = author.Name
            };
    }
}
