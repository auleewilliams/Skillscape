using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using MudBlazor;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Web.Components.Directory;
using Skillscape.Web.Components.Profile;
using Skillscape.Web.Components.Skills;
using Skillscape.Web.Pages;

namespace Skillscape.Web.Tests.Pages;

/// <summary>Verify the read-only profile separately from the compact directory cards and the editor.</summary>
public sealed class MemberProfileTests : ProfileFormTestContext
{
    /// <summary>Show every assignment, including those beyond the compact card limit, in labelled sections.</summary>
    [Fact]
    public void Full_profile_shows_identity_and_every_skill_in_its_category()
    {
        Current = new TeamMember("Casey Example", "Analyst", "Operations");
        Current.AssignSkill(new Skill("Payroll", SkillCategory.DomainKnowledge, "Example ERP"), Proficiency.Intermediate);
        Current.AssignSkill(new Skill("SQL", SkillCategory.Technical), Proficiency.Expert);
        Current.AssignSkill(new Skill("Azure", SkillCategory.Technical), Proficiency.Beginner);
        Current.AssignSkill(new Skill("Git", SkillCategory.Technical), Proficiency.Intermediate);
        Current.AssignSkill(new Skill("TypeScript", SkillCategory.Technical), Proficiency.Expert);

        var page = Show(Current.Id);

        Assert.Equal(Current.Name, page.Find("h1").TextContent);
        Assert.Contains("Analyst", page.Markup);
        Assert.Contains("Operations", page.Markup);
        Assert.Contains("Edit Profile", page.Find($"a[href='/member/{Current.Id}/edit']").TextContent);
        Assert.Contains("Back to directory", page.Find("a[href='/']").TextContent);
        var groups = page.FindComponents<SkillCategoryGroup>();
        Assert.Equal(["Technical", "Domain Knowledge"], groups.Select(group => group.Find("h2").TextContent.Trim()));
        Assert.All(groups, group =>
        {
            Assert.Equal(group.Find("h2").Id, group.Find("section[aria-labelledby]").GetAttribute("aria-labelledby"));
            Assert.NotNull(group.FindComponent<MudGrid>());
        });
        Assert.Equal(["Azure", "Git", "SQL", "TypeScript"],
            groups[0].FindAll(".skill-label").Select(label => label.TextContent.Trim()));
        Assert.Equal(["Beginner", "Intermediate", "Expert", "Expert"],
            groups[0].FindAll(".skill-level").Select(level => level.TextContent.Trim()));
        var domain = Assert.Single(groups[1].FindComponents<SkillChip>());
        Assert.Contains("Payroll (Example ERP)", domain.Find(".skill-label").TextContent);
        Assert.Equal("Intermediate", domain.Find(".skill-level").TextContent.Trim());
        Assert.Empty(page.FindAll("input, button:not(.skill-chip), .skill-chip a"));
        Assert.Equal(5, page.FindAll("button.skill-chip").Count);
        Assert.Contains("Find everyone with this skill", domain.Find("button").TextContent);
        Reader.VerifyNoOtherCalls();
        AssertNoSave();
    }

    /// <summary>Omit absent categories and optional identifying details.</summary>
    [Theory]
    [InlineData(SkillCategory.Technical, "Technical")]
    [InlineData(SkillCategory.DomainKnowledge, "Domain Knowledge")]
    public void Single_category_has_no_empty_section(SkillCategory category, string heading)
    {
        Current = new TeamMember("Sam");
        Current.AssignSkill(new Skill("Example skill", category), Proficiency.Beginner);

        var page = Show(Current.Id);

        Assert.Equal(heading, Assert.Single(page.FindAll("h2")).TextContent.Trim());
        Assert.Single(page.FindComponents<SkillChip>());
        Assert.Empty(page.FindAll(".member-details, .skill-application"));
        Assert.DoesNotContain("No skills", page.Markup);
    }

    /// <summary>A member with no assignments can reach the editor from the prompt.</summary>
    [Fact]
    public void Empty_skills_prompt_links_to_the_members_editor()
    {
        Current = new TeamMember("Sam Example");

        var page = Show(Current.Id);

        Assert.Equal(Current.Name, page.Find("h1").TextContent);
        var empty = page.Find("[role=status]");
        Assert.Contains("No skills", empty.TextContent);
        Assert.NotNull(empty.QuerySelector($"a[href='/member/{Current.Id}/edit']"));
        Assert.Empty(page.FindComponents<SkillCategoryGroup>());
        Assert.DoesNotContain("Member not found", page.Markup);
    }

