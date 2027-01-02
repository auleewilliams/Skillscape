using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using MudBlazor;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Models;
using Skillscape.Web.Components.Directory;
using Skillscape.Web.Components.Skills;
using Skillscape.Web.Pages;

namespace Skillscape.Web.Tests.Pages;

/// <summary>Exercise the edit route with existing profiles, unavailable profiles and failed saves.</summary>
public sealed class EditProfileTests : ProfileFormTestContext
{
    /// <summary>A queued click cannot add another row after the circuit reaches the limit.</summary>
    [Theory]
    [InlineData(99, 100)]
    [InlineData(101, 101)]
    public async Task Skill_row_limit_stops_queued_clicks_and_allows_replacements(int existing, int limit)
    {
        Current = new TeamMember("Casey");
        for (var i = 1; i <= existing; i++)
        {
            Current.AssignSkill(new Skill($"Skill {i}", SkillCategory.Technical), Proficiency.Beginner);
        }
        var page = Render<EditProfile>(parameters => parameters.Add(p => p.Id, Current.Id));
        var add = page.FindComponents<MudButton>().Single(button => button.Instance.Class == "add-skill").Instance.OnClick;

        await page.InvokeAsync(() => add.InvokeAsync(new()));
        await page.InvokeAsync(() => add.InvokeAsync(new()));

        Assert.Equal(limit, page.FindComponents<SkillEntryRow>().Count);
        Assert.True(page.Find("button.add-skill").HasAttribute("disabled"));
        Assert.Contains($"{limit} skills", page.Find("[role=status]").TextContent);
        var focusCount = JSInterop.Invocations["Blazor._internal.domWrapper.focus"].Count;
        await page.InvokeAsync(() => page.FindAll("button[aria-label^='Remove ']").Last().ClickAsync(new()));
        Assert.False(page.Find("button.add-skill").HasAttribute("disabled"));
        JSInterop.VerifyFocusAsyncInvoke(focusCount + 1);
        AssertNoSave();
    }

    /// <summary>Ignore a queued row removal during a write so the submitted skill survives a failed save.</summary>
    [Fact]
    public async Task Pending_save_keeps_the_skill_draft_for_retry()
    {
        Current = new TeamMember("Casey");
        var pending = new TaskCompletionSource<TeamMember>(TaskCreationOptions.RunContinuationsAsynchronously);
        Profiles.Setup(p => p.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>())).Returns(pending.Task);
        var page = Render<EditProfile>(parameters => parameters.Add(p => p.Id, Current.Id));
        await ClickAsync(page, "Add a skill");
        await EnterAsync(page, "Skill name", "SQL");
        var remove = page.FindComponent<SkillEntryRow>().Instance.Remove;

        var save = ClickAsync(page, "Save");
        page.WaitForAssertion(() => Assert.Contains("Saving", page.Markup));
        await page.InvokeAsync(() => remove.InvokeAsync());
        var error = new InvalidOperationException();
        pending.SetException(error);
        await save;
        AssertLogged(LogLevel.Error, $"Could not save member {Current.Id}.", error);

