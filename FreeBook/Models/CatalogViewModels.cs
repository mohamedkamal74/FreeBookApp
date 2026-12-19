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
}
