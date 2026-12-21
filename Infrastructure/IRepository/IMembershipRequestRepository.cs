using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Infrastructure.Common;
using Infrastructure.ViewModel;

namespace Infrastructure.IRepository
{
    public interface IMembershipRequestRepository
        : IServiceRepository<MembershipRequestDto, MembershipRequestCommand>
    {
        Task<Result<MembershipRequestDto?>> GetLatestByUserIdAsync(string userId);
        Task<Result<List<MembershipRequestDto>>> GetByStatusAsync(MembershipRequestStatusDto status);

        /// <summary>
        /// Approves a pending request and creates the linked subscriber plus its first
        /// subscription in the same unit of work. Returns the new subscriber so callers
        /// can notify the member without a second lookup.
        /// </summary>
        Task<Result<SubscriberDto?>> ApproveAsync(Guid requestId, MembershipApprovalCommand command);

        Task<Result> RejectAsync(Guid requestId, MembershipRejectionCommand command);
    }
}
