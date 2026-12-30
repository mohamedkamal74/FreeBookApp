using System;
using FreeBook.Resources;
using Infrastructure.Common;
using Infrastructure.Common.Interfaces;
using Microsoft.Extensions.Localization;

namespace FreeBook.Services.Application
{
    /// <summary>
    /// Turns a <see cref="Result"/> into the one-shot flash message the layout
    /// renders after a redirect. Controllers pass keys and an error mapper instead
    /// of repeating the success/failure branching in every action.
    /// </summary>
    public sealed class FlashPresenter
    {
        private readonly IFlashMessageService _flash;
        private readonly IStringLocalizer<ResourceWeb> _localizer;

        public FlashPresenter(IFlashMessageService flash, IStringLocalizer<ResourceWeb> localizer)
        {
            _flash = flash;
            _localizer = localizer;
        }

        public void Report(
            Result result,
            string successTitleKey,
            string successTextKey,
            string failureTitleKey,
            Func<string?, string> failureMessage)
        {
            if (result.IsSuccess)
            {
                Success(successTitleKey, successTextKey);
                return;
            }

            Failure(result, failureTitleKey, failureMessage);
        }

        /// <summary>
        /// Builds the same localized message the flash would store without writing to
        /// session. AJAX actions return it as JSON so the SPA-like refresh does not
        /// leave a stale flash behind for the next full page load.
        /// </summary>
        public FlashFeedback BuildReport(
            Result result,
            string successTitleKey,
            string successTextKey,
            string failureTitleKey,
            Func<string?, string> failureMessage) =>
            result.IsSuccess
                ? BuildSuccess(successTitleKey, successTextKey)
                : BuildFailure(result, failureTitleKey, failureMessage);

        public FlashFeedback BuildSuccess(string titleKey, string textKey) =>
            new(Text(titleKey), Text(textKey), "success");

        public FlashFeedback BuildSuccessMessage(string titleKey, string text) =>
            new(Text(titleKey), text, "success");

        public FlashFeedback BuildFailure(Result result, string titleKey, Func<string?, string> failureMessage) =>
            new(Text(titleKey), failureMessage(result.Error?.Code), "danger");

        public FlashFeedback BuildFailure(Result result, string titleKey, string textKey) =>
            BuildFailure(result, titleKey, _ => Text(textKey));

        /// <summary>Overload for failures that always show one generic message.</summary>
        public void Report(
            Result result,
            string successTitleKey,
            string successTextKey,
            string failureTitleKey,
            string failureTextKey) =>
            Report(result, successTitleKey, successTextKey, failureTitleKey, _ => Text(failureTextKey));

        public void Success(string titleKey, string textKey) =>
            _flash.Success(Text(titleKey), Text(textKey));

        /// <summary>Success message whose body is already formatted by the caller.</summary>
        public void SuccessMessage(string titleKey, string text) =>
            _flash.Success(Text(titleKey), text);

        public void Failure(Result result, string titleKey, Func<string?, string> failureMessage) =>
            _flash.Error(Text(titleKey), failureMessage(result.Error?.Code));

        /// <summary>Failure with a single generic message.</summary>
        public void Failure(Result result, string titleKey, string textKey) =>
            _flash.Error(Text(titleKey), Text(textKey));

        private string Text(string key) => _localizer[key].Value;
    }

    /// <summary>Localized title, message and Bootstrap variant for one feedback event.</summary>
    public sealed record FlashFeedback(string Title, string Message, string Variant)
    {
        public bool IsSuccess => Variant == "success";
    }
}
