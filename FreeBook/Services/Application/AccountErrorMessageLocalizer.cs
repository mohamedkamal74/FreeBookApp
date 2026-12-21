using FreeBook.Resources;
using Infrastructure.Common;
using Microsoft.Extensions.Localization;

namespace FreeBook.Services.Application
{
    /// <summary>Localized messages for account and role management failures.</summary>
    public sealed class AccountErrorMessageLocalizer
    {
        private readonly IStringLocalizer<ResourceWeb> _localizer;

        public AccountErrorMessageLocalizer(IStringLocalizer<ResourceWeb> localizer)
        {
            _localizer = localizer;
        }

        public string Role(string? code, string fallbackKey) => code switch
        {
            ErrorCodes.RoleNameRequired => Text("msgRoleNameRequired"),
            ErrorCodes.RoleNotFound => Text("lbNotUpdateMsgRole"),
            ErrorCodes.CannotRenameSystemRole => Text("msgCannotRenameSystemRole"),
            ErrorCodes.RoleNameDuplicate => Text("msgRoleNameDuplicate"),
            ErrorCodes.CannotDeleteSystemRole => Text("msgCannotDeleteSystemRole"),
            ErrorCodes.RoleInUse => Text("msgRoleInUse"),
            _ => Text(fallbackKey)
        };

        public string UserSave(string? code, string fallbackKey) => code switch
        {
            ErrorCodes.UserAlreadyExists => Text("msgEmailAlreadyRegistered"),
            ErrorCodes.PasswordAlreadySet => Text("msgPasswordAlreadySet"),
            ErrorCodes.ExternalLoginRequired => Text("msgSetPasswordRequiresGoogle"),
            ErrorCodes.RoleNotFound => Text("msgRoleNotFound"),
            ErrorCodes.CannotChangeOwnAdminRole => Text("msgCannotChangeOwnAdminRole"),
            ErrorCodes.CannotRemoveLastAdminRole => Text("msgCannotRemoveLastAdminRole"),
            ErrorCodes.CannotDeactivateLastAdmin => Text("msgCannotDeactivateLastAdmin"),
            ErrorCodes.CoverImageInvalid => Text("msgCoverImageInvalid"),
            _ => Text(fallbackKey)
        };

        public string UserDelete(string? code, string fallbackKey) => code switch
        {
            ErrorCodes.CannotDeleteSelf => Text("msgCannotDeleteSelf"),
            ErrorCodes.CannotDeleteLastAdmin => Text("msgCannotDeleteLastAdmin"),
            _ => Text(fallbackKey)
        };

        private string Text(string key) => _localizer[key].Value;
    }
}
