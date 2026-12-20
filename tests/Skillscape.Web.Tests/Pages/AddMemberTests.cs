using Bunit;
using Moq;
using MudBlazor;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Models;
using Skillscape.Web.Components.Skills;
using Skillscape.Web.Pages;

namespace Skillscape.Web.Tests.Pages;

/// <summary>Registration through the rendered form, including catalog suggestions and free text.</summary>
public sealed class AddMemberTests : ProfileFormTestContext
{
    /// <summary>Invalid names do not persist a blank member or remove the initial skill row.</summary>
    [Fact]
    public void Name_is_required_and_cancel_returns_to_the_directory()
    {
        var page = Render<AddMember>();
        page.Find("input[aria-label='Name']").Input("  ");
        Click(page, "Save");

        Assert.Contains("Enter a name", page.Markup);
        Assert.Single(page.FindComponents<SkillEntryRow>());
        Assert.Contains(page.FindAll("a[href='/']"), link => link.TextContent.Trim() == "Cancel");
        Assert.Contains("Enter a skill name or remove this row.", page.Markup);
        AssertNoSave();
    }

    /// <summary>Users need an accessible name for every icon action in a new row.</summary>
    [Fact]
    public void Skill_row_buttons_have_accessible_names()
    {
        var page = Render<AddMember>();
        var row = page.FindComponent<SkillEntryRow>();
        Assert.All(row.FindAll("button"), button => Assert.False(string.IsNullOrWhiteSpace(button.GetAttribute("aria-label"))));
    }

    /// <summary>Changing the category must not leave a hidden business application on a technical skill.</summary>
    [Fact]
    public async Task Switching_back_to_technical_discards_the_application()
    {
        var page = Render<AddMember>();
        page.Find("input[aria-label='Name']").Input("Example");
        page.FindComponent<SkillAutocomplete>().Find("input").Input("New skill");
        var category = page.FindComponent<MudSelect<SkillCategory>>();
        await page.InvokeAsync(() => category.Instance.ValueChanged.InvokeAsync(SkillCategory.DomainKnowledge));
        page.Find("input[aria-label='Business application']").Input("App");
        await page.InvokeAsync(() => category.Instance.ValueChanged.InvokeAsync(SkillCategory.Technical));
        Assert.Empty(page.FindAll("input[aria-label='Business application']"));
        Click(page, "Save");

        Assert.NotNull(Saved);
        Assert.Null(Assert.Single(Saved.Skills).Skill.BusinessApplication);
    }

    /// <summary>A catalog outage prevents suggestions but does not block free-text skill entry.</summary>
    [Fact]
    public void Failed_suggestions_preserve_typed_names()
    {
        Catalog.Setup(c => c.FindByPrefixAsync("rust", It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("private catalog error"));
        var page = Render<AddMember>();
        page.Find("input[aria-label='Name']").Input("Example");
        page.FindComponent<SkillAutocomplete>().Find("input").Input("Rust");
        page.WaitForAssertion(() => Assert.Contains("Suggestions are unavailable", page.Markup), TimeSpan.FromSeconds(3));
        Assert.DoesNotContain("private catalog error", page.Markup);
        Click(page, "Save");

        Assert.NotNull(Saved);
        Assert.Equal("Rust", Assert.Single(Saved.Skills).Skill.DisplayName);
    }

    /// <summary>Choosing an existing skill shows its chip and reuses its category and application.</summary>
    [Fact]
    public async Task Selecting_a_suggestion_and_saving_opens_the_new_profile()
    {
        var payroll = new Skill("Payroll", SkillCategory.DomainKnowledge, "Example ERP");
        Skills = [payroll, new Skill("SQL", SkillCategory.Technical)];
        var page = Render<AddMember>();
        page.Find("input[aria-label='Name']").Input(" Casey Example ");
        page.Find("input[aria-label='Role']").Input(" Analyst ");
        page.Find("input[aria-label='Department']").Input(" Finance ");
        var input = page.FindComponent<MudAutocomplete<string>>();
        input.Find("input").Input("pAy");
        Popovers.WaitForAssertion(() => Assert.Contains("Payroll", Popovers.Markup), TimeSpan.FromSeconds(3));
        Assert.DoesNotContain("SQL", Popovers.Markup);
        await page.InvokeAsync(() => input.Instance.SelectOptionAsync("Payroll"));

        var chip = page.Find(".skill-chip");
        Assert.Contains("Payroll", chip.TextContent);
        Assert.Contains("Example ERP", page.Markup);
        Assert.Contains("Domain Knowledge", page.Markup);
        var select = page.FindComponent<MudSelect<Proficiency>>();
        await page.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(Proficiency.Expert));
        Click(page, "Save");

        Assert.NotNull(Saved);
        Assert.Equal(("Casey Example", "Analyst", "Finance"), (Saved.Name, Saved.Role, Saved.Department));
        var assigned = Assert.Single(Saved.Skills);
        Assert.Equal(payroll.Id, assigned.SkillId);
        Assert.Equal(Proficiency.Expert, assigned.Proficiency);
        Assert.EndsWith($"/member/{Saved.Id}", Navigation.Uri);
    }

