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
    public sealed class ServicesArea : EfCrudRepositoryBase<Area, AreaDto, AreaCommand>, IServiceRepository<AreaDto, AreaCommand>
    {
        public ServicesArea(FreeBookDbContext context, ILogger<ServicesArea> logger)
            : base(context, logger) { }

        protected override DbSet<Area> DbSet => _context.Areas;

        protected override AreaDto MapToDto(Area entity) => entity.Adapt<AreaDto>();

        protected override Area CreateEntity(AreaCommand command) => new Area
        {
            Id = Guid.NewGuid(),
            Name = command.Name,
            GovernorateId = command.GovernorateId
        };

        protected override void UpdateEntity(Area entity, AreaCommand command)
        {
            entity.Name = command.Name;
            entity.GovernorateId = command.GovernorateId;
        }

        public override async Task<Result<AreaDto?>> FindByAsync(string name)
        {
            try
            {
                var trimmed = name.Trim();
                var entity = await DbSet.AsNoTracking()
                    .Include(a => a.Governorate)
                    .FirstOrDefaultAsync(a => a.Name.Equals(trimmed));
                return Result.Success<AreaDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding area by name {Name}", name);
                return Result.Failure<AreaDto?>(ErrorCodes.FindError, "Failed to find area", ex.Message);
            }
        }

        public override async Task<Result<AreaDto?>> FindByIdAsync(Guid id)
        {
            try
            {
                var entity = await DbSet.AsNoTracking()
                    .Include(a => a.Governorate)
                    .FirstOrDefaultAsync(a => a.Id == id);
                return Result.Success<AreaDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding area by id {Id}", id);
                return Result.Failure<AreaDto?>(ErrorCodes.FindError, "Failed to find area", ex.Message);
            }
        }

        public override async Task<Result<bool>> DeleteAsync(Guid id)
        {
            try
            {
                var entity = await DbSet.FirstOrDefaultAsync(a => a.Id == id);
                if (entity is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Area with id {id} not found");

                var hasSubscribers = await _context.Subscribers.AnyAsync(s => s.AreaId == id);
                if (hasSubscribers)
                    return Result.Failure<bool>(ErrorCodes.ReferenceExists, "Cannot delete area with associated subscribers");

                DbSet.Remove(entity);
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting area {Id}", id);
                return Result.Failure<bool>(ErrorCodes.DeleteError, "Failed to delete area", ex.Message);
            }
        }

        protected override IQueryable<Area> BuildQuery() => base.BuildQuery()
            .Include(a => a.Governorate)
            .OrderBy(a => a.Governorate != null ? a.Governorate.Name : "")
            .ThenBy(a => a.Name);
    }
}
