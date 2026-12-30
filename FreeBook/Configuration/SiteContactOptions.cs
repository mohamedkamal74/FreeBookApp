namespace FreeBook.Configuration;

/// <summary>
/// Public contact and social details shown in the storefront header/footer.
/// Values come from the <c>Site:Contact</c> configuration section so real
/// contact details are not hard-coded in the layout; empty fields are hidden.
/// </summary>
public sealed class SiteContactOptions
{
    public const string SectionName = "Site:Contact";

    public string Address { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string PhoneHref { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Hours { get; set; } = string.Empty;

    public string GitHub { get; set; } = string.Empty;
    public string LinkedIn { get; set; } = string.Empty;
    public string Facebook { get; set; } = string.Empty;
    public string Instagram { get; set; } = string.Empty;
    public string Twitter { get; set; } = string.Empty;
    public string Pinterest { get; set; } = string.Empty;
}
