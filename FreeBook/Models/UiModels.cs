using System;
using System.Collections.Generic;
using Infrastructure.ViewModel;

namespace FreeBook.Models
{
    /// <summary>How the shared book card exposes its primary action.</summary>
    public enum BookCardActionMode
    {
        /// <summary>Only the details link is rendered (related books).</summary>
        DetailsOnly = 0,

        /// <summary>Home catalog: a direct link to the member order page when allowed.</summary>
        HomeOrderLink = 1,

        /// <summary>Member order page: a POST form that requests the book.</summary>
        OrderForm = 2
    }

    public sealed class BookCardModel
    {
        public AvailableBookCardDto Book { get; init; } = new();
        public BookCardActionMode ActionMode { get; init; } = BookCardActionMode.DetailsOnly;
        public bool ShowOrderLink { get; init; }
        public bool CanOrder { get; init; } = true;
        public bool IsSelected { get; init; }
        public string? CardId { get; init; }
        public bool Animate { get; init; }
        public bool ForceAvailableBadge { get; init; }
    }

    public sealed class EmptyStateModel
    {
        public string Icon { get; init; } = "fas fa-inbox";
        public string Message { get; init; } = string.Empty;
        public string? Hint { get; init; }
        public string CssClass { get; init; } = "available-books-empty";
    }

    public sealed class StatusBadgeModel
    {
        public string Text { get; init; } = string.Empty;
        public string Variant { get; init; } = "secondary";
        public string? Icon { get; init; }
        public string? CssClass { get; init; }
    }

    public sealed class StatCardModel
    {
        public string Icon { get; init; } = "fas fa-chart-bar";
        public string Value { get; init; } = string.Empty;
        public string Label { get; init; } = string.Empty;
        public string? Hint { get; init; }
        public string? LinkUrl { get; init; }
        public string? LinkText { get; init; }
    }

    public sealed class FilterChipsModel
    {
        public CatalogQuery Query { get; init; } = new();
        public IReadOnlyList<CatalogCategoryDto> Categories { get; init; } = new List<CatalogCategoryDto>();
        public string Controller { get; init; } = "Home";
        public string Action { get; init; } = "Index";
        public string? Fragment { get; init; }
        public Guid? SelectedBookId { get; init; }
    }

    public sealed class GoogleAuthButtonModel
    {
        public string? ReturnUrl { get; init; }
    }
}