        Assert.Contains("try again", page.Find("[role=alert]").TextContent);
        Assert.Equal("SQL", page.FindComponent<SkillAutocomplete>().Find("input").GetAttribute("value"));
    }

    /// <summary>Show the saved identity even with an invalid draft. Cancelling must leave the draft intact.</summary>
    [Fact]
    public async Task Archive_confirmation_identifies_the_saved_member_and_cancel_keeps_the_form()
    {
        Current = new TeamMember("Casey Example", "Analyst", "Operations");
        Navigation.NavigateTo($"/member/{Current.Id}/edit");
        var dialogs = Render<MudDialogProvider>();
        var page = Render<EditProfile>(parameters => parameters.Add(p => p.Id, Current.Id));
        await EnterAsync(page, "Name", "Unsaved");
        var prompt = ClickAsync(page, "Archive Member");

        var dialog = dialogs.WaitForElement("[role=dialog]");
        var details = dialogs.Find("[role=dialog] [role=region][aria-label='Archive details']");
        Assert.Equal("0", details.GetAttribute("tabindex"));
        Assert.Contains("Casey Example", dialog.TextContent);
        Assert.Contains("Analyst", dialog.TextContent);
        Assert.Contains("Operations", dialog.TextContent);
        Assert.Contains("unsaved", dialog.TextContent, StringComparison.OrdinalIgnoreCase);
        AssertNoSave();
        await ClickAsync(dialogs, "Cancel");
        await prompt;

        AssertNoSave();
        Assert.False(Current.IsArchived);
        Assert.Equal("Unsaved", page.Find("input[aria-label='Name']").GetAttribute("value"));
        Assert.EndsWith($"/member/{Current.Id}/edit", Navigation.Uri);
    }

    /// <summary>Only a confirmed, committed archive refreshes viewers and returns to the directory.</summary>
    [Fact]
    public async Task Confirming_archives_only_saved_details_notifies_viewers_and_returns_to_the_directory()
    {
        Current = new TeamMember("Casey");
        Current.AssignSkill(new Skill("SQL", SkillCategory.Technical), Proficiency.Expert);
        Navigation.NavigateTo($"/member/{Current.Id}/edit");
        var updates = new List<Guid>();
        Services.GetRequiredService<DirectoryUpdates>().ProfileSaved += updates.Add;
        var dialogs = Render<MudDialogProvider>();
        var page = Render<EditProfile>(parameters => parameters.Add(p => p.Id, Current.Id));
        await EnterAsync(page, "Name", "");
        await page.InvokeAsync(() => page.Find("button[aria-label='Remove SQL']").ClickAsync(new()));
        var prompt = ClickAsync(page, "Archive Member");
        dialogs.WaitForElement("[role=dialog]");
        AssertNoSave();
        Assert.Empty(updates);
        await ClickAsync(dialogs, "Archive Member");
        await prompt;

        Assert.True(Current.IsArchived);
        Assert.Equal("Casey", Current.Name);
        Assert.Equal(Proficiency.Expert, Assert.Single(Current.Skills).Proficiency);
        Profiles.Verify(p => p.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal([Current.Id], updates);
        Assert.Equal(Navigation.BaseUri, Navigation.Uri);
        Notifications.WaitForAssertion(() => Assert.Contains("Member archived", Notifications.Find("[role=status]").TextContent));
        Assert.NotNull(Notifications.Find("button[aria-label='Close']"));
    }

    /// <summary>While the write is pending, neither another archive nor Save can submit the draft.</summary>
    [Fact]
    public async Task Pending_archive_disables_writes_and_waits_for_commit_before_navigating()
    {
        Current = new TeamMember("Casey");
        Navigation.NavigateTo($"/member/{Current.Id}/edit");
        var pending = new TaskCompletionSource<TeamMember>(TaskCreationOptions.RunContinuationsAsynchronously);
        Profiles.Setup(p => p.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>())).Returns(pending.Task);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<EditProfile>(parameters => parameters.Add(p => p.Id, Current.Id));
        var prompt = ClickAsync(page, "Archive Member");
        dialogs.WaitForElement("[role=dialog]");
        await ClickAsync(dialogs, "Archive Member");

        page.WaitForAssertion(() => Assert.Contains("Archiving", page.Markup));
        Assert.All(page.FindAll(".profile-actions button"), button => Assert.True(button.HasAttribute("disabled")));
        Assert.EndsWith($"/member/{Current.Id}/edit", Navigation.Uri);
        Current.Archive();
        pending.SetResult(Current);
        await prompt;
        Assert.Equal(Navigation.BaseUri, Navigation.Uri);
        Profiles.Verify(p => p.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>Do not lose a draft or publish an update on a failed or stale archive.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failed_archive_keeps_the_draft_and_offers_recovery(bool conflict)
    {
        Current = new TeamMember("Casey");
        Navigation.NavigateTo($"/member/{Current.Id}/edit");
        var dialogs = Render<MudDialogProvider>();
        var updates = new List<Guid>();
        Services.GetRequiredService<DirectoryUpdates>().ProfileSaved += updates.Add;
        Exception error = conflict ? new ProfileConflictException() : new InvalidOperationException("private error");
        Profiles.Setup(p => p.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>())).ThrowsAsync(error);
        var page = Render<EditProfile>(parameters => parameters.Add(p => p.Id, Current.Id));
        await EnterAsync(page, "Name", "Unsaved");
        var prompt = ClickAsync(page, "Archive Member");
        dialogs.WaitForElement("[role=dialog]");
        await ClickAsync(dialogs, "Archive Member");
        await prompt;

        Assert.False(Current.IsArchived);
        Assert.Empty(updates);
        Assert.EndsWith($"/member/{Current.Id}/edit", Navigation.Uri);
        Assert.DoesNotContain("private error", page.Markup);
        Assert.Equal("Unsaved", page.Find("input[aria-label='Name']").GetAttribute("value"));
        var alert = page.Find("[role=alert]");
        Assert.Contains(conflict ? "Reload profile" : "try again", alert.TextContent);
        Assert.Equal(conflict, page.FindAll("button").Single(b => b.TextContent.Trim() == "Archive Member").HasAttribute("disabled"));
        if (conflict)
        {
            // Two people editing one profile is ordinary use, not a fault.
            Assert.Empty(Log.Entries);
        }
        else
        {
            AssertLogged(LogLevel.Error, $"Could not archive member {Current.Id}.", error);
        }
    }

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
        var error = new InvalidOperationException("private error");
        request.SetException(error);
        page.WaitForAssertion(() => Assert.Contains("Retry", page.Find("[role=alert]").TextContent));
        AssertLogged(LogLevel.Error, $"Could not load member {Current.Id}.", error);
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
