using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Infrastructure.Common;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Infrastructure.IRepository.ServiceRepository
{
    /// <summary>
    /// Generic EF Core implementation of <see cref="IServiceRepository{TDto, TCommand}"/>.
    /// Derived classes only provide entity/DDL-specific logic:
    ///   - The root <see cref="DbSet{TEntity}"/>                      (required)
    ///   - How to map <typeparamref name="TEntity"/> → <typeparamref name="TDto"/> (required)
    ///   - How to apply a <typeparamref name="TCommand"/> to an entity (required)
    ///   - Optional base query filter (e.g. soft-delete flag)         (optional)
    /// </summary>
    /// <typeparam name="TEntity">Persistence entity type.</typeparam>
    /// <typeparam name="TDto">Data-transfer object returned to callers.</typeparam>
    /// <typeparam name="TCommand">Command DTO used for create / update.</typeparam>
    public abstract class EfCrudRepositoryBase<TEntity, TDto, TCommand> : IServiceRepository<TDto, TCommand>
        where TEntity : class
        where TDto : class
        where TCommand : class
    {
        protected readonly FreeBookDbContext _context;
        protected readonly ILogger _logger;

        protected EfCrudRepositoryBase(FreeBookDbContext context, ILogger logger)
        {
            _context = context;
            _logger = logger;
        }

        /// <summary>The <see cref="DbSet{TEntity}"/> this repository operates on.</summary>
        protected abstract DbSet<TEntity> DbSet { get; }

        /// <summary>Optional base predicate applied to every read (e.g. <c>x => x.IsDeleted == false</c>).</summary>
        protected virtual Expression<Func<TEntity, bool>>? BaseFilter => null;

        /// <summary>Map a tracked entity to its DTO representation.</summary>
        protected abstract TDto MapToDto(TEntity entity);

        /// <summary>Create a new entity instance from a create command.</summary>
        protected abstract TEntity CreateEntity(TCommand command);

        /// <summary>Apply an update command to an existing tracked entity.</summary>
        protected abstract void UpdateEntity(TEntity entity, TCommand command);

        /// <summary>Build the base query used by <see cref="GetAllAsync"/> and <see cref="FindByIdAsync"/>.
        /// Override to add <c>Include</c>s or change ordering.</summary>
        protected virtual IQueryable<TEntity> BuildQuery() => DbSet.AsNoTracking().WhereIf(BaseFilter);

        // ---------- IServiceRepository implementation ----------

        public virtual async Task<Result<List<TDto>>> GetAllAsync()
        {
            try
            {
                var entities = await BuildQuery().ToListAsync();
                return Result.Success(entities.Select(MapToDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting all {Entity}", typeof(TEntity).Name);
                return Result.Failure<List<TDto>>(ErrorCodes.GetAllError, $"Failed to get {typeof(TEntity).Name}s", ex.Message);
            }
        }

        public virtual async Task<Result<TDto?>> FindByIdAsync(Guid id)
        {
            try
            {
                var query = BuildQuery();
                var entity = await query.FirstOrDefaultAsync(e => EF.Property<Guid>(e, "Id") == id);
                return Result.Success<TDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding {Entity} by id {Id}", typeof(TEntity).Name, id);
                return Result.Failure<TDto?>(ErrorCodes.FindError, $"Failed to find {typeof(TEntity).Name}", ex.Message);
            }
        }

        public virtual async Task<Result<TDto?>> FindByAsync(string name)
        {
            // Default: not implemented. Derived classes that support name lookup override this.
            return await Task.FromResult(Result.Success<TDto?>(null));
        }

        public virtual async Task<Result<bool>> SaveAsync(TCommand command, Guid? id = null)
        {
            try
            {
                if (id is null || id == Guid.Empty)
                {
                    var entity = CreateEntity(command);
                    DbSet.Add(entity);
                }
                else
                {
                    var entity = await DbSet.FirstOrDefaultAsync(e => EF.Property<Guid>(e, "Id") == id.Value);
                    if (entity is null)
                        return Result.Failure<bool>(ErrorCodes.NotFound, $"{typeof(TEntity).Name} with id {id} not found");

                    UpdateEntity(entity, command);
                    DbSet.Update(entity);
                }

                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving {Entity} {Id}", typeof(TEntity).Name, id);
                return Result.Failure<bool>(ErrorCodes.SaveError, $"Failed to save {typeof(TEntity).Name}", ex.Message);
            }
        }

        public virtual async Task<Result<bool>> DeleteAsync(Guid id)
        {
            try
            {
                var entity = await DbSet.FirstOrDefaultAsync(e => EF.Property<Guid>(e, "Id") == id);
                if (entity is null)
                    return Result.Failure<bool>(ErrorCodes.NotFound, $"{typeof(TEntity).Name} with id {id} not found");

                // Default: hard delete. Override for soft delete.
                DbSet.Remove(entity);
                await _context.SaveChangesAsync();
                return Result.Success(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting {Entity} {Id}", typeof(TEntity).Name, id);
                return Result.Failure<bool>(ErrorCodes.DeleteError, $"Failed to delete {typeof(TEntity).Name}", ex.Message);
            }
        }
    }

    // Small helper to keep the base class clean
    internal static class QueryableExtensions
    {
        internal static IQueryable<T> WhereIf<T>(this IQueryable<T> query, Expression<Func<T, bool>>? predicate)
            => predicate is null ? query : query.Where(predicate);
    }
}
