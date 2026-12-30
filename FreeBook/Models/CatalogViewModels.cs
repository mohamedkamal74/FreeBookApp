using System;
using System.Collections.Generic;
using Infrastructure.ViewModel;

namespace FreeBook.Models
{
    public sealed class CatalogFilterModel
    {
        public CatalogQuery Query { get; init; } = new();
        public IReadOnlyList<CatalogCategoryDto> Categories { get; init; } = Array.Empty<CatalogCategoryDto>();
        public string Controller { get; init; } = "Home";
        public string Action { get; init; } = "Index";
        public string? Fragment { get; init; }
        public Guid? SelectedBookId { get; init; }
    }

    public sealed class CatalogPagerModel
    {
        public CatalogPageDto Catalog { get; init; } = new();
        public CatalogQuery Query { get; init; } = new();
        public string Controller { get; init; } = "Home";
        public string Action { get; init; } = "Index";
        public string? Fragment { get; init; }
        public Guid? SelectedBookId { get; init; }
    }

    /// <summary>
    /// Everything the refreshable catalog results partial needs. The full page and
    /// the AJAX response share this model so filter, empty and pager markup stay
    /// identical in both render paths.
    /// </summary>
    public sealed class CatalogSectionModel
    {
        public CatalogPageDto Catalog { get; init; } = new();
        public CatalogQuery Query { get; init; } = new();
        public string Controller { get; init; } = "Home";
        public string Action { get; init; } = "Index";
        public string? Fragment { get; init; }
        public Guid? SelectedBookId { get; init; }
        public bool LoadFailed { get; init; }
        public string LoadFailedMessageKey { get; init; } = "msgCatalogLoadError";
        public string EmptyIcon { get; init; } = "fas fa-book";
        public BookCardActionMode ActionMode { get; init; } = BookCardActionMode.HomeOrderLink;
        public bool ShowOrderLink { get; init; }
        public bool CanOrder { get; init; } = true;
        public bool Animate { get; init; }
        public bool ShowRentalRequestHint { get; init; }

        public static CatalogSectionModel ForPublicHome(PublicHomeViewModel model, bool showOrderLink) => new()
        {
            Catalog = model.Catalog,
            Query = model.Query,
            Controller = "Home",
            Action = "Index",
            Fragment = "availableBooks",
            LoadFailed = model.CatalogLoadFailed,
            LoadFailedMessageKey = "msgCatalogLoadError",
            EmptyIcon = "fas fa-book",
            ActionMode = BookCardActionMode.HomeOrderLink,
            ShowOrderLink = showOrderLink,
            Animate = true
        };

        public static CatalogSectionModel ForMemberOrders(MemberOrdersViewModel model) => new()
        {
            Catalog = model.Catalog,
            Query = model.Query,
            Controller = "Member",
            Action = "Orders",
            SelectedBookId = model.SelectedBookId,
            LoadFailed = model.BooksLoadFailed,
            LoadFailedMessageKey = "msgMemberDataLoadError",
            EmptyIcon = "fas fa-book-open",
            ActionMode = BookCardActionMode.OrderForm,
            CanOrder = model.CanOrder,
            ShowRentalRequestHint = true
        };
    }
}
