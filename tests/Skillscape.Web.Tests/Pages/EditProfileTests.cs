using Bunit;
using Moq;
using MudBlazor;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Models;
using Skillscape.Web.Components.Skills;
using Skillscape.Web.Pages;

namespace Skillscape.Web.Tests.Pages;

/// <summary>Exercise the edit route with existing profiles, unavailable profiles and failed saves.</summary>
public sealed class EditProfileTests : ProfileFormTestContext
{
    /// <summary>Populate all fields, then remove, modify and add assignments with a single Save.</summary>
    [Fact]
    public async Task Editing_rows_is_local_until_save_and_navigates_back_to_the_same_member()
    {
        Current = new TeamMember("Casey Example", "Developer", "Apps");
        Skills = [new Skill("SQL", SkillCategory.Technical), new Skill("Orders", SkillCategory.DomainKnowledge, "Example ERP")];
        Current.AssignSkill(Skills[0], Proficiency.Expert);
        Current.AssignSkill(Skills[1], Proficiency.Intermediate);
        var page = Render<EditProfile>(parameters => parameters.Add(p => p.Id, Current.Id));
        Assert.Equal("Casey Example", page.Find("input[aria-label='Name']").GetAttribute("value"));
        Assert.Equal("Developer", page.Find("input[aria-label='Role']").GetAttribute("value"));
        Assert.Equal("Apps", page.Find("input[aria-label='Department']").GetAttribute("value"));
        Assert.Equal(2, page.FindAll(".skill-chip").Count);
        Assert.Contains("Example ERP", page.Markup);
        Assert.Contains(page.FindAll($"a[href='/member/{Current.Id}']"), a => a.TextContent.Trim() == "Cancel");

        await page.InvokeAsync(() => page.Find("button[aria-label='Remove SQL']").ClickAsync(new()));
        Assert.Contains("Orders", Assert.Single(page.FindAll(".skill-chip")).TextContent);
        await EnterAsync(page, "Name", "Casey New");
        var select = page.FindComponent<MudSelect<Proficiency>>();
        Assert.Contains("Intermediate", select.Markup);
        await page.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(Proficiency.Expert));
        await ClickAsync(page, "Add another skill");
        await EnterAsync(page, "Skill name", "Rust");
        Assert.Equal(2, Current.Skills.Count);
        Assert.Equal("Casey Example", Current.Name);
        AssertNoSave();
        await ClickAsync(page, "Save");

