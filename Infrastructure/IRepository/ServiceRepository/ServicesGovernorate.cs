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
    public sealed class ServicesGovernorate : EfCrudRepositoryBase<Governorate, GovernorateDto, GovernorateCommand>, IServiceRepository<GovernorateDto, GovernorateCommand>
    {
        public ServicesGovernorate(FreeBookDbContext context, ILogger<ServicesGovernorate> logger)
            : base(context, logger) { }

        protected override DbSet<Governorate> DbSet => _context.Governorates;

        protected override GovernorateDto MapToDto(Governorate entity) => entity.Adapt<GovernorateDto>();

        protected override Governorate CreateEntity(GovernorateCommand command) => new Governorate
        {
            Id = Guid.NewGuid(),
            Name = command.Name
        };

        protected override void UpdateEntity(Governorate entity, GovernorateCommand command)
        {
            entity.Name = command.Name;
        }

        public override async Task<Result<GovernorateDto?>> FindByAsync(string name)
        {
            try
            {
                var trimmed = name.Trim();
                var entity = await DbSet.AsNoTracking()
                    .FirstOrDefaultAsync(g => g.Name.Equals(trimmed));
                return Result.Success<GovernorateDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding governorate by name {Name}", name);
                return Result.Failure<GovernorateDto?>(ErrorCodes.FindError, "Failed to find governorate", ex.Message);
            }
        }

        public override async Task<Result<GovernorateDto?>> FindByIdAsync(Guid id)
        {
            try
            {
                var entity = await DbSet.AsNoTracking()
                    .Include(g => g.Areas)
                    .FirstOrDefaultAsync(g => g.Id == id);
                return Result.Success<GovernorateDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding governorate by id {Id}", id);
                return Result.Failure<GovernorateDto?>(ErrorCodes.FindError, "Failed to find governorate", ex.Message);
            }
        }

        public override async Task<Result<bool>> DeleteAsync(Guid id)
        {
            try
            {
                var entity = await DbSet.FirstOrDefaultAsync(g => g.Id == id);
                if (entity is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"Governorate with id {id} not found");

                var hasAreas = await _context.Areas.AnyAsync(a => a.GovernorateId == id);
                var hasSubscribers = await _context.Subscribers.AnyAsync(s => s.GovernorateId == id);

                if (hasAreas || hasSubscribers)
                    return Result.Failure<bool>(ErrorCodes.ReferenceExists, "Cannot delete governorate with associated areas or subscribers");

                DbSet.Remove(entity);
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting governorate {Id}", id);
                return Result.Failure<bool>(ErrorCodes.DeleteError, "Failed to delete governorate", ex.Message);
            }
        }

        protected override IQueryable<Governorate> BuildQuery() => base.BuildQuery()
            .Include(g => g.Areas)
            .OrderBy(g => g.Name);
    }
}
