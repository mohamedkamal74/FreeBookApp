using System.Globalization;
using System.Net;
using FreeBook.Resources;

namespace FreeBook.Services.Notifications
{
    /// <summary>
    /// The shared HTML shell for every outgoing message. Arabic bodies are rendered
    /// right-to-left with a matching text direction; the shell keeps branding and the
    /// legal footer in one place instead of repeating markup in every template.
    /// </summary>
    public static class EmailLayout
    {
        public static bool IsRtl(string culture) =>
            culture.StartsWith("ar", System.StringComparison.OrdinalIgnoreCase);

        public static string Wrap(string culture, string bodyHtml)
        {
            var rtl = IsRtl(culture);
            var direction = rtl ? "rtl" : "ltr";
            var align = rtl ? "right" : "left";
            var footer = WebUtility.HtmlEncode(
                ResourceWeb.ResourceManager.GetString("msgEmailFooter", new CultureInfo(culture)) ?? string.Empty);

            return $@"<!DOCTYPE html>
<html lang=""{culture}"" dir=""{direction}"">
<head>
<meta charset=""utf-8"" />
<meta name=""viewport"" content=""width=device-width, initial-scale=1"" />
</head>
<body style=""margin:0;padding:24px;background:#f4f6f9;direction:{direction};text-align:{align};font-family:Segoe UI,Tahoma,Arial,sans-serif;color:#212529;"">
<div style=""max-width:600px;margin:0 auto;background:#ffffff;border-radius:8px;padding:24px;border:1px solid #e3e6ea;"">
{bodyHtml}
<hr style=""border:none;border-top:1px solid #e3e6ea;margin:24px 0 12px;"" />
<p style=""margin:0;color:#6c757d;font-size:12px;"">{footer}</p>
</div>
</body>
</html>";
        }
    }
}