        Assert.NotNull(Saved);
        Assert.Equal(Current.Id, Saved.Id);
        Assert.Equal("Casey New", Saved.Name);
        Assert.Equal(Proficiency.Expert, Saved.Skills.Single(s => s.Skill.Name == "orders").Proficiency);
        Assert.Contains(Saved.Skills, s => s.Skill.Name == "rust");
        Assert.DoesNotContain(Saved.Skills, s => s.Skill.Name == "sql");
        Assert.EndsWith($"/member/{Current.Id}", Navigation.Uri);
    }

    /// <summary>A member can remove the last skill without deleting the member.</summary>
    [Fact]
    public async Task Remove_final_chip_and_save_a_profile_without_skills()
    {
        Current = new TeamMember("Casey");
        Current.AssignSkill(new Skill("SQL", SkillCategory.Technical), Proficiency.Expert);
        var page = Render<EditProfile>(parameters => parameters.Add(p => p.Id, Current.Id));
        await page.InvokeAsync(() => page.Find("button[aria-label='Remove SQL']").ClickAsync(new()));
        Assert.Empty(page.FindComponents<SkillEntryRow>());
        await ClickAsync(page, "Save");
        Assert.NotNull(Saved);
        Assert.Empty(Saved.Skills);
    }

    /// <summary>Free text cannot bypass the duplicate warning when a skill was already held.</summary>
    [Fact]
    public async Task Duplicate_skill_reports_a_warning_without_changing_the_profile()
    {
        Current = new TeamMember("Casey");
        Current.AssignSkill(new Skill("SQL", SkillCategory.Technical), Proficiency.Expert);
        var page = Render<EditProfile>(parameters => parameters.Add(p => p.Id, Current.Id));
        await ClickAsync(page, "Add another skill");
        await EnterAsync(page, "Skill name", " sqL ");
        await ClickAsync(page, "Save");

        Notifications.WaitForAssertion(() => Assert.Contains("You've already added this skill", Notifications.Find(".mud-snackbar").TextContent));
        Assert.Equal(Proficiency.Expert, Assert.Single(Current.Skills).Proficiency);
        AssertNoSave();
    }

    /// <summary>A pending read, failure and recovery are distinct from a missing record.</summary>
    [Fact]
    public async Task Load_error_is_retryable_without_exposing_private_details()
    {
        Current = new TeamMember("Casey");
        var request = new TaskCompletionSource<TeamMember?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Profiles.SetupSequence(p => p.FindAsync(Current.Id, It.IsAny<CancellationToken>()))
            .Returns(request.Task).ReturnsAsync(Current);
        var page = Render<EditProfile>(parameters => parameters.Add(p => p.Id, Current.Id));
        Assert.Contains("Loading", page.Find("[role=status]").TextContent);
        request.SetException(new InvalidOperationException("private error"));
        page.WaitForAssertion(() => Assert.Contains("Retry", page.Find("[role=alert]").TextContent));
        Assert.DoesNotContain("private error", page.Markup);
        await ClickAsync(page, "Retry");
        page.WaitForAssertion(() => Assert.Equal("Casey", page.Find("input[aria-label='Name']").GetAttribute("value")));
    }

    /// <summary>Unavailable members should not leave a writable form on screen.</summary>
    [Fact]
    public void Missing_member_returns_to_directory_with_a_notice()
    {
        var id = Guid.NewGuid();
        Navigation.NavigateTo($"/member/{id}/edit");
        var page = Render<EditProfile>(parameters => parameters.Add(p => p.Id, id));
        Assert.Empty(page.FindAll("input"));
        Assert.Equal(Navigation.BaseUri, Navigation.Uri);
        Notifications.WaitForAssertion(() => Assert.Contains("Member not found", Notifications.Markup));
        AssertNoSave();
    }

    /// <summary>A profile may be archived after the form has loaded.</summary>
    [Fact]
    public async Task Member_archived_before_save_returns_to_the_directory()
    {
        Current = new TeamMember("Casey");
        Navigation.NavigateTo($"/member/{Current.Id}/edit");
        var page = Render<EditProfile>(parameters => parameters.Add(p => p.Id, Current.Id));
        await EnterAsync(page, "Name", "Different");
        Current.Archive();
        await ClickAsync(page, "Save");

        Assert.Equal(Navigation.BaseUri, Navigation.Uri);
        Notifications.WaitForAssertion(() => Assert.Contains("Member not found", Notifications.Markup));
        Assert.Equal("Casey", Current.Name);
    }

    /// <summary>An earlier read completing after a route change must not replace the latest member.</summary>
    [Fact]
    public async Task Changing_member_while_loading_cancels_the_outdated_read()
    {
        var earlier = new TeamMember("Earlier");
        var pending = new TaskCompletionSource<TeamMember?>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken firstToken = default;
        Profiles.Setup(p => p.FindAsync(earlier.Id, It.IsAny<CancellationToken>())).Returns((Guid _, CancellationToken token) =>
        {
            firstToken = token;
            return pending.Task;
        });
        var page = Render<EditProfile>(parameters => parameters.Add(p => p.Id, earlier.Id));
        Current = new TeamMember("Latest");
        page.Render(parameters => parameters.Add(p => p.Id, Current.Id));
        Assert.True(firstToken.IsCancellationRequested);
        pending.SetResult(earlier);
        page.WaitForAssertion(() => Assert.Equal("Latest", page.Find("input[aria-label='Name']").GetAttribute("value")));
        await ClickAsync(page, "Save");
        Assert.Equal(Current.Id, Saved?.Id);
    }

    /// <summary>Keep the draft available for comparison and explain how to resolve a conflict.</summary>
    [Fact]
    public async Task Stale_profile_warns_before_reloading()
    {
        Current = new TeamMember("Casey");
        Profiles.Setup(p => p.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ProfileConflictException());
        var page = Render<EditProfile>(parameters => parameters.Add(p => p.Id, Current.Id));
        await EnterAsync(page, "Name", "Unsaved");
        await ClickAsync(page, "Save");

        Assert.Contains("reload", page.Find("[role=alert]").TextContent, StringComparison.OrdinalIgnoreCase);
        JSInterop.VerifyFocusAsyncInvoke().Arguments[0].ShouldBeElementReferenceTo(page.Find("[role=alert]").ParentElement!);
        Assert.Equal("Unsaved", page.Find("input[aria-label='Name']").GetAttribute("value"));
        Assert.Equal("Casey", Current.Name);
        Assert.True(page.FindAll("button").Single(b => b.TextContent.Trim() == "Save").HasAttribute("disabled"));
        Current = new TeamMember("Latest");
        await ClickAsync(page, "Reload profile");
        page.WaitForAssertion(() => Assert.Equal("Latest", page.Find("input[aria-label='Name']").GetAttribute("value")));
    }
}
