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
    public sealed class ServicesAuthor : EfCrudRepositoryBase<Author, AuthorDto, AuthorCommand>, IAuthorRepository
    {
        public ServicesAuthor(FreeBookDbContext context, ILogger<ServicesAuthor> logger)
            : base(context, logger) { }

        protected override DbSet<Author> DbSet => _context.Authors;

        protected override Expression<Func<Author, bool>> BaseFilter => a => !a.IsDeleted;

        protected override AuthorDto MapToDto(Author entity) => entity.Adapt<AuthorDto>();

        protected override Author CreateEntity(AuthorCommand command) => new Author
        {
            Id = Guid.NewGuid(),
            Name = command.Name,
            CreatedOn = DateTime.UtcNow
        };

        protected override void UpdateEntity(Author entity, AuthorCommand command)
        {
            entity.Name = command.Name;
            entity.LastUpdatedOn = DateTime.UtcNow;
        }

        public async Task<Result<List<AuthorDto>>> GetAllActiveAsync() => await GetAllAsync();

        public async Task<Result<AuthorDto?>> FindByNameAsync(string name)
        {
            try
            {
                var trimmed = name.Trim();
                var entity = await DbSet.AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Name.Equals(trimmed) && !a.IsDeleted);
                return Result.Success<AuthorDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding author by name {Name}", name);
                return Result.Failure<AuthorDto?>(ErrorCodes.FindError, "Failed to find author", ex.Message);
            }
        }

        public override async Task<Result<AuthorDto?>> FindByAsync(string name) => await FindByNameAsync(name);

        public override async Task<Result<bool>> DeleteAsync(Guid id)
        {
            try
            {
                var entity = await DbSet.FirstOrDefaultAsync(a => a.Id == id && !a.IsDeleted);
                if (entity is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Author with id {id} not found");

                entity.IsDeleted = true;
                DbSet.Update(entity);
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting author {Id}", id);
                return Result.Failure<bool>(ErrorCodes.DeleteError, "Failed to delete author", ex.Message);
            }
        }

        protected override IQueryable<Author> BuildQuery() => base.BuildQuery().OrderBy(a => a.Name);
    }
}
