using Microsoft.AspNetCore.Http;

namespace FreeBook.Extensions
{
    public static class AjaxRequestExtensions
    {
        /// <summary>
        /// jQuery sends X-Requested-With on every $.ajax call. Checking the header
        /// keeps non-JS POST/redirect flows untouched while letting the same action
        /// return JSON or a fragment for enhanced requests.
        /// </summary>
        public static bool IsAjaxRequest(this HttpRequest request) =>
            string.Equals(
                request.Headers["X-Requested-With"],
                "XMLHttpRequest",
                StringComparison.OrdinalIgnoreCase);
    }
}
