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
    public sealed class ServicesSubCategory : EfCrudRepositoryBase<SubCategory, SubCategoryDto, SubCategoryCommand>, IServiceRepository<SubCategoryDto, SubCategoryCommand>
    {
        public ServicesSubCategory(FreeBookDbContext context, ILogger<ServicesSubCategory> logger)
            : base(context, logger) { }

        protected override DbSet<SubCategory> DbSet => _context.Subcategories;

        protected override Expression<Func<SubCategory, bool>> BaseFilter => sc => sc.Currentstate > 0;

        protected override SubCategoryDto MapToDto(SubCategory entity) => entity.Adapt<SubCategoryDto>();

        protected override SubCategory CreateEntity(SubCategoryCommand command) => new SubCategory
        {
            Id = Guid.NewGuid(),
            Name = command.Name,
            CategoryId = command.CategoryId,
            Currentstate = (int)Helper.ECurrentState.Active
        };

        protected override void UpdateEntity(SubCategory entity, SubCategoryCommand command)
        {
            entity.Name = command.Name;
            entity.CategoryId = command.CategoryId;
            entity.Currentstate = (int)Helper.ECurrentState.Active;
        }

        public override async Task<Result<SubCategoryDto?>> FindByAsync(string name)
        {
            try
            {
                var trimmed = name.Trim();
                var entity = await DbSet.AsNoTracking()
                    .FirstOrDefaultAsync(sc => sc.Name.Equals(trimmed) && sc.Currentstate > 0);
                return Result.Success<SubCategoryDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding subcategory by name {Name}", name);
                return Result.Failure<SubCategoryDto?>(ErrorCodes.FindError, "Failed to find subcategory", ex.Message);
            }
        }

        public override async Task<Result<bool>> DeleteAsync(Guid id)
        {
            try
            {
                var entity = await DbSet.FirstOrDefaultAsync(sc => sc.Id == id && sc.Currentstate > 0);
                if (entity is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Subcategory with id {id} not found");

                entity.Currentstate = (int)Helper.ECurrentState.Delete;
                DbSet.Update(entity);
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting subcategory {Id}", id);
                return Result.Failure<bool>(ErrorCodes.DeleteError, "Failed to delete subcategory", ex.Message);
            }
        }

        protected override IQueryable<SubCategory> BuildQuery() => base.BuildQuery().OrderBy(sc => sc.Name);
    }
}
