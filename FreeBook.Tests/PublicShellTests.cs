using System.Net;
using System.Threading.Tasks;
using Xunit;

namespace FreeBook.Tests;

/// <summary>
/// Phase 0 public shell contract: Bootstrap 5 assets, one jQuery copy,
/// client-side validation scripts, configuration-driven contact details and
/// a language switcher that preserves the current query string.
/// </summary>
public class PublicShellTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public PublicShellTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task HomePage_UsesBootstrap5SingleJQueryAndValidationScripts()
    {
        var client = _factory.CreateClient();

        var html = await client.GetStringAsync("/?culture=en");

        Assert.Contains("/lib/bootstrap/dist/css/bootstrap.min.css", html);
        Assert.Contains("/lib/bootstrap/dist/js/bootstrap.bundle.min.js", html);
        Assert.Contains("/lib/jquery/dist/jquery.min.js", html);
        Assert.Contains("jquery.validate.min.js", html);
        Assert.Contains("jquery.validate.unobtrusive.min.js", html);
        Assert.DoesNotContain("bootstrap4", html);
        Assert.DoesNotContain("jquery-3.2.1", html);
        Assert.DoesNotContain("href=\"/health\"", html);

        var arabic = await client.GetStringAsync("/?culture=ar");
        Assert.Contains("/lib/bootstrap/dist/css/bootstrap.rtl.min.css", arabic);
        Assert.DoesNotContain("/lib/bootstrap/dist/css/bootstrap.min.css", arabic);
    }

    [Fact]
    public async Task HomePage_RendersConfiguredContactAndSocialLinks()
    {
        var client = _factory.CreateClient();

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/?culture=en"));

        Assert.Contains("مسقط، الخوير، سلطنة عمان", html);
        Assert.Contains("97243461", html);
        Assert.Contains("href=\"tel:97243461\"", html);
        Assert.Contains("mkahf5103@gmail.om", html);
        Assert.Contains("href=\"mailto:mkahf5103@gmail.om\"", html);
        Assert.Contains("https://github.com/mohamedkamal74", html);
        Assert.Contains("https://www.linkedin.com/in/mohamed-kamal-168985180/", html);
        Assert.DoesNotContain("hello@bookify.local", html);
        Assert.DoesNotContain("Blvd Libertad", html);
        Assert.DoesNotContain("+43 4566", html);
    }

    [Fact]
    public async Task LanguageSwitcher_PreservesQueryString()
    {
        var client = _factory.CreateClient();

        var html = WebUtility.HtmlDecode(
            await client.GetStringAsync("/?q=orange&availableOnly=true&culture=en"));

        Assert.Contains("name=\"returnUrl\" value=\"/?q=orange&availableOnly=true&culture=en\"", html);
    }
}
