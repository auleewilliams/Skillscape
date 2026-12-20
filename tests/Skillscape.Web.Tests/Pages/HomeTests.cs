using Bunit;
using MudBlazor.Services;
using Skillscape.Web.Pages;

namespace Skillscape.Web.Tests.Pages;

/// <summary>Checks the landing page until the directory replaces it in T028.</summary>
public class HomeTests : BunitContext
{
    /// <summary>Enables the shared components used on the landing page.</summary>
    public HomeTests() => Services.AddMudServices();

    /// <summary>The page identifies the application and its purpose.</summary>
    [Fact]
    public void Identifies_the_team_skills_directory()
    {
        var page = Render<Home>();

        Assert.Equal("Skillscape", page.Find("h1").TextContent);
        Assert.Equal("Team skills directory", page.Find("p").TextContent);
    }

    /// <summary>Both kinds of expertise and the three self-reported levels are explained on demand.</summary>
    [Fact]
    public void Landing_page_explains_skill_categories_and_proficiency()
    {
        var page = Render<Home>();
        var categories = page.FindAll("[aria-expanded]").Single(node => node.TextContent.Contains("Skill categories"));
        Assert.Equal("true", categories.GetAttribute("aria-expanded"));
        Assert.Contains("Technical", page.Markup);
        Assert.Contains("Domain knowledge", page.Markup);

        var levels = page.FindAll("[aria-expanded]").Single(node => node.TextContent.Contains("Proficiency levels"));
        Assert.Equal("false", levels.GetAttribute("aria-expanded"));
        levels.Click();

        Assert.Contains(page.FindAll("[aria-expanded='true']"), node => node.TextContent.Contains("Proficiency levels"));
        Assert.Contains("Beginner", page.Markup);
        Assert.Contains("Intermediate", page.Markup);
        Assert.Contains("Expert", page.Markup);
    }
}
