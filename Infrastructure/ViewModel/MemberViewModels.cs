using System;
using System.Collections.Generic;

namespace Infrastructure.ViewModel
{
    /// <summary>Read model for the self-service ordering page.</summary>
    public sealed class MemberOrdersViewModel
    {
        public CatalogPageDto Catalog { get; set; } = new();
        public CatalogQuery Query { get; set; } = new();
        public List<AvailableBookCardDto> AvailableBooks
        {
            get => Catalog.Items;
            set => Catalog.Items = value ?? new();
        }
        public List<RentalRequestDto> Requests { get; set; } = new();

        /// <summary>Book selected from the public home page, highlighted on arrival.</summary>
        public Guid? SelectedBookId { get; set; }

        /// <summary>True when the catalog query failed; the view must not show a false empty state.</summary>
        public bool BooksLoadFailed { get; set; }

        /// <summary>True when the request query failed; the view must not show a false empty state.</summary>
        public bool RequestsLoadFailed { get; set; }

        /// <summary>Membership gate shown before the user tries to place an order.</summary>
        public MemberMembershipState MembershipState { get; set; }
        public string? MembershipRejectionReason { get; set; }

        /// <summary>Ordering stays disabled until an active subscription exists.</summary>
        public bool CanOrder => MembershipState == MemberMembershipState.Active;
    }

    /// <summary>Read model for the member's rentals and their copies.</summary>
    public sealed class MemberRentalsViewModel
    {
        public List<RentalDto> Rentals { get; set; } = new();

        /// <summary>True when the rental query failed; the view must not show a false empty state.</summary>
        public bool LoadFailed { get; set; }
    }

    public sealed class MemberOrderCommand
    {
        public Guid BookId { get; set; }
        public Guid? BookCopyId { get; set; }
    }

    public sealed class MemberRequestAction
    {
        public Guid RequestId { get; set; }
    }

    /// <summary>
    /// Targets one rented copy. NewEndDate is optional; an empty value extends by
    /// the standard seven-day window and the repository caps it at the maximum.
    /// </summary>
    public sealed class MemberRentalAction
    {
        public Guid RentalId { get; set; }
        public Guid BookCopyId { get; set; }
        public string? NewEndDate { get; set; }
    }
}
