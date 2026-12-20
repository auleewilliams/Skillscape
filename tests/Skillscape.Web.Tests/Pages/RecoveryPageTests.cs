using Bunit;
using Skillscape.Web.Pages;

namespace Skillscape.Web.Tests.Pages;

/// <summary>Checks recovery from invalid navigation and request failures.</summary>
public class RecoveryPageTests : BunitContext
{
    /// <summary>Unknown routes have a focus target and a way back home.</summary>
    [Fact]
    public void Missing_page_offers_a_link_home()
    {
        var page = Render<NotFound>();

        Assert.Equal("Page not found", page.Find("h1").TextContent);
        Assert.Equal("Return to Skillscape", page.Find("a[href='/']").TextContent);
    }

    /// <summary>An error provides a recovery action without exposing development instructions.</summary>
    [Fact]
    public void Error_page_offers_a_link_home()
    {
        var page = Render<Error>();

        Assert.Equal("Something went wrong", page.Find("h1").TextContent);
        Assert.Equal("Return to Skillscape", page.Find("a[href='/']").TextContent);
        Assert.DoesNotContain("ASPNETCORE_ENVIRONMENT", page.Markup, StringComparison.Ordinal);
    }
}
