using Bunit;
using Skillscape.Web.Components.Pages;

namespace Skillscape.Web.Tests.Pages;

/// <summary>
/// Component tests for the scaffolded not-found page used by the router and the
/// status-code re-execution middleware.
/// </summary>
public class NotFoundTests : BunitContext
{
    [Fact]
    public void Renders_not_found_message()
    {
        var page = Render<NotFound>();

        Assert.Equal("Not Found", page.Find("h3").TextContent);
        Assert.Contains("does not exist", page.Find("p").TextContent, StringComparison.Ordinal);
    }
}
