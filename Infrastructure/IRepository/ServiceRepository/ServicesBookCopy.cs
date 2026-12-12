using System;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Common;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Mapster;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Infrastructure.IRepository.ServiceRepository
{
    public sealed class ServicesBookCopy : EfCrudRepositoryBase<BookCopy, BookCopyDto, BookCopyCommand>, IBookCopyRepository
    {
        public ServicesBookCopy(FreeBookDbContext context, ILogger<ServicesBookCopy> logger)
            : base(context, logger) { }

        protected override DbSet<BookCopy> DbSet => _context.BookCopies;

        protected override BookCopyDto MapToDto(BookCopy entity) => entity.Adapt<BookCopyDto>();

        protected override BookCopy CreateEntity(BookCopyCommand command) => new BookCopy
        {
            Id = Guid.NewGuid(),
            BookId = command.BookId,
            IsAvailableForRental = command.IsAvailableForRental,
            EditionNumber = command.EditionNumber,
            SerialNumber = command.SerialNumber
        };

        protected override void UpdateEntity(BookCopy entity, BookCopyCommand command)
        {
            entity.BookId = command.BookId;
            entity.IsAvailableForRental = command.IsAvailableForRental;
            entity.EditionNumber = command.EditionNumber;
            entity.SerialNumber = command.SerialNumber;
        }

        public async Task<Result<List<BookCopyDto>>> GetFilteredAsync(Guid? authorId, Guid? categoryId, string? filter)
        {
            try
            {
                var query = DashboardReportQueries.ActiveBookCopies(_context, authorId, categoryId);
                if (ListFilters.Matches(filter, ListFilters.Available))
                {
                    query = query.Where(copy => copy.IsAvailableForRental);
                }
                else if (ListFilters.Matches(filter, ListFilters.Rented))
                {
                    query = query.Where(copy => !copy.IsAvailableForRental);
                }

                var bookCopies = await query
                    .Include(c => c.Book)
                    .OrderBy(c => c.Book != null ? c.Book.Name : "")
                    .ToListAsync();

                return Result.Success(bookCopies.Select(MapToDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting filtered book copies");
                return Result.Failure<List<BookCopyDto>>(ErrorCodes.GetFilteredError, "Failed to get filtered book copies", ex.Message);
            }
        }

        public override async Task<Result<BookCopyDto?>> FindByAsync(string name)
        {
            try
            {
                var trimmed = name.Trim();
                var entity = await DbSet.AsNoTracking()
                    .Include(c => c.Book)
                    .FirstOrDefaultAsync(c => c.Book != null && c.Book.Name.Equals(trimmed));
                return Result.Success<BookCopyDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding book copy by name {Name}", name);
                return Result.Failure<BookCopyDto?>(ErrorCodes.FindError, "Failed to find book copy", ex.Message);
            }
        }

        public override async Task<Result<BookCopyDto?>> FindByIdAsync(Guid id)
        {
            try
            {
                var entity = await DbSet.AsNoTracking()
                    .Include(c => c.Book)
                    .FirstOrDefaultAsync(c => c.Id == id);
                return Result.Success<BookCopyDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding book copy by id {Id}", id);
                return Result.Failure<BookCopyDto?>(ErrorCodes.FindError, "Failed to find book copy", ex.Message);
            }
        }

        protected override IQueryable<BookCopy> BuildQuery() => base.BuildQuery()
            .Include(c => c.Book)
            .OrderBy(c => c.Book != null ? c.Book.Name : "");
    }
}