    /// <summary>Use the current text even before the autocomplete debounce expires.</summary>
    [Fact]
    public async Task Novel_names_and_optional_applications_submit_as_one_form()
    {
        var page = Render<AddMember>();
        page.Find("input[aria-label='Name']").Input("Casey");
        page.FindComponent<SkillAutocomplete>().Find("input").Input("C#");
        Assert.Empty(page.FindAll("input[aria-label='Business application']"));
        Click(page, "Add another skill");
        var row = page.FindComponents<SkillEntryRow>()[1];
        row.FindComponent<SkillAutocomplete>().Find("input").Input(" Orders ");
        var category = row.FindComponent<MudSelect<SkillCategory>>();
        await page.InvokeAsync(() => category.Instance.ValueChanged.InvokeAsync(SkillCategory.DomainKnowledge));
        row.Find("input[aria-label='Business application']").Input(" Example ERP ");
        Click(page, "Save");

        Assert.NotNull(Saved);
        Assert.Equal(2, Saved.Skills.Count);
        Assert.Null(Saved.Skills.Single(s => s.Skill.Name == "c#").Skill.BusinessApplication);
        Assert.Equal("Example ERP", Saved.Skills.Single(s => s.Skill.Name == "orders").Skill.BusinessApplication);
        Profiles.Verify(p => p.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>Duplicate names are allowed. A duplicate skill in the same form must be fixed.</summary>
    [Fact]
    public void Duplicate_member_name_is_informational_but_duplicate_skill_blocks_save()
    {
        Directory = [new TeamMember("Casey Example")];
        var page = Render<AddMember>();
        var name = page.Find("input[aria-label='Name']");
        name.Input(" caSEY example ");
        name.Blur();
        page.WaitForAssertion(() => Assert.Contains("A member with this name already exists", page.Markup));

        page.FindComponent<SkillAutocomplete>().Find("input").Input("SQL");
        Click(page, "Add another skill");
        page.FindComponents<SkillAutocomplete>()[1].Find("input").Input(" sql ");
        Click(page, "Save");
        Notifications.WaitForAssertion(() => Assert.Contains("You've already added this skill", Notifications.Find(".mud-snackbar").TextContent));
        AssertNoSave();

        page.FindComponents<SkillEntryRow>()[1].Find("button[aria-label^='Remove']").Click();
        Click(page, "Save");
        Assert.NotNull(Saved);
        Assert.Single(Saved.Skills);
    }

    /// <summary>Keep form values on a recoverable error without exposing the exception.</summary>
    [Fact]
    public void Failed_save_preserves_details_for_retry()
    {
        Profiles.Setup(p => p.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("private database details"));
        var page = Render<AddMember>();
        page.Find("input[aria-label='Name']").Input("Example");
        page.FindComponent<SkillAutocomplete>().Find("input").Input("Rust");
        Click(page, "Save");

        Assert.Contains("try again", page.Find("[role=alert]").TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("private database details", page.Markup);
        Assert.Equal("Example", page.Find("input[aria-label='Name']").GetAttribute("value"));
        Assert.Equal("Rust", page.FindComponent<SkillAutocomplete>().Find("input").GetAttribute("value"));
    }
}
