using System;
using System.Threading.Tasks;
using Infrastructure.Common;
using Infrastructure.ViewModel;

namespace Infrastructure.IRepository
{
    public interface IPublicHomeQueryService
    {
        Task<Result<List<AvailableBookCardDto>>> GetAvailableBooksAsync(int take = 12);
        Task<Result<CatalogPageDto>> GetCatalogAsync(CatalogQuery query);
        Task<Result<BookDetailsDto?>> GetBookDetailsAsync(Guid bookId);
        Task<Result<MemberHomeSummaryDto>> GetMemberSummaryAsync(string applicationUserId);
        Task<Result<List<AdminTimelineItemDto>>> GetAdminTimelineAsync(int take = 10);
    }
}
