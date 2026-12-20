using Bunit;
using Skillscape.Web.Pages;

namespace Skillscape.Web.Tests.Pages;

/// <summary>Checks the landing page until the directory replaces it in T028.</summary>
public class HomeTests : BunitContext
{
    /// <summary>The page identifies the application and its purpose.</summary>
    [Fact]
    public void Identifies_the_team_skills_directory()
    {
        var page = Render<Home>();

        Assert.Equal("Skillscape", page.Find("h1").TextContent);
        Assert.Equal("Team skills directory", page.Find("p").TextContent);
    }
}
