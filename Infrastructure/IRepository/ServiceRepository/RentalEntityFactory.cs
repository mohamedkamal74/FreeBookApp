using System;
using System.Linq;
using Domin.Entity;
using Infrastructure.ViewModel;

namespace Infrastructure.IRepository.ServiceRepository
{
    /// <summary>
    /// Builds the <see cref="Rental"/> aggregate from a validated command. Shared by
    /// direct admin rentals and approved member requests so both paths persist the
    /// same shape.
    /// </summary>
    internal static class RentalEntityFactory
    {
        public static Rental Create(RentalCommand command)
        {
            var rentalId = Guid.NewGuid();
            return new Rental
            {
                Id = rentalId,
                SubscriberId = command.SubscriberId,
                StartDate = command.StartDate,
                PenaltyPaid = command.PenaltyPaid,
                TotalFine = command.TotalFine,
                FineAppliedOn = command.FineAppliedOn,
                PenaltyPaidOn = command.PenaltyPaidOn,
                RentalCopies = command.RentalCopies.Select(copy => new RentalCopy
                {
                    RentalId = rentalId,
                    BookCopyId = copy.BookCopyId,
                    RentalDate = copy.RentalDate,
                    EndDate = copy.EndDate,
                    ReturnDate = copy.ReturnDate,
                    ExtendedOn = copy.ExtendedOn
                }).ToList()
            };
        }
    }
}
