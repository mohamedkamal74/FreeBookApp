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
    public sealed class ServicesSubscriber : EfCrudRepositoryBase<Subscriber, SubscriberDto, SubscriberCommand>, ISubscriberRepository
    {
        public ServicesSubscriber(FreeBookDbContext context, ILogger<ServicesSubscriber> logger)
            : base(context, logger) { }

        protected override DbSet<Subscriber> DbSet => _context.Subscribers;

        protected override SubscriberDto MapToDto(Subscriber entity) => entity.Adapt<SubscriberDto>();

        protected override Subscriber CreateEntity(SubscriberCommand command)
        {
            var nationalId = command.NationalId?.Trim() ?? string.Empty;
            return new Subscriber
            {
                Id = Guid.NewGuid(),
                FirstName = command.FirstName,
                LastName = command.LastName,
                DateOfBirth = command.DateOfBirth,
                NationalId = nationalId,
                MobileNumber = command.MobileNumber,
                HasWhatsApp = command.HasWhatsApp,
                Email = command.Email,
                ImageUrl = command.ImageUrl,
                ImageThumbnailUrl = command.ImageThumbnailUrl,
                AreaId = command.AreaId,
                GovernorateId = command.GovernorateId,
                Address = command.Address,
                IsBlackListed = command.IsBlackListed,
                PreferredCulture = string.IsNullOrWhiteSpace(command.PreferredCulture)
                    ? null
                    : command.PreferredCulture,
                ApplicationUserId = string.IsNullOrWhiteSpace(command.ApplicationUserId)
                    ? null
                    : command.ApplicationUserId
            };
        }

        protected override void UpdateEntity(Subscriber entity, SubscriberCommand command)
        {
            var nationalId = command.NationalId?.Trim() ?? string.Empty;
            entity.FirstName = command.FirstName;
            entity.LastName = command.LastName;
            entity.DateOfBirth = command.DateOfBirth;
            entity.NationalId = nationalId;
            entity.MobileNumber = command.MobileNumber;
            entity.HasWhatsApp = command.HasWhatsApp;
            entity.Email = command.Email;
            entity.ImageUrl = command.ImageUrl;
            entity.ImageThumbnailUrl = command.ImageThumbnailUrl;
            entity.AreaId = command.AreaId;
            entity.GovernorateId = command.GovernorateId;
            entity.Address = command.Address;
            entity.IsBlackListed = command.IsBlackListed;
            entity.PreferredCulture = string.IsNullOrWhiteSpace(command.PreferredCulture)
                ? null
                : command.PreferredCulture;
            entity.ApplicationUserId = string.IsNullOrWhiteSpace(command.ApplicationUserId)
                ? null
                : command.ApplicationUserId;
        }

        public async Task<Result<List<SubscriberDto>>> GetBlacklistedSubscribersAsync()
        {
            try
            {
                var subscribers = await DbSet.AsNoTracking()
                    .Include(s => s.Area)
                    .Include(s => s.Governorate)
                    .Include(s => s.Subscriptions)
                    .Where(s => s.IsBlackListed)
                    .OrderBy(s => s.FirstName)
                    .ThenBy(s => s.LastName)
                    .ToListAsync();
                return Result.Success(subscribers.Select(MapToDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting blacklisted subscribers");
                return Result.Failure<List<SubscriberDto>>(ErrorCodes.GetBlacklistedError, "Failed to get blacklisted subscribers", ex.Message);
            }
        }

        public async Task<Result<List<SubscriberDto>>> GetFilteredAsync(string? filter)
        {
            return ListFilters.Matches(filter, ListFilters.Blacklisted)
                ? await GetBlacklistedSubscribersAsync()
                : await GetAllAsync();
        }

        public override async Task<Result<SubscriberDto?>> FindByAsync(string name)
        {
            try
            {
                var trimmed = name.Trim();
                var entity = await DbSet.AsNoTracking()
                    .Include(s => s.Area)
                    .Include(s => s.Governorate)
                    .Include(s => s.Subscriptions)
                    .FirstOrDefaultAsync(s => (s.FirstName + " " + s.LastName).Equals(trimmed));
                return Result.Success<SubscriberDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding subscriber by name {Name}", name);
                return Result.Failure<SubscriberDto?>(ErrorCodes.FindError, "Failed to find subscriber", ex.Message);
            }
        }

        public async Task<Result<SubscriberDto?>> FindByEmailAsync(string email)
        {
            try
            {
                var trimmed = email.Trim();
                var entity = await DbSet.AsNoTracking()
                    .Include(s => s.Area)
                    .Include(s => s.Governorate)
                    .Include(s => s.Subscriptions)
                    .FirstOrDefaultAsync(s => s.Email == trimmed);
                return Result.Success<SubscriberDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding subscriber by email {Email}", email);
                return Result.Failure<SubscriberDto?>(ErrorCodes.FindError, "Failed to find subscriber", ex.Message);
            }
        }

        public override async Task<Result<SubscriberDto?>> FindByIdAsync(Guid id)
        {
            try
            {
                var entity = await DbSet.AsNoTracking()
                    .Include(s => s.Area)
                    .Include(s => s.Governorate)
                    .Include(s => s.Subscriptions)
                    .Include(s => s.Rentals)
                    .FirstOrDefaultAsync(s => s.Id == id);
                return Result.Success<SubscriberDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error finding subscriber by id {Id}", id);
                return Result.Failure<SubscriberDto?>(ErrorCodes.FindError, "Failed to find subscriber", ex.Message);
            }
        }

        public override async Task<Result<bool>> SaveAsync(SubscriberCommand command, Guid? id = null)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(command.ApplicationUserId))
                {
                    if (!await _context.Users.AnyAsync(u => u.Id == command.ApplicationUserId))
                        return Result.Failure<bool>(ErrorCodes.UserNotFound, "Linked user not found");

                    var alreadyLinked = await _context.Subscribers.AnyAsync(s =>
                        s.ApplicationUserId == command.ApplicationUserId && s.Id != (id ?? Guid.Empty));
                    if (alreadyLinked)
                        return Result.Failure<bool>(ErrorCodes.UserAlreadyLinked, "Linked user already belongs to another subscriber");
                }

                var nationalId = command.NationalId?.Trim() ?? string.Empty;
                if (nationalId.Length > 0)
                {
                    var duplicateNationalId = await _context.Subscribers.AnyAsync(s =>
                        s.NationalId == nationalId && s.Id != (id ?? Guid.Empty));
                    if (duplicateNationalId)
                        return Result.Failure<bool>(ErrorCodes.NationalIdDuplicate, "National ID already belongs to another subscriber");
                }

                return await base.SaveAsync(command, id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving subscriber {Id}", id);
                return Result.Failure<bool>(ErrorCodes.SaveError, "Failed to save subscriber", ex.Message);
            }
        }

        protected override IQueryable<Subscriber> BuildQuery() => base.BuildQuery()
            .Include(s => s.Area)
            .Include(s => s.Governorate)
            .Include(s => s.Subscriptions)
            .OrderBy(s => s.FirstName)
            .ThenBy(s => s.LastName);
    }
}
