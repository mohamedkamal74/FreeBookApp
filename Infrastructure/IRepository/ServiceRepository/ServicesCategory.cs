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
    public sealed class ServicesCategory : EfCrudRepositoryBase<Category, CategoryDto, CategoryCommand>, IServiceRepository<CategoryDto, CategoryCommand>
    {
        public ServicesCategory(FreeBookDbContext context, ILogger<ServicesCategory> logger)
            : base(context, logger) { }

        protected override DbSet<Category> DbSet => _context.categories;

        protected override Expression<Func<Category, bool>> BaseFilter => c => c.Currentstste > 0;

        protected override CategoryDto MapToDto(Category entity) => entity.Adapt<CategoryDto>();

        protected override Category CreateEntity(CategoryCommand command) => new Category
        {
            Id = Guid.NewGuid(),
            Name = command.Name,
            Description = command.Description,
            Currentstste = (int)Helper.ECurrentState.Active
        };

        protected override void UpdateEntity(Category entity, CategoryCommand command)
        {
            entity.Name = command.Name;
            entity.Description = command.Description;
            entity.Currentstste = (int)Helper.ECurrentState.Active;
        }

        public override async Task<Result<CategoryDto?>> FindByAsync(string name)
        {
            try
            {
                var trimmed = name.Trim();
                var entity = await DbSet.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Name.Equals(trimmed) && c.Currentstste > 0);
                return Result.Success<CategoryDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding category by name {Name}", name);
                return Result.Failure<CategoryDto?>(ErrorCodes.FindError, "Failed to find category", ex.Message);
            }
        }

        public override async Task<Result<bool>> DeleteAsync(Guid id)
        {
            try
            {
                var entity = await DbSet.FirstOrDefaultAsync(c => c.Id == id && c.Currentstste > 0);
                if (entity is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Category with id {id} not found");

                entity.Currentstste = (int)Helper.ECurrentState.Delete;
                DbSet.Update(entity);
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting category {Id}", id);
                return Result.Failure<bool>(ErrorCodes.DeleteError, "Failed to delete category", ex.Message);
            }
        }

        protected override IQueryable<Category> BuildQuery() => base.BuildQuery().OrderBy(c => c.Name);
    }
}
