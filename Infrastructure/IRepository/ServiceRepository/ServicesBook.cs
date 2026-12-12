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
    public sealed class ServicesBook : EfCrudRepositoryBase<Book, BookDto, BookCommand>, IBookRepository
    {
        public ServicesBook(FreeBookDbContext context, ILogger<ServicesBook> logger)
            : base(context, logger) { }

        protected override DbSet<Book> DbSet => _context.books;

        protected override Expression<Func<Book, bool>> BaseFilter => b => b.CurrentState > 0;

        protected override BookDto MapToDto(Book entity) => entity.Adapt<BookDto>();

        protected override Book CreateEntity(BookCommand command) => new Book
        {
            Id = Guid.NewGuid(),
            Name = command.Name,
            AuthorId = command.AuthorId,
            Publisher = command.Publisher,
            PublishingDate = command.PublishingDate,
            ImageUrl = command.ImageUrl,
            ImageThumbnailUrl = command.ImageThumbnailUrl,
            ImagePublicId = command.ImagePublicId,
            Hall = command.Hall,
            IsAvailableForRental = command.IsAvailableForRental,
            Description = command.Description,
            CategoryId = command.CategoryId,
            SubCategoryId = command.SubCategoryId,
            CurrentState = (int)Helper.ECurrentState.Active
        };

        protected override void UpdateEntity(Book entity, BookCommand command)
        {
            entity.Name = command.Name;
            entity.AuthorId = command.AuthorId;
            entity.Publisher = command.Publisher;
            entity.PublishingDate = command.PublishingDate;
            entity.ImageUrl = command.ImageUrl;
            entity.ImageThumbnailUrl = command.ImageThumbnailUrl;
            entity.ImagePublicId = command.ImagePublicId;
            entity.Hall = command.Hall;
            entity.IsAvailableForRental = command.IsAvailableForRental;
            entity.Description = command.Description;
            entity.CategoryId = command.CategoryId;
            entity.SubCategoryId = command.SubCategoryId;
            entity.CurrentState = (int)Helper.ECurrentState.Active;
        }

        public async Task<Result<List<BookDto>>> GetFilteredAsync(Guid? authorId, Guid? categoryId, string? filter)
        {
            try
            {
                var query = DashboardReportQueries.ActiveBooks(_context, authorId, categoryId);
                if (ListFilters.Matches(filter, ListFilters.WithoutCopies))
                {
                    query = query.Where(book => !book.Copies.Any());
                }

                var books = await query
                    .Include(b => b.Author)
                    .Include(b => b.Category)
                    .Include(b => b.SubCategory)
                    .OrderBy(b => b.Name)
                    .ToListAsync();

                return Result.Success(books.Select(MapToDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting filtered books");
                return Result.Failure<List<BookDto>>(ErrorCodes.GetFilteredError, "Failed to get filtered books", ex.Message);
            }
        }

        public override async Task<Result<BookDto?>> FindByAsync(string name)
        {
            try
            {
                var trimmed = name.Trim();
                var entity = await DbSet.AsNoTracking()
                    .Include(b => b.Author)
                    .Include(b => b.Category)
                    .Include(b => b.SubCategory)
                    .FirstOrDefaultAsync(b => b.Name.Equals(trimmed) && b.CurrentState > 0);
                return Result.Success<BookDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding book by name {Name}", name);
                return Result.Failure<BookDto?>(ErrorCodes.FindError, "Failed to find book", ex.Message);
            }
        }

        public override async Task<Result<BookDto?>> FindByIdAsync(Guid id)
        {
            try
            {
                var entity = await DbSet.AsNoTracking()
                    .Include(b => b.Author)
                    .Include(b => b.Category)
                    .Include(b => b.SubCategory)
                    .FirstOrDefaultAsync(b => b.Id == id && b.CurrentState > 0);
                return Result.Success<BookDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding book by id {Id}", id);
                return Result.Failure<BookDto?>(ErrorCodes.FindError, "Failed to find book", ex.Message);
            }
        }

        public override async Task<Result<bool>> DeleteAsync(Guid id)
        {
            try
            {
                var entity = await DbSet.FirstOrDefaultAsync(b => b.Id == id && b.CurrentState > 0);
                if (entity is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Book with id {id} not found");

                entity.CurrentState = (int)Helper.ECurrentState.Delete;
                DbSet.Update(entity);
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting book {Id}", id);
                return Result.Failure<bool>(ErrorCodes.DeleteError, "Failed to delete book", ex.Message);
            }
        }

        protected override IQueryable<Book> BuildQuery() => base.BuildQuery()
            .Include(b => b.Author)
            .Include(b => b.Category)
            .Include(b => b.SubCategory)
            .OrderBy(b => b.Name);
    }
}
