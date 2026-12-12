using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Infrastructure.Common;
using Infrastructure.Data;
using Infrastructure.ViewModel;
using Microsoft.Extensions.Logging;

namespace Infrastructure.IRepository.ServiceRepository
{
    /// <summary>
    /// Facade over <see cref="RentalRequestReadQueries"/> and
    /// <see cref="RentalRequestWriteOperations"/>. Keeps <see cref="IRentalRequestRepository"/>
    /// stable while queries and the transactional request lifecycle live in separate classes.
    /// Each has its own logger category.
    /// </summary>
    public class ServicesRentalRequest : IRentalRequestRepository
    {
        private readonly RentalRequestReadQueries _reads;
        private readonly RentalRequestWriteOperations _writes;

        public ServicesRentalRequest(
            FreeBookDbContext context,
            ILogger<ServicesRentalRequest> logger,
            ILogger? readLogger = null,
            ILogger? writeLogger = null)
        {
            _reads = new RentalRequestReadQueries(context, readLogger ?? logger);
            _writes = new RentalRequestWriteOperations(context, writeLogger ?? logger);
        }


        public Task<Result<List<RentalRequestDto>>> GetAllAsync() => _reads.GetAllAsync();

        public Task<Result<RentalRequestDto?>> FindByAsync(string name) => _reads.FindByAsync(name);

        public Task<Result<RentalRequestDto?>> FindByIdAsync(Guid id) => _reads.FindByIdAsync(id);

        public Task<Result<bool>> SaveAsync(RentalRequestCommand command, Guid? id = null) =>
            _writes.SaveAsync(command, id);

        public Task<Result<bool>> DeleteAsync(Guid id) => _writes.DeleteAsync(id);

        public Task<Result<List<RentalRequestDto>>> GetPendingAsync() => _reads.GetPendingAsync();

        public Task<Result<List<RentalRequestDto>>> GetByApplicationUserIdAsync(string applicationUserId) =>
            _reads.GetByApplicationUserIdAsync(applicationUserId);

        public Task<Result<RentalRequestDto?>> FindByApplicationUserIdAsync(string applicationUserId) =>
            _reads.FindByApplicationUserIdAsync(applicationUserId);

        public Task<Result<Guid>> CreateForUserAsync(string applicationUserId, Guid bookId, Guid? bookCopyId = null) =>
            _writes.CreateForUserAsync(applicationUserId, bookId, bookCopyId);

        public Task<Result<Guid?>> ApproveAsync(
            Guid requestId,
            IReadOnlyCollection<Guid> selectedCopyIds,
            string? reviewedById) =>
            _writes.ApproveAsync(requestId, selectedCopyIds, reviewedById);

        public Task<Result<bool>> RejectAsync(Guid requestId, string? reviewedById, string? reason = null) =>
            _writes.RejectAsync(requestId, reviewedById, reason);

        public Task<Result<bool>> CancelAsync(Guid requestId, string applicationUserId) =>
            _writes.CancelAsync(requestId, applicationUserId);
    }
}
