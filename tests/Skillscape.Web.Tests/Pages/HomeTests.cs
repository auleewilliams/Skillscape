using Bunit;
using Skillscape.Web.Components.Pages;

namespace Skillscape.Web.Tests.Pages;

/// <summary>
/// Component tests for the placeholder home page left after removing template
/// sample content (T007). The team directory (T028) will replace it.
/// </summary>
public class HomeTests : BunitContext
{
    [Fact]
    public void Renders_application_name_instead_of_template_greeting()
    {
        var page = Render<Home>();

        Assert.Equal("Skillscape", page.Find("h1").TextContent);
        Assert.DoesNotContain("Hello, world!", page.Markup, StringComparison.Ordinal);
    }
}
