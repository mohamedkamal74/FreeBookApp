using System;
using Domin.Entity;
using Infrastructure.ViewModel;
using Mapster;
using Microsoft.AspNetCore.Identity;

namespace Infrastructure.IRepository.ServiceRepository
{
    /// <summary>
    /// Central Mapster configuration for all entity DTO mappings.
    /// Replaces the manual <see cref="CrudMapping"/> class.
    /// </summary>
    public static class MappingConfig
    {
        public static void Register()
        {
            // Identity
            TypeAdapterConfig<IdentityRole, RoleDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id ?? string.Empty)
                .Map(d => d.Name, s => s.Name ?? string.Empty);

            // VwUser -> UserDto
            TypeAdapterConfig<VwUser, UserDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id ?? string.Empty)
                .Map(d => d.Name, s => s.Name ?? string.Empty)
                .Map(d => d.Email, s => s.Email ?? string.Empty);

            // Author
            TypeAdapterConfig<Author, AuthorDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.Name, s => s.Name)
                .Map(d => d.IsDeleted, s => s.IsDeleted)
                .Map(d => d.CreatedOn, s => s.CreatedOn)
                .Map(d => d.LastUpdatedOn, s => s.LastUpdatedOn);

            // Category
            TypeAdapterConfig<Category, CategoryDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.Name, s => s.Name)
                .Map(d => d.Description, s => s.Description)
                .Map(d => d.Currentstste, s => s.Currentstste);

            // SubCategory
            TypeAdapterConfig<SubCategory, SubCategoryDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.Name, s => s.Name)
                .Map(d => d.CategoryId, s => s.CategoryId)
                .Map(d => d.Currentstate, s => s.Currentstate);

            // Book - MaxDepth prevents circular recursion while keeping navigation properties
            TypeAdapterConfig<Book, BookDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.Name, s => s.Name)
                .Map(d => d.AuthorId, s => s.AuthorId)
                .Map(d => d.Author, s => s.Author)
                .Map(d => d.Publisher, s => s.Publisher)
                .Map(d => d.PublishingDate, s => s.PublishingDate)
                .Map(d => d.ImageUrl, s => s.ImageUrl)
                .Map(d => d.ImageThumbnailUrl, s => s.ImageThumbnailUrl)
                .Map(d => d.ImagePublicId, s => s.ImagePublicId)
                .Map(d => d.Hall, s => s.Hall)
                .Map(d => d.IsAvailableForRental, s => s.IsAvailableForRental)
                .Map(d => d.Description, s => s.Description)
                .Map(d => d.CategoryId, s => s.CategoryId)
                .Map(d => d.Category, s => s.Category)
                .Map(d => d.SubCategoryId, s => s.SubCategoryId)
                .Map(d => d.SubCategory, s => s.SubCategory)
                .Map(d => d.CurrentState, s => s.CurrentState)
                .MaxDepth(2);

            // BookCopy - MaxDepth prevents circular recursion while keeping Book navigation
            TypeAdapterConfig<BookCopy, BookCopyDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.BookId, s => s.BookId)
                .Map(d => d.Book, s => s.Book)
                .Map(d => d.IsAvailableForRental, s => s.IsAvailableForRental)
                .Map(d => d.EditionNumber, s => s.EditionNumber)
                .Map(d => d.SerialNumber, s => s.SerialNumber)
                .MaxDepth(2);

            // Governorate -> GovernorateDto - MaxDepth prevents circular with Area
            TypeAdapterConfig<Governorate, GovernorateDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.Name, s => s.Name)
                .Map(d => d.Areas, s => s.Areas)
                .MaxDepth(2);

            // Area -> AreaDto - Ignore Governorate to prevent circular with GovernorateDto.Areas
            TypeAdapterConfig<Area, AreaDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.Name, s => s.Name)
                .Map(d => d.GovernorateId, s => s.GovernorateId)
                .Ignore(d => d.Governorate);

            // Subscriber - Ignore Governorate to prevent circular with GovernorateDto.Areas
            TypeAdapterConfig<Subscriber, SubscriberDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.FirstName, s => s.FirstName)
                .Map(d => d.LastName, s => s.LastName)
                .Map(d => d.DateOfBirth, s => s.DateOfBirth)
                .Map(d => d.NationalId, s => s.NationalId)
                .Map(d => d.MobileNumber, s => s.MobileNumber)
                .Map(d => d.HasWhatsApp, s => s.HasWhatsApp)
                .Map(d => d.Email, s => s.Email)
                .Map(d => d.ImageUrl, s => s.ImageUrl)
                .Map(d => d.ImageThumbnailUrl, s => s.ImageThumbnailUrl)
                .Map(d => d.AreaId, s => s.AreaId)
                .Map(d => d.Area, s => s.Area)
                .Map(d => d.GovernorateId, s => s.GovernorateId)
                .Ignore(d => d.Governorate)
                .Map(d => d.Address, s => s.Address)
                .Map(d => d.IsBlackListed, s => s.IsBlackListed)
                .Map(d => d.CreatedOn, s => s.CreatedOn)
                .Map(d => d.ApplicationUserId, s => s.ApplicationUserId)
                .Map(d => d.Subscriptions, s => s.Subscriptions)
                .MaxDepth(2);

            // Subscription - Subscriber.Subscriptions creates a cycle; MaxDepth breaks it.
            TypeAdapterConfig<Subscription, SubscriptionDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.SubscriberId, s => s.SubscriberId)
                .Map(d => d.Subscriber, s => s.Subscriber)
                .Map(d => d.StartDate, s => s.StartDate)
                .Map(d => d.EndDate, s => s.EndDate)
                .Map(d => d.CreatedById, s => s.CreatedById)
                .Map(d => d.CreatedOn, s => s.CreatedOn)
                .MaxDepth(2);

            // Rental - No circular references directly; cycles handled by ignoring on Subscriber/BookCopy
            TypeAdapterConfig<Rental, RentalDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.SubscriberId, s => s.SubscriberId)
                .Map(d => d.Subscriber, s => s.Subscriber)
                .Map(d => d.StartDate, s => s.StartDate)
                .Map(d => d.PenaltyPaid, s => s.PenaltyPaid)
                .Map(d => d.TotalFine, s => s.TotalFine)
                .Map(d => d.FineAppliedOn, s => s.FineAppliedOn)
                .Map(d => d.PenaltyPaidOn, s => s.PenaltyPaidOn)
                .Map(d => d.RentalCopies, s => s.RentalCopies);

            // RentalCopy - No circular references directly; BookCopy has MaxDepth
            TypeAdapterConfig<RentalCopy, RentalCopyDto>
                .NewConfig()
                .Map(d => d.RentalId, s => s.RentalId)
                .Map(d => d.BookCopyId, s => s.BookCopyId)
                .Map(d => d.BookCopy, s => s.BookCopy)
                .Map(d => d.RentalDate, s => s.RentalDate)
                .Map(d => d.EndDate, s => s.EndDate)
                .Map(d => d.ReturnDate, s => s.ReturnDate)
                .Map(d => d.ExtendedOn, s => s.ExtendedOn);

            // RentalRequest - DTO is flat (no navigation properties), so no ignores needed
            TypeAdapterConfig<RentalRequest, RentalRequestDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.SubscriberId, s => s.SubscriberId)
                .Map(d => d.SubscriberName, s => s.Subscriber != null ? s.Subscriber.FirstName + " " + s.Subscriber.LastName : string.Empty)
                .Map(d => d.ApplicationUserId, s => s.Subscriber != null ? s.Subscriber.ApplicationUserId : null)
                .Map(d => d.BookId, s => s.BookId)
                .Map(d => d.BookTitle, s => s.Book != null ? s.Book.Name : string.Empty)
                .Map(d => d.BookCopyId, s => s.BookCopyId)
                .Map(d => d.BookCopyLabel, s => s.BookCopy != null ? $"{s.BookCopy.EditionNumber}/{s.BookCopy.SerialNumber}" : null)
                .Map(d => d.Status, s => (RentalRequestStatusDto)(int)s.Status)
                .Map(d => d.CreatedOn, s => s.CreatedOn)
                .Map(d => d.ReviewedOn, s => s.ReviewedOn)
                .Map(d => d.RejectionReason, s => s.RejectionReason);

            // LogCategory - MaxDepth prevents circular with Category
            TypeAdapterConfig<LogCategory, LogCategoryDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.Action, s => s.Action)
                .Map(d => d.Date, s => s.Date)
                .Map(d => d.UserId, s => s.UserId)
                .Map(d => d.CategoryId, s => s.CategoryId)
                .Map(d => d.category, s => s.category)
                .MaxDepth(2);

            // Notification
            TypeAdapterConfig<Notification, NotificationDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.Type, s => (NotificationKindDto)(int)s.Type)
                .Map(d => d.DedupeKey, s => s.DedupeKey)
                .Map(d => d.SubscriberName, s => s.SubscriberName)
                .Map(d => d.BookTitle, s => s.BookTitle)
                .Map(d => d.Days, s => s.Days)
                .Map(d => d.Amount, s => s.Amount)
                .Map(d => d.TargetUrl, s => s.TargetUrl)
                .Map(d => d.CreatedOn, s => s.CreatedOn)
                .Map(d => d.IsRead, s => s.IsRead)
                .Map(d => d.ReadOn, s => s.ReadOn);

            // PaymentIntent
            TypeAdapterConfig<PaymentIntent, PaymentIntentDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.SubscriberId, s => s.SubscriberId)
                .Map(d => d.Provider, s => s.Provider)
                .Map(d => d.Status, s => s.Status)
                .Map(d => d.Amount, s => s.Amount)
                .Map(d => d.Currency, s => s.Currency)
                .Map(d => d.ExternalId, s => s.ExternalId)
                .Map(d => d.CreatedOn, s => s.CreatedOn)
                .Map(d => d.CompletedOn, s => s.CompletedOn)
                .Map(d => d.FailureReason, s => s.FailureReason);

            // MemberNotification
            TypeAdapterConfig<MemberNotification, MemberNotificationDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.SubscriberId, s => s.SubscriberId)
                .Map(d => d.ApplicationUserId, s => s.ApplicationUserId)
                .Map(d => d.Kind, s => (MemberNotificationKindDto)(int)s.Kind)
                .Map(d => d.DedupeKey, s => s.DedupeKey)
                .Map(d => d.BookTitle, s => s.BookTitle)
                .Map(d => d.Days, s => s.Days)
                .Map(d => d.Amount, s => s.Amount)
                .Map(d => d.Currency, s => s.Currency)
                .Map(d => d.TargetUrl, s => s.TargetUrl)
                .Map(d => d.CreatedOn, s => s.CreatedOn)
                .Map(d => d.IsRead, s => s.IsRead)
                .Map(d => d.ReadOn, s => s.ReadOn);

            // EmailOutbox -> EmailOutboxDto
            TypeAdapterConfig<EmailOutboxMessage, EmailOutboxDto>
                .NewConfig()
                .Map(d => d.Id, s => s.Id)
                .Map(d => d.Kind, s => s.Kind)
                .Map(d => d.ToEmail, s => s.ToEmail)
                .Map(d => d.Subject, s => s.Subject)
                .Map(d => d.HtmlBody, s => s.HtmlBody)
                .Map(d => d.TextBody, s => s.TextBody)
                .Map(d => d.Culture, s => s.Culture)
                .Map(d => d.Attempts, s => s.Attempts)
                .Map(d => d.RelatedEntityId, s => s.RelatedEntityId);
        }
    }
}
