using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Infrastructure.Common;
using Infrastructure.ViewModel;

namespace Infrastructure.IRepository
{
    public interface IPaymentIntentRepository
    {
        Task<Result<PaymentIntentDto?>> FindByIdAsync(Guid id);

        Task<Result<List<PaymentIntentDto>>> GetBySubscriberAsync(Guid subscriberId);

        Task<Result<bool>> CreateAsync(PaymentIntentCommand command);

        Task<Result<bool>> UpdateStatusAsync(Guid id, string status, DateTime? completedOn = null, string? failureReason = null);
    }
}
