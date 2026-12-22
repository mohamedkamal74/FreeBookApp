using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Domin.Entity;
using Infrastructure.Common;
using Infrastructure.Data;
using Infrastructure.IRepository;
using Infrastructure.ViewModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Infrastructure.IRepository.ServiceRepository
{
    /// <summary>
    /// Stores membership applications and owns the atomic approval transition: the
    /// request, the linked subscriber and the first subscription are written together.
    /// </summary>
    public sealed class ServicesMembershipRequest
        : EfCrudRepositoryBase<MembershipRequest, MembershipRequestDto, MembershipRequestCommand>,
          IMembershipRequestRepository
    {
        public ServicesMembershipRequest(FreeBookDbContext context, ILogger<ServicesMembershipRequest> logger)
            : base(context, logger) { }

        protected override DbSet<MembershipRequest> DbSet => _context.MembershipRequests;

        protected override IQueryable<MembershipRequest> BuildQuery() =>
            DbSet.AsNoTracking().OrderByDescending(x => x.CreatedOn);

        protected override MembershipRequestDto MapToDto(MembershipRequest entity) => new()
        {
            Id = entity.Id,
            ApplicationUserId = entity.ApplicationUserId,
            FirstName = entity.FirstName,
            LastName = entity.LastName,
            DateOfBirth = entity.DateOfBirth,
            NationalId = entity.NationalId,
            MobileNumber = entity.MobileNumber,
            HasWhatsApp = entity.HasWhatsApp,
            Email = entity.Email,
            AreaId = entity.AreaId,
            GovernorateId = entity.GovernorateId,
            Address = entity.Address,
            PreferredCulture = entity.PreferredCulture,
            CreatedOn = entity.CreatedOn,
            ReviewedOn = entity.ReviewedOn,
            ReviewedByUserId = entity.ReviewedByUserId,
            Status = (MembershipRequestStatusDto)entity.Status,
            RejectionReason = entity.RejectionReason
        };

        protected override MembershipRequest CreateEntity(MembershipRequestCommand command) => new()
        {
            Id = Guid.NewGuid(),
            ApplicationUserId = command.ApplicationUserId,
            FirstName = command.FirstName,
            LastName = command.LastName,
            DateOfBirth = command.DateOfBirth,
            NationalId = command.NationalId?.Trim() ?? string.Empty,
            MobileNumber = command.MobileNumber,
            HasWhatsApp = command.HasWhatsApp,
            Email = command.Email?.Trim() ?? string.Empty,
            AreaId = command.AreaId,
            GovernorateId = command.GovernorateId,
            Address = command.Address,
            PreferredCulture = command.PreferredCulture,
            CreatedOn = DateTime.UtcNow,
            Status = MembershipRequestStatus.Pending
        };

        protected override void UpdateEntity(MembershipRequest entity, MembershipRequestCommand command)
        {
            // A submitted application is immutable. Reapply creates a new row.
            throw new InvalidOperationException("Membership requests cannot be updated in place.");
        }

        public override async Task<Result<bool>> SaveAsync(MembershipRequestCommand command, Guid? id = null)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(command.ApplicationUserId))
                    return Result.Failure<bool>(ErrorCodes.UserRequired, "A signed-in user is required");

                if (await _context.Subscribers.AnyAsync(s => s.ApplicationUserId == command.ApplicationUserId))
                    return Result.Failure<bool>(ErrorCodes.UserAlreadyLinked, "User already has a membership");

                if (await DbSet.AnyAsync(x => x.ApplicationUserId == command.ApplicationUserId
                                              && x.Status == MembershipRequestStatus.Pending))
                    return Result.Failure<bool>(ErrorCodes.DuplicatePending, "A pending request already exists");

                return await base.SaveAsync(command, id);
            }
            catch (Exception ex) when (RentalWriteErrors.IsUniqueViolation(ex))
            {
                _logger.LogWarning(ex, "Duplicate pending membership request for {UserId}", command.ApplicationUserId);
                return Result.Failure<bool>(ErrorCodes.DuplicatePending, "A pending request already exists");
            }
            catch (Exception ex) when (RentalWriteErrors.IsForeignKeyViolation(ex))
            {
                _logger.LogWarning(ex, "Invalid area or governorate saving membership request for {UserId}", command.ApplicationUserId);
                return Result.Failure<bool>(ErrorCodes.InvalidRequest, "Membership request data is invalid");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving membership request for {UserId}", command.ApplicationUserId);
                return Result.Failure<bool>(ErrorCodes.SaveError, "Failed to save membership request", ex.Message);
            }
        }

        public async Task<Result<MembershipRequestDto?>> GetLatestByUserIdAsync(string userId)
        {
            try
            {
                var entity = await DbSet
                    .AsNoTracking()
                    .Where(x => x.ApplicationUserId == userId)
                    .OrderByDescending(x => x.CreatedOn)
                    .ThenByDescending(x => x.Id)
                    .FirstOrDefaultAsync();
                return Result.Success<MembershipRequestDto?>(entity is null ? null : MapToDto(entity));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading membership request for {UserId}", userId);
                return Result.Failure<MembershipRequestDto?>(
                    ErrorCodes.GetAllError, "Failed to load membership request", ex.Message);
            }
        }

        public async Task<Result<List<MembershipRequestDto>>> GetByStatusAsync(MembershipRequestStatusDto status)
        {
            try
            {
                var entities = await DbSet
                    .AsNoTracking()
                    .Where(x => x.Status == (MembershipRequestStatus)status)
                    .OrderByDescending(x => x.CreatedOn)
                    .ThenByDescending(x => x.Id)
                    .ToListAsync();
                return Result.Success(entities.Select(MapToDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading membership requests with status {Status}", status);
                return Result.Failure<List<MembershipRequestDto>>(
                    ErrorCodes.GetAllError, "Failed to load membership requests", ex.Message);
            }
        }

        public async Task<Result<SubscriberDto?>> ApproveAsync(Guid requestId, MembershipApprovalCommand command)
        {
            try
            {
                var request = await _context.MembershipRequests.FirstOrDefaultAsync(x => x.Id == requestId);
                if (request is null)
                    return Result.Failure<SubscriberDto?>(ErrorCodes.NotFound, "Membership request not found");

                if (request.Status != MembershipRequestStatus.Pending)
                    return Result.Failure<SubscriberDto?>(ErrorCodes.InvalidStatus, "Membership request was already reviewed");

                if (!await HasValidApplicantDataAsync(request))
                {
                    _logger.LogWarning("Membership request {RequestId} has incomplete or invalid applicant data", requestId);
                    return Result.Failure<SubscriberDto?>(
                        ErrorCodes.InvalidRequest, "Membership request data is incomplete or invalid");
                }

                if (await _context.Subscribers.AnyAsync(s => s.ApplicationUserId == request.ApplicationUserId))
                    return Result.Failure<SubscriberDto?>(ErrorCodes.UserAlreadyLinked, "User already has a membership");

                var startDate = DateTime.SpecifyKind(command.StartDate.Date, DateTimeKind.Utc);
                var endDate = DateTime.SpecifyKind(
                    command.EndDate.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);
                if (endDate < startDate)
                    return Result.Failure<SubscriberDto?>(ErrorCodes.InvalidDateRange, "Subscription end date precedes start date");

                var subscriber = new Subscriber
                {
                    Id = Guid.NewGuid(),
                    ApplicationUserId = request.ApplicationUserId,
                    FirstName = request.FirstName,
                    LastName = request.LastName,
                    DateOfBirth = request.DateOfBirth,
                    NationalId = request.NationalId,
                    MobileNumber = request.MobileNumber,
                    HasWhatsApp = request.HasWhatsApp,
                    Email = request.Email,
                    AreaId = request.AreaId,
                    GovernorateId = request.GovernorateId,
                    Address = request.Address,
                    PreferredCulture = request.PreferredCulture,
                    IsBlackListed = false
                };
                var subscription = new Subscription
                {
                    Id = Guid.NewGuid(),
                    SubscriberId = subscriber.Id,
                    StartDate = startDate,
                    EndDate = endDate,
                    CreatedById = command.ReviewedById,
                    CreatedOn = DateTime.UtcNow
                };

                request.Status = MembershipRequestStatus.Approved;
                request.ReviewedOn = DateTime.UtcNow;
                request.ReviewedByUserId = command.ReviewedById;
                request.RejectionReason = null;

                _context.Subscribers.Add(subscriber);
                _context.Subscriptions.Add(subscription);
                await _context.SaveChangesAsync();

                var dto = new SubscriberDto
                {
                    Id = subscriber.Id,
                    FirstName = subscriber.FirstName,
                    LastName = subscriber.LastName,
                    DateOfBirth = subscriber.DateOfBirth,
                    NationalId = subscriber.NationalId,
                    MobileNumber = subscriber.MobileNumber,
                    HasWhatsApp = subscriber.HasWhatsApp,
                    Email = subscriber.Email,
                    AreaId = subscriber.AreaId,
                    GovernorateId = subscriber.GovernorateId,
                    Address = subscriber.Address,
                    PreferredCulture = subscriber.PreferredCulture,
                    CreatedOn = subscriber.CreatedOn,
                    ApplicationUserId = subscriber.ApplicationUserId
                };
                dto.Subscriptions.Add(new SubscriptionDto
                {
                    Id = subscription.Id,
                    SubscriberId = subscription.SubscriberId,
                    StartDate = subscription.StartDate,
                    EndDate = subscription.EndDate,
                    CreatedById = subscription.CreatedById,
                    CreatedOn = subscription.CreatedOn
                });
                return Result.Success<SubscriberDto?>(dto);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                _logger.LogWarning(ex, "Concurrency conflict approving membership request {RequestId}", requestId);
                return Result.Failure<SubscriberDto?>(ErrorCodes.InvalidStatus, "Membership request was already reviewed");
            }
            catch (Exception ex) when (RentalWriteErrors.IsUniqueViolation(ex))
            {
                _logger.LogWarning(ex, "Duplicate linked subscriber while approving membership request {RequestId}", requestId);
                return Result.Failure<SubscriberDto?>(ErrorCodes.UserAlreadyLinked, "User already has a membership");
            }
            catch (Exception ex) when (RentalWriteErrors.IsForeignKeyViolation(ex))
            {
                _logger.LogWarning(ex, "Missing related record while approving membership request {RequestId}", requestId);
                return Result.Failure<SubscriberDto?>(
                    ErrorCodes.InvalidRequest, "Membership request data is incomplete or invalid");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error approving membership request {RequestId}", requestId);
                return Result.Failure<SubscriberDto?>(ErrorCodes.ApproveError, "Failed to approve membership request", ex.Message);
            }
        }

        public async Task<Result> RejectAsync(Guid requestId, MembershipRejectionCommand command)
        {
            try
            {
                var request = await _context.MembershipRequests.FirstOrDefaultAsync(x => x.Id == requestId);
                if (request is null)
                    return Result.Failure(ErrorCodes.NotFound, "Membership request not found");

                if (request.Status != MembershipRequestStatus.Pending)
                    return Result.Failure(ErrorCodes.InvalidStatus, "Membership request was already reviewed");

                request.Status = MembershipRequestStatus.Rejected;
                request.ReviewedOn = DateTime.UtcNow;
                request.ReviewedByUserId = command.ReviewedById;
                request.RejectionReason = string.IsNullOrWhiteSpace(command.Reason)
                    ? null
                    : command.Reason.Trim();

                await _context.SaveChangesAsync();
                return Result.Success();
            }
            catch (DbUpdateConcurrencyException ex)
            {
                _logger.LogWarning(ex, "Concurrency conflict rejecting membership request {RequestId}", requestId);
                return Result.Failure(ErrorCodes.InvalidStatus, "Membership request was already reviewed");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error rejecting membership request {RequestId}", requestId);
                return Result.Failure(ErrorCodes.RejectError, "Failed to reject membership request", ex.Message);
            }
        }

        private async Task<bool> HasValidApplicantDataAsync(MembershipRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.FirstName) ||
                string.IsNullOrWhiteSpace(request.LastName) ||
                string.IsNullOrWhiteSpace(request.NationalId) ||
                string.IsNullOrWhiteSpace(request.MobileNumber) ||
                string.IsNullOrWhiteSpace(request.Email) ||
                !ValidBirthDateAttribute.IsValidDate(request.DateOfBirth) ||
                request.AreaId == Guid.Empty ||
                request.GovernorateId == Guid.Empty)
            {
                return false;
            }

            var area = await _context.Areas
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == request.AreaId);
            if (area is null || area.GovernorateId != request.GovernorateId)
                return false;

            return await _context.Governorates
                .AsNoTracking()
                .AnyAsync(x => x.Id == request.GovernorateId);
        }
    }
}
