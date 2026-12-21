using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Domin.Entity
{
    public class Rental
    {
        public Guid Id { get; set; }

        public Guid SubscriberId { get; set; }
        public Subscriber? Subscriber { get; set; }

        public DateTime StartDate { get; set; } = DateTime.UtcNow;

        public bool PenaltyPaid { get; set; } = false;

        public decimal? TotalFine { get; set; }

        /// <summary>First UTC time a positive fine was calculated for this rental.</summary>
        public DateTime? FineAppliedOn { get; set; }

        /// <summary>UTC time the outstanding fine was paid.</summary>
        public DateTime? PenaltyPaidOn { get; set; }

        public ICollection<RentalCopy> RentalCopies { get; set; } = new List<RentalCopy>();
    }
}
