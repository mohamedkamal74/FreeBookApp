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
    /// Facade over <see cref="RentalReadQueries"/> and <see cref="RentalWriteOperations"/>.
    /// Keeps <see cref="IRentalRepository"/> stable while the read and transactional
    /// write paths live in separate classes. Each has its own logger category.
    /// </summary>
    public class ServicesRental : IRentalRepository
    {
        private readonly RentalReadQueries _reads;
        private readonly RentalWriteOperations _writes;

        public ServicesRental(
            FreeBookDbContext context,
            ILogger<ServicesRental> logger,
            ILogger? readLogger = null,
            ILogger? writeLogger = null)
        {
            _reads = new RentalReadQueries(context, readLogger ?? logger);
            _writes = new RentalWriteOperations(context, writeLogger ?? logger);
        }


        public Task<Result<RentalDto?>> FindByAsync(string name) => _reads.FindByAsync(name);

        public Task<Result<RentalDto?>> FindByIdAsync(Guid id) => _reads.FindByIdAsync(id);

        public Task<Result<List<RentalDto>>> GetAllAsync() => _reads.GetAllAsync();

        public Task<Result<bool>> SaveAsync(RentalCommand command, Guid? id = null) => _writes.SaveAsync(command, id);

        public Task<Result<bool>> DeleteAsync(Guid id) => _writes.DeleteAsync(id);

        public Task<Result<List<RentalDto>>> GetActiveRentalsAsync() => _reads.GetActiveRentalsAsync();

        public Task<Result<List<RentalDto>>> GetFilteredAsync(string? filter) => _reads.GetFilteredAsync(filter);

        public Task<Result<RentalDto?>> GetActiveRentalBySubscriberAsync(Guid subscriberId) =>
            _reads.GetActiveRentalBySubscriberAsync(subscriberId);

        public Task<Result<List<RentalDto>>> GetByApplicationUserIdAsync(string applicationUserId) =>
            _reads.GetByApplicationUserIdAsync(applicationUserId);

        public Task<Result<Guid>> CreateForAdminAsync(RentalCommand command) =>
            _writes.CreateForAdminAsync(command);

        public Task<Result<bool>> ReturnCopyAsync(
            Guid rentalId,
            Guid bookCopyId,
            string? applicationUserId = null,
            DateTime? returnedOnUtc = null) =>
            _writes.ReturnCopyAsync(rentalId, bookCopyId, applicationUserId, returnedOnUtc);

        public Task<Result<bool>> ExtendCopyAsync(
            Guid rentalId,
            Guid bookCopyId,
            DateTime? requestedEndDateUtc = null,
            string? applicationUserId = null) =>
            _writes.ExtendCopyAsync(rentalId, bookCopyId, requestedEndDateUtc, applicationUserId);

        public Task<Result<bool>> PayPenaltyAsync(Guid rentalId) => _writes.PayPenaltyAsync(rentalId);

        public Task<Result<bool>> ReturnCopyForUserAsync(Guid rentalId, Guid bookCopyId, string applicationUserId) =>
            _writes.ReturnCopyForUserAsync(rentalId, bookCopyId, applicationUserId);

        public Task<Result<bool>> ExtendCopyForUserAsync(
            Guid rentalId,
            Guid bookCopyId,
            string applicationUserId,
            DateTime? requestedEndDateUtc = null) =>
            _writes.ExtendCopyForUserAsync(rentalId, bookCopyId, applicationUserId, requestedEndDateUtc);

        public Task<Result<List<RentalDto>>> GetOverdueRentalsAsync() => _reads.GetOverdueRentalsAsync();

        public Task<Result<List<RentalDto>>> GetRentalsWithOutstandingFinesAsync() =>
            _reads.GetRentalsWithOutstandingFinesAsync();
    }
}