    /// <summary>Unavailable identities stay on the profile route with a way back, without disclosing archived data.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Missing_and_archived_members_have_no_details_or_edit_link(bool archived)
    {
        if (archived)
        {
            Current = new TeamMember("Former teammate");
            Current.AssignSkill(new Skill("Legacy system", SkillCategory.Technical), Proficiency.Expert);
            Current.Archive();
        }
        var id = Current?.Id ?? Guid.NewGuid();
        Navigation.NavigateTo($"/member/{id}");

        var page = Show(id);

        Assert.Contains("Member not found", page.Markup);
        Assert.Contains("Back to directory", page.Find("a[href='/']").TextContent);
        Assert.Empty(page.FindAll("a[href$='/edit'], .skill-chip"));
        Assert.DoesNotContain("Former teammate", page.Markup);
        Assert.DoesNotContain("Legacy system", page.Markup);
        Assert.EndsWith($"/member/{id}", Navigation.Uri);
    }

    /// <summary>Distinguish loading and transient failures from absence. Retry the same ID.</summary>
    [Fact]
    public async Task Failed_load_can_be_retried_without_disclosing_the_exception()
    {
        Current = new TeamMember("Casey");
        var request = new TaskCompletionSource<TeamMember?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Profiles.SetupSequence(p => p.FindAsync(Current.Id, It.IsAny<CancellationToken>()))
            .Returns(request.Task).ReturnsAsync(Current);
        var page = Render<MemberProfile>(parameters => parameters.Add(p => p.Id, Current.Id));
        Assert.Contains("Loading", page.Find("[role=status]").TextContent);
        Assert.DoesNotContain("Member not found", page.Markup);
        Assert.Equal("polite", page.Find("h1").GetAttribute("aria-live"));

        var error = new InvalidOperationException("private database details");
        request.SetException(error);
        page.WaitForAssertion(() => Assert.Contains("Retry", page.Find("[role=alert]").TextContent));
        AssertLogged(LogLevel.Error, $"Could not load member {Current.Id}.", error);
        Assert.DoesNotContain("private database details", page.Markup);
        Assert.Empty(page.FindAll("a[href$='/edit']"));
        await ClickAsync(page, "Retry");

        Assert.Equal("Casey", page.Find("h1").TextContent);
        Assert.Empty(page.FindAll("[role=alert]"));
    }

    /// <summary>A slow response cannot reveal a previous profile after the route changes.</summary>
    [Fact]
    public async Task Changing_member_clears_details_and_ignores_outdated_reads()
    {
        Current = new TeamMember("First");
        var page = Show(Current.Id);
        var slow = new TeamMember("Outdated");
        var request = new TaskCompletionSource<TeamMember?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        Profiles.Setup(p => p.FindAsync(slow.Id, It.IsAny<CancellationToken>())).Returns((Guid _, CancellationToken token) =>
        {
            started.SetResult(token);
            return request.Task;
        });
        page.Render(parameters => parameters.Add(p => p.Id, slow.Id));
        var pending = await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.DoesNotContain("First", page.Markup);
        Assert.Empty(page.FindAll("a[href$='/edit']"));

        Current = new TeamMember("Latest");
        page.Render(parameters => parameters.Add(p => p.Id, Current.Id));
        Assert.True(pending.IsCancellationRequested);
        page.WaitForAssertion(() => Assert.Equal("Latest", page.Find("h1").TextContent));
        var renders = page.RenderCount;
        request.SetResult(slow);
        page.WaitForState(() => page.RenderCount > renders);

        Assert.Equal("Latest", page.Find("h1").TextContent);
        Assert.NotNull(page.Find($"a[href='/member/{Current.Id}/edit']"));
    }

    /// <summary>Only saves for this member refresh the view. Navigating away ends the subscription.</summary>
    [Fact]
    public async Task Open_profile_refreshes_after_matching_saves_until_disposed()
    {
        Current = new TeamMember("Casey");
        var updates = Services.GetRequiredService<DirectoryUpdates>();
        var page = Show(Current.Id);
        updates.NotifySaved(Guid.NewGuid());
        Current.AssignSkill(new Skill("SQL", SkillCategory.Technical), Proficiency.Expert);
        updates.NotifySaved(Current.Id);
        page.WaitForAssertion(() => Assert.Contains("SQL", page.Find(".skill-label").TextContent));

        await DisposeComponentsAsync();
        updates.NotifySaved(Current.Id);
        Profiles.Verify(p => p.FindAsync(Current.Id, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    private IRenderedComponent<MemberProfile> Show(Guid id)
    {
        var page = Render<MemberProfile>(parameters => parameters.Add(p => p.Id, id));
        page.WaitForState(() => page.FindAll(".directory-loading").Count == 0);
        return page;
    }
}
