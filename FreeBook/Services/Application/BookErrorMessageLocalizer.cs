using FreeBook.Resources;
using Infrastructure.Common;
using Microsoft.Extensions.Localization;

namespace FreeBook.Services.Application
{
    /// <summary>Localized messages for book save failures.</summary>
    public sealed class BookErrorMessageLocalizer
    {
        private readonly IStringLocalizer<ResourceWeb> _localizer;

        public BookErrorMessageLocalizer(IStringLocalizer<ResourceWeb> localizer)
        {
            _localizer = localizer;
        }

        public string Save(string? code, string fallbackKey) => code switch
        {
            ErrorCodes.InvalidBook => Text("lbMsgNotSavedOk"),
            ErrorCodes.CoverImageInvalid => Text("msgCoverImageInvalid"),
            ErrorCodes.CoverUploadFailed => Text("msgCoverImageUploadFailed"),
            ErrorCodes.DuplicateName => Text("lbMsgDuplicateName"),
            _ => Text(fallbackKey)
        };

        private string Text(string key) => _localizer[key].Value;
    }
}
