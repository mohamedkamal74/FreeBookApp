using System.Globalization;

namespace FreeBook.Globalization;

/// <summary>
/// Single source of truth for UI culture checks.
/// <para>
/// Comparing <c>CultureInfo.CurrentUICulture.Name</c> with <c>"ar"</c> only works
/// for the neutral culture; <c>ar-EG</c>, <c>ar-SA</c> and any future satellite
/// would silently render left-to-right. Layouts, auth pages and the language
/// switcher use this helper instead.
/// </para>
/// </summary>
public static class CultureUi
{
    /// <summary>True when the active UI culture is written right-to-left.</summary>
    public static bool IsRightToLeft => CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;

    /// <summary>True for the Arabic language (neutral or regional).</summary>
    public static bool IsArabic => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";

    /// <summary>"rtl" or "ltr", ready for the html dir attribute.</summary>
    public static string Direction => IsRightToLeft ? "rtl" : "ltr";
}
