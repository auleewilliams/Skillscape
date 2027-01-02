using Bunit;
using Microsoft.Extensions.Logging;
using Moq;
using MudBlazor;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Models;
using Skillscape.Tests;
using Skillscape.Web.Components.Directory;
using Skillscape.Web.Components.Skills;
using Skillscape.Web.Pages;

namespace Skillscape.Web.Tests.Pages;

/// <summary>Registration through the rendered form, including catalog suggestions and free text.</summary>
public sealed class AddMemberTests : ProfileFormTestContext
{
    /// <summary>Other viewers should see committed changes without losing their directory filters.</summary>
    [Fact]
    public async Task An_open_directory_reflects_registration_and_skill_removal_without_refreshing()
    {
        var other = new TeamMember("Other");
        Reader.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DirectoryQuery query, CancellationToken _) =>
                DirectorySamples.Execute(query, Saved is null ? [other] : [other, Saved]));
        var directory = Render<TeamDirectory>();
        await ClickAsync(directory, "Technical");
        Assert.Empty(directory.FindComponents<MemberCard>());

        var registration = Render<AddMember>();
        await EnterAsync(registration, "Name", "Casey");
        await EnterAsync(registration, "Skill name", "SQL");
        Assert.Empty(directory.FindComponents<MemberCard>());
        await ClickAsync(registration, "Save");
        directory.WaitForAssertion(() => Assert.Contains("Casey", Assert.Single(directory.FindComponents<MemberCard>()).Markup));

        Current = Assert.IsType<TeamMember>(Saved);
        var edit = Render<EditProfile>(p => p.Add(e => e.Id, Current.Id));
        await edit.InvokeAsync(() => edit.Find("button[aria-label='Remove SQL']").ClickAsync(new()));
        Assert.Single(directory.FindComponents<MemberCard>());
        await ClickAsync(edit, "Save");
        directory.WaitForAssertion(() => Assert.Contains("No members match your search", directory.Markup));
        Assert.Empty(directory.FindComponents<MemberCard>());
    }

    /// <summary>Invalid names do not persist a blank member or remove the initial skill row.</summary>
    [Fact]
    public async Task Name_is_required_and_cancel_returns_to_the_directory()
    {
        var page = Render<AddMember>();
        Assert.DoesNotContain("Archive Member", page.Markup);
        await EnterAsync(page, "Name", "  ");
        await ClickAsync(page, "Save");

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
        await EnterAsync(page, "Name", "Example");
        await EnterAsync(page, "Skill name", "New skill");
        var category = page.FindComponent<MudSelect<SkillCategory>>();
        await page.InvokeAsync(() => category.Instance.ValueChanged.InvokeAsync(SkillCategory.DomainKnowledge));
        await EnterAsync(page, "Business application", "App");
        await page.InvokeAsync(() => category.Instance.ValueChanged.InvokeAsync(SkillCategory.Technical));
        Assert.Empty(page.FindAll("input[aria-label='Business application']"));
        await ClickAsync(page, "Save");

        Assert.NotNull(Saved);
        Assert.Null(Assert.Single(Saved.Skills).Skill.BusinessApplication);
    }

    /// <summary>A catalog outage prevents suggestions but does not block free-text skill entry.</summary>
    [Fact]
    public async Task Failed_suggestions_preserve_typed_names()
    {
        var error = new InvalidOperationException("private catalog error");
        Catalog.Setup(c => c.FindByPrefixAsync("rust", It.IsAny<int>(), It.IsAny<CancellationToken>())).ThrowsAsync(error);
        var page = Render<AddMember>();
        await EnterAsync(page, "Name", "Example");
        await EnterAsync(page, "Skill name", "Rust");
        page.WaitForAssertion(() => Assert.Contains("Suggestions are unavailable", page.Markup), TimeSpan.FromSeconds(3));
        Assert.DoesNotContain("private catalog error", page.Markup);
        AssertLogged(LogLevel.Warning, "Could not load skill suggestions.", error);
        await ClickAsync(page, "Save");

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
        await EnterAsync(page, "Name", " Casey Example ");
        await EnterAsync(page, "Role", " Analyst ");
        await EnterAsync(page, "Department", " Finance ");
        var input = page.FindComponent<MudAutocomplete<string>>();
        await EnterAsync(page, "Skill name", "pAy");
        Popovers.WaitForAssertion(() => Assert.Contains("Payroll", Popovers.Markup), TimeSpan.FromSeconds(3));
        Assert.DoesNotContain("SQL", Popovers.Markup);
        await page.InvokeAsync(() => input.Instance.SelectOptionAsync("Payroll"));

        var chip = page.Find(".skill-chip");
        Assert.Contains("Payroll", chip.TextContent);
        Assert.Contains("Example ERP", page.Markup);
        Assert.Contains("Domain Knowledge", page.Markup);
        var select = page.FindComponent<MudSelect<Proficiency>>();
        await page.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(Proficiency.Expert));
        await ClickAsync(page, "Save");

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
        await EnterAsync(page, "Name", "Casey");
        await EnterAsync(page, "Skill name", "C#");
        Assert.Empty(page.FindAll("input[aria-label='Business application']"));
        await ClickAsync(page, "Add another skill");
        var row = page.FindComponents<SkillEntryRow>()[1];
        await EnterAsync(row, "Skill name", " Orders ");
        var category = row.FindComponent<MudSelect<SkillCategory>>();
        await page.InvokeAsync(() => category.Instance.ValueChanged.InvokeAsync(SkillCategory.DomainKnowledge));
        await EnterAsync(row, "Business application", " Example ERP ");
        await ClickAsync(page, "Save");

        Assert.NotNull(Saved);
        Assert.Equal(2, Saved.Skills.Count);
        Assert.Null(Saved.Skills.Single(s => s.Skill.Name == "c#").Skill.BusinessApplication);
        Assert.Equal("Example ERP", Saved.Skills.Single(s => s.Skill.Name == "orders").Skill.BusinessApplication);
        Profiles.Verify(p => p.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>Show the shared details and wait for a second Save before accepting them.</summary>
    [Fact]
    public async Task Different_details_for_a_shared_skill_are_explained_before_saving()
    {
        var payroll = new Skill("Payroll", SkillCategory.DomainKnowledge, "Example ERP");
        Skills = [payroll];
        var page = Render<AddMember>();
        await EnterAsync(page, "Name", "Casey");
        await EnterAsync(page, "Skill name", " payROLL ");
        var level = page.FindComponent<MudSelect<Proficiency>>();
        await page.InvokeAsync(() => level.Instance.ValueChanged.InvokeAsync(Proficiency.Expert));
        await ClickAsync(page, "Add another skill");
        await EnterAsync(page.FindComponents<SkillEntryRow>()[1], "Skill name", "Rust");
        await ClickAsync(page, "Save");

        Assert.Null(Saved);
        var alert = page.Find("[role=alert]");
        Assert.Contains("save again", alert.TextContent);
        // The added row took focus first.
        JSInterop.VerifyFocusAsyncInvoke(2)[^1].Arguments[0].ShouldBeElementReferenceTo(alert.ParentElement!);
        var rows = page.FindComponents<SkillEntryRow>();
        Assert.Contains("Payroll", rows[0].Find(".skill-chip").TextContent);
        Assert.Contains("already in the shared skill list as Domain Knowledge for Example ERP", rows[0].Find(".field-note").TextContent);
        Assert.Empty(rows[1].FindAll(".field-note, .skill-chip"));
        Assert.Equal("Casey", page.Find("input[aria-label='Name']").GetAttribute("value"));
        Assert.Empty(Log.Entries);

        await ClickAsync(page, "Save");
        Assert.NotNull(Saved);
        var assigned = Saved.Skills.Single(link => link.SkillId == payroll.Id);
        Assert.Equal(Proficiency.Expert, assigned.Proficiency);
        Assert.Equal(2, Saved.Skills.Count);
        Assert.EndsWith($"/member/{Saved.Id}", Navigation.Uri);
    }

    /// <summary>The duplicate name check is optional, but an operator still needs to know it failed.</summary>
    [Fact]
    public async Task Failed_name_check_is_logged_without_the_name()
    {
        var error = new InvalidOperationException("private database details");
        Profiles.Setup(p => p.ReadNamesAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ThrowsAsync(error);
        var page = Render<AddMember>();
        await EnterAsync(page, "Name", "Casey");
        await page.InvokeAsync(() => page.Find("input[aria-label='Name']").BlurAsync(new()));

        page.WaitForAssertion(() => Assert.Contains("You can still save this profile", page.Markup));
        AssertLogged(LogLevel.Warning, "Could not check for duplicate member names.", error);
    }

    /// <summary>Duplicate names are allowed. A duplicate skill in the same form must be fixed.</summary>
    [Fact]
    public async Task Duplicate_member_name_is_informational_but_duplicate_skill_blocks_save()
    {
        Directory = [new TeamMember("Casey Example")];
        var page = Render<AddMember>();
        await EnterAsync(page, "Name", " caSEY example ");
        await page.InvokeAsync(() => page.Find("input[aria-label='Name']").BlurAsync(new()));
        page.WaitForAssertion(() => Assert.Contains("A member with this name already exists", page.Markup));

        await EnterAsync(page, "Skill name", "SQL");
        await ClickAsync(page, "Add another skill");
        await EnterAsync(page.FindComponents<SkillEntryRow>()[1], "Skill name", " sql ");
        await ClickAsync(page, "Save");
        Notifications.WaitForAssertion(() => Assert.Contains("You've already added this skill", Notifications.Find(".mud-snackbar").TextContent));
        AssertNoSave();

        await page.InvokeAsync(() => page.FindComponents<SkillEntryRow>()[1].Find("button[aria-label^='Remove']").ClickAsync(new()));
        await ClickAsync(page, "Save");
        Assert.NotNull(Saved);
        Assert.Single(Saved.Skills);
    }

    /// <summary>Application-level conflicts get the same warning as duplicate rows caught in the form.</summary>
    [Fact]
    public async Task Duplicate_reported_by_the_service_keeps_the_draft_open()
    {
        Profiles.Setup(p => p.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DuplicateSkillException());
        var page = Render<AddMember>();
        await EnterAsync(page, "Name", "Casey");
        await EnterAsync(page, "Skill name", "SQL");
        await ClickAsync(page, "Save");

        Notifications.WaitForAssertion(() => Assert.Contains("You've already added this skill", Notifications.Find(".mud-snackbar").TextContent));
        Assert.Empty(page.FindAll("[role=alert]"));
        Assert.Equal("SQL", page.FindComponent<SkillAutocomplete>().Find("input").GetAttribute("value"));
    }

    /// <summary>The form and application both guard against invalid enum values.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Invalid_selections_have_actionable_feedback(bool category)
    {
        var page = Render<AddMember>();
        await EnterAsync(page, "Name", "Casey");
        await EnterAsync(page, "Skill name", "New skill");
        if (category)
        {
            var select = page.FindComponent<MudSelect<SkillCategory>>();
            await page.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync((SkillCategory)0));
        }
        else
        {
            var select = page.FindComponent<MudSelect<Proficiency>>();
            await page.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync((Proficiency)0));
        }

        await ClickAsync(page, "Save");
        Assert.Contains(category ? "Choose a category" : "Choose a proficiency", page.Markup);
        AssertNoSave();
    }

    /// <summary>Two queued clicks from the same form must not create two members while navigation is pending.</summary>
    [Fact]
    public async Task Repeated_save_before_navigation_creates_only_one_member()
    {
        var page = Render<AddMember>();
        await EnterAsync(page, "Name", "Casey");
        await EnterAsync(page, "Skill name", "SQL");
        var save = page.FindComponents<MudButton>()
            .Single(button => button.FindAll("button").Any(element => element.TextContent.Trim() == "Save")).Instance.OnClick;
        await page.InvokeAsync(() => save.InvokeAsync(new()));
        await page.InvokeAsync(() => save.InvokeAsync(new()));

        Profiles.Verify(p => p.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.NotNull(Saved);
        Assert.EndsWith($"/member/{Saved.Id}", Navigation.Uri);
    }

    /// <summary>Keep form values on a recoverable error without exposing the exception.</summary>
    [Fact]
    public async Task Failed_save_preserves_details_for_retry()
    {
        var error = new InvalidOperationException("private database details");
        Profiles.Setup(p => p.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>())).ThrowsAsync(error);
        var page = Render<AddMember>();
        await EnterAsync(page, "Name", "Example");
        await EnterAsync(page, "Skill name", "Rust");
        await ClickAsync(page, "Save");

        Assert.Contains("try again", page.Find("[role=alert]").TextContent, StringComparison.OrdinalIgnoreCase);
        JSInterop.VerifyFocusAsyncInvoke().Arguments[0].ShouldBeElementReferenceTo(page.Find("[role=alert]").ParentElement!);
        Assert.DoesNotContain("private database details", page.Markup);
        AssertLogged(LogLevel.Error, "Could not register a new member.", error);
        Assert.Equal("Example", page.Find("input[aria-label='Name']").GetAttribute("value"));
        Assert.Equal("Rust", page.FindComponent<SkillAutocomplete>().Find("input").GetAttribute("value"));

        Profiles.Setup(p => p.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProfileChange change, CancellationToken _) => Saved = change.Apply(null, new Dictionary<string, Skill>()));
        await ClickAsync(page, "Save");
        Assert.NotNull(Saved);
        Assert.Equal("Rust", Assert.Single(Saved.Skills).Skill.DisplayName);
        Assert.EndsWith($"/member/{Saved.Id}", Navigation.Uri);
    }
}
