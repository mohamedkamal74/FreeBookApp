using System.Collections.Generic;
using System.Threading.Tasks;

namespace Infrastructure.Common.Interfaces
{
    public interface ISmsService
    {
        Task<bool> SendAsync(string to, string message);
        Task<bool> SendBulkAsync(IEnumerable<string> recipients, string message);
    }
}
