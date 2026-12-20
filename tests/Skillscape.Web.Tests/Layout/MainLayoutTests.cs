using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using Skillscape.Web.Components.Layout;

namespace Skillscape.Web.Tests.Layout;

/// <summary>Checks the shared navigation and keyboard path to routed content.</summary>
public class MainLayoutTests : BunitContext
{
    /// <summary>The shell has one app bar, one directory link and one focusable content landmark.</summary>
    [Fact]
    public void Shell_provides_navigation_and_a_skip_link()
    {
        Services.AddMudServices();
        var layout = Render<MainLayout>(parameters => parameters.Add(p => p.Body, "<h1>Test page</h1>"));

        Assert.NotNull(layout.FindComponent<MudLayout>());
        Assert.Contains("Skillscape", layout.FindComponent<MudAppBar>().Markup);
        Assert.NotNull(layout.FindComponent<MudNavMenu>());
        var directory = Assert.Single(layout.FindAll("nav a"));
        Assert.Equal("/", directory.GetAttribute("href"));
        Assert.Contains("Team directory", directory.TextContent);
        Assert.Equal("page", directory.GetAttribute("aria-current"));

        var main = Assert.Single(layout.FindAll("main"));
        Assert.Equal("-1", main.GetAttribute("tabindex"));
        Assert.Equal("Skip to content", layout.Find("a.skip-link").TextContent);
        Assert.Equal("main-content", main.Id);
        Assert.Equal("Test page", layout.FindComponent<MudMainContent>().Find("h1").TextContent);
    }

    /// <summary>With a root base URL, the skip link must preserve the current route and query string.</summary>
    [Theory]
    [InlineData("/")]
    [InlineData("/error?source=example")]
    [InlineData("/missing")]
    public void Skip_link_targets_the_current_page(string path)
    {
        Services.AddMudServices();
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(path + "#old-target");
        var layout = Render<MainLayout>();

        var href = layout.Find("a.skip-link").GetAttribute("href");
        var target = new Uri(new Uri(navigation.BaseUri), href);
        Assert.Equal(path + "#main-content", target.PathAndQuery + target.Fragment);
    }
}
