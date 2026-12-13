using System.Linq;
using Infrastructure.ViewModel;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// View-model to command mapping for subscribers. Kept in one place so the
    /// create and edit forms cannot drift apart.
    /// </summary>
    public static class SubscriberMapping
    {
        public static SubscriberCommand ToCommand(NewSubscriber input) => new()
        {
            FirstName = input.FirstName,
            LastName = input.LastName,
            DateOfBirth = input.DateOfBirth,
            NationalId = input.NationalId,
            MobileNumber = input.MobileNumber,
            HasWhatsApp = input.HasWhatsApp,
            Email = input.Email,
            ImageUrl = input.ImageUrl,
            ImageThumbnailUrl = input.ImageThumbnailUrl,
            AreaId = input.AreaId,
            GovernorateId = input.GovernorateId,
            Address = input.Address,
            IsBlackListed = input.IsBlackListed,
            PreferredCulture = string.IsNullOrWhiteSpace(input.PreferredCulture) ? null : input.PreferredCulture,
            ApplicationUserId = string.IsNullOrWhiteSpace(input.ApplicationUserId)
                ? null
                : input.ApplicationUserId
        };

        public static SubscriberCommand ToCommand(SubscriberDto subscriber) => new()
        {
            FirstName = subscriber.FirstName,
            LastName = subscriber.LastName,
            DateOfBirth = subscriber.DateOfBirth,
            NationalId = subscriber.NationalId,
            MobileNumber = subscriber.MobileNumber,
            HasWhatsApp = subscriber.HasWhatsApp,
            Email = subscriber.Email,
            ImageUrl = subscriber.ImageUrl,
            ImageThumbnailUrl = subscriber.ImageThumbnailUrl,
            AreaId = subscriber.AreaId,
            GovernorateId = subscriber.GovernorateId,
            Address = subscriber.Address,
            IsBlackListed = subscriber.IsBlackListed,
            PreferredCulture = string.IsNullOrWhiteSpace(subscriber.PreferredCulture) ? null : subscriber.PreferredCulture,
            ApplicationUserId = subscriber.ApplicationUserId
        };

        public static UserDto ToUserDto(ApplicationUser user) => new()
        {
            Id = user.Id,
            Name = string.IsNullOrWhiteSpace(user.Name)
                ? user.Email ?? user.UserName ?? user.Id
                : user.Name,
            Email = user.Email ?? user.UserName ?? string.Empty,
            ActiveUser = user.ActiveUser
        };
    }
}
