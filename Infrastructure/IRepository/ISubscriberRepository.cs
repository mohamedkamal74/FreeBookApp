using System.Collections.Generic;
using System.Threading.Tasks;
using Infrastructure.Common;
using Infrastructure.ViewModel;

namespace Infrastructure.IRepository
{
    public interface ISubscriberRepository : IServiceRepository<SubscriberDto, SubscriberCommand>
    {
        Task<Result<List<SubscriberDto>>> GetBlacklistedSubscribersAsync();
        Task<Result<List<SubscriberDto>>> GetFilteredAsync(string? filter);

        /// <summary>
        /// Exact-match lookup by e-mail. Used after a create so the caller can notify the
        /// member without trusting anything the form posted.
        /// </summary>
        Task<Result<SubscriberDto?>> FindByEmailAsync(string email);
    }
}
