using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Services;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Models;
using Skillscape.Core.Services;
using Skillscape.Web.Components;
using Skillscape.Web.Components.Directory;
using Skillscape.Web.Components.Skills;
using Skillscape.Web.Pages;
using static Skillscape.Tests.DirectorySamples;

namespace Skillscape.Web.Tests.Pages;

/// <summary>Exercises the directory through its rendered controls and a replaceable read boundary.</summary>
public sealed class TeamDirectoryTests : BunitContext, IAsyncLifetime
{
    private static readonly DirectorySkill Sql = new("sql", "SQL", SkillCategory.Technical, Proficiency.Expert);
    private static readonly DirectorySkill Payroll = new("payroll", "Payroll", SkillCategory.DomainKnowledge, Proficiency.Intermediate, "Example ERP");
    private readonly Mock<ITeamDirectoryReader> _reader = new(MockBehavior.Strict);
    private readonly IRenderedComponent<MudPopoverProvider> _popovers;

    /// <summary>Use real MudBlazor controls and the real application service.</summary>
    public TeamDirectoryTests()
    {
        Services.AddMudServices();
        Services.AddSingleton<DirectoryUpdates>();
        Services.AddScoped<DirectoryState>();
        Services.AddScoped<TeamMemberService>();
        Services.AddSingleton(_reader.Object);
        Services.AddSingleton(Mock.Of<IMemberProfileStore>(MockBehavior.Strict));
        JSInterop.Mode = JSRuntimeMode.Loose;
        _popovers = Render<MudPopoverProvider>();
    }

    // The popover provider uses asynchronously disposable services.
    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;
    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    /// <summary>Duplicate names have individual links. Skills are grouped, labelled and read-only.</summary>
    [Fact]
    public void Cards_show_identity_grouped_skills_and_proficiency()
    {
        var first = Member("River", "Analyst", "Operations", Sql, Payroll);
        var second = Member("River", "Engineer", null);
        var page = Show(first, second, Archived("Hidden", Sql));

        Assert.Equal(2, page.FindComponents<MemberCard>().Count);
        var link = page.Find($"a[href='/member/{first.Id}']");
        Assert.Contains("River", link.TextContent);
        Assert.Contains("Analyst", link.TextContent);
        Assert.Contains("Operations", link.TextContent);
        Assert.DoesNotContain("SQL", link.TextContent);
        var card = page.FindAll(".member-card")[0];
        Assert.Contains("Technical", card.TextContent);
        Assert.Contains("Domain Knowledge", card.TextContent);
        Assert.Contains("Payroll (Example ERP)", card.TextContent);
        var chips = page.FindComponents<SkillChip>();
        Assert.Equal(2, chips.Count);
        Assert.Contains("SQL", chips[0].Markup);
        Assert.Contains("Expert", chips[0].Markup);
        Assert.Contains("Payroll", chips[1].Markup);
        Assert.Contains("Intermediate", chips[1].Markup);
        Assert.NotNull(page.Find($"a[href='/member/{second.Id}']"));
        Assert.Contains("No skills", page.FindAll(".member-card")[1].TextContent);
        Assert.DoesNotContain("Hidden", page.Markup);
        Assert.Contains("Add Team Member", page.Find("a[href='/member/new']").TextContent);
    }

    /// <summary>Returning from a card preserves the current page and criteria in the live directory.</summary>
    [Fact]
    public async Task Opening_a_full_profile_and_returning_preserves_the_directory_page_and_filters()
    {
        var members = Enumerable.Range(1, 13).Select(n => Member($"Member {n:D2}", Sql, Payroll)).ToArray();
        _reader.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DirectoryQuery query, CancellationToken _) => Execute(query, members));
        var navigation = Services.GetRequiredService<NavigationManager>();
        var profiles = Mock.Get(Services.GetRequiredService<IMemberProfileStore>());
        var selected = members[^1];
        profiles.Setup(p => p.FindAsync(selected.Id, It.IsAny<CancellationToken>())).ReturnsAsync(selected);
        var page = Render<Routes>();
        page.Find("input[aria-label='Search by name or skill']").Input("Member");
        page.WaitForAssertion(() => Assert.NotNull(page.Find(".clear-filters")), TimeSpan.FromSeconds(3));
        page.FindComponent<CategoryFilter>().FindAll("button").Single(c => c.TextContent == "Technical").Click();
        await page.InvokeAsync(() => page.FindComponent<MudSelect<string>>().Instance.ValueChanged.InvokeAsync("SQL"));
        var pagination = page.FindComponent<MudPagination>();
        await page.InvokeAsync(() => pagination.Instance.SelectedChanged.InvokeAsync(2));
        Assert.Contains("Member 13", Assert.Single(page.FindComponents<MemberCard>()).Markup);

        var profile = page.Find("main .member-card a").GetAttribute("href");
        await page.InvokeAsync(() => navigation.NavigateTo(profile!));
        page.WaitForAssertion(() => Assert.Equal(2, page.FindComponents<SkillChip>().Count));
        Assert.Empty(page.FindComponents<MemberCard>());
        Assert.Empty(page.FindComponents<TeamDirectory>());

        var back = page.Find("main a[href='/']").GetAttribute("href");
        await page.InvokeAsync(() => navigation.NavigateTo(back!));
        page.WaitForAssertion(() => Assert.Contains("Member 13", Assert.Single(page.FindComponents<MemberCard>()).Markup));
        Assert.Contains("SQL", Assert.Single(page.FindComponents<SkillChip>()).Markup);
        Assert.Equal("Member", page.Find("input[aria-label='Search by name or skill']").GetAttribute("value"));
        Assert.Equal("SQL", page.FindComponent<MudSelect<string>>().Find("input").GetAttribute("value"));
        Assert.Equal(SkillCategory.Technical, page.FindComponent<CategoryFilter>().Instance.Value);
    }

    /// <summary>A large card remains scannable and expands in place, with searched skills visible up front.</summary>
    [Fact]
    public async Task Long_skill_lists_expand_and_collapse_without_navigating()
    {
        var technical = Enumerable.Range(1, 8).Select(i => Sql with { DisplayName = $"Skill {i}" });
        var member = Member("River", [.. technical, Payroll]);
        var page = Show(member);
        Assert.Equal(4, page.FindComponents<SkillChip>().Count);
        var toggle = page.Find(".member-card button[aria-expanded]");
        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));
        toggle.Click();
        Assert.Equal("true", toggle.GetAttribute("aria-expanded"));
        Assert.Equal(9, page.FindComponents<SkillChip>().Count);
        toggle.Click();
        Assert.Equal(4, page.FindComponents<SkillChip>().Count);

        await page.InvokeAsync(() => page.FindComponent<MudSelect<string>>().Instance.ValueChanged.InvokeAsync("Skill 8"));
        Assert.Contains("Skill 8", page.FindComponents<SkillChip>()[0].Markup);
        Assert.Contains("Payroll", page.FindComponents<SkillChip>()[^1].Markup);
        Assert.NotNull(page.Find($"a[href='/member/{member.Id}']"));
    }

    /// <summary>The real input debounces consecutive edits and the latest query controls the cards.</summary>
    [Fact]
    public void Search_filters_by_partial_name_or_skill_and_can_be_cleared()
    {
        var page = Show(Member("River", Sql), Member("Taylor", Payroll));
        var field = page.FindComponent<MudTextField<string>>();
        Assert.Equal(300, field.Instance.DebounceInterval);
        field.Find("input").Input("Ta");
        field.Find("input").Input(" RiV ");

        page.WaitForAssertion(() => Assert.Contains("River", Assert.Single(page.FindComponents<MemberCard>()).Markup), TimeSpan.FromSeconds(3));
        _reader.Verify(reader => reader.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()), Times.Exactly(2));

        field.Find("input").Input("paYr");
        page.WaitForAssertion(() => Assert.Contains("Taylor", Assert.Single(page.FindComponents<MemberCard>()).Markup), TimeSpan.FromSeconds(3));

        field.Find("input").Input("nobody");
        page.WaitForAssertion(() => Assert.Contains("No members match your search", page.Markup), TimeSpan.FromSeconds(3));
        Assert.Empty(page.FindComponents<MemberCard>());
        Assert.DoesNotContain("Add the first team member", page.Markup);
        page.FindAll("button").Single(b => b.TextContent.Contains("Clear filters")).Click();
        Assert.Equal(2, page.FindComponents<MemberCard>().Count);
        Assert.Equal("", field.Find("input").GetAttribute("value") ?? "");
    }

    /// <summary>The category control limits people and chips, and combines with an exact skill.</summary>
    [Fact]
    public async Task Category_and_skill_filters_combine_and_reset()
    {
        var page = Show(Member("Robin", Sql, Payroll), Member("Sam", Sql), Member("No skills"));
        var category = page.FindComponent<CategoryFilter>();
        category.FindAll(".mud-chip").Single(c => c.TextContent.Contains("Technical")).Click();
        Assert.Equal(2, page.FindComponents<MemberCard>().Count);
        Assert.All(page.FindComponents<SkillChip>(), chip => Assert.Contains("SQL", chip.Markup));

        var skills = page.FindComponent<MudSelect<string>>();
        await page.InvokeAsync(() => skills.Instance.ValueChanged.InvokeAsync("Payroll"));
        Assert.Contains("No members match your search", page.Markup);
        Assert.Empty(page.FindComponents<MemberCard>());
        category.FindAll(".mud-chip").Single(c => c.TextContent.Contains("Domain Knowledge")).Click();
        Assert.Contains("Robin", Assert.Single(page.FindComponents<MemberCard>()).Markup);
        Assert.Contains("Payroll", Assert.Single(page.FindComponents<SkillChip>()).Markup);
        page.FindAll("button").Single(b => b.TextContent.Contains("Clear filters")).Click();
        Assert.Equal(3, page.FindComponents<MemberCard>().Count);
    }

    /// <summary>A catalog name can match the skill filter's reset label without hiding either choice.</summary>
    [Theory]
    [InlineData("All skills")]
    [InlineData("ALL SKILLS")]
    public async Task A_skill_named_all_skills_can_be_selected_and_cleared(string displayName)
    {
        var page = Show(Member("Robin", Sql with { DisplayName = displayName }), Member("Sam", Payroll));
        var skills = page.FindComponent<MudSelect<string>>();
        await page.InvokeAsync(skills.Instance.OpenMenu);
        var options = _popovers.FindAll("[role=option]");
        Assert.Equal(["All skills (no filter)", displayName, "Payroll"], options.Select(option => option.TextContent.Trim()));

        options[1].Click();
        Assert.Contains("Robin", Assert.Single(page.FindComponents<MemberCard>()).Markup);
        Assert.Contains(displayName, skills.Find("[role=combobox]").TextContent);

        await page.InvokeAsync(skills.Instance.OpenMenu);
        _popovers.FindAll("[role=option]")[0].Click();
        Assert.Equal(2, page.FindComponents<MemberCard>().Count);
        Assert.DoesNotContain("Clear filters", page.Markup);
    }

    /// <summary>Show a useful first step before any active profiles exist.</summary>
    [Fact]
    public void Empty_directory_guides_the_first_addition()
    {
        var page = Show();
        Assert.Contains("Add the first team member", page.Markup);
        Assert.NotNull(page.Find("a[href='/member/new']"));
        Assert.DoesNotContain("No members match", page.Markup);
        Assert.Empty(page.FindComponents<MemberCard>());
    }

    /// <summary>Loading and retry preserve filters, avoid raw exceptions and recover without a page reload.</summary>
    [Fact]
    public async Task Failed_filter_load_preserves_input_and_retries()
    {
        var initial = new TaskCompletionSource<TeamMember[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        TeamMember[] people = [Member("Sam", Sql), Member("Taylor", Payroll)];
        var reads = 0;
        _reader.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
            .Returns(async (DirectoryQuery query, CancellationToken _) => ++reads switch
            {
                1 => Execute(query, await initial.Task),
                2 => throw new InvalidOperationException("private database error"),
                _ => Execute(query, people)
            });
        var page = Render<TeamDirectory>();
        Assert.Contains("Loading", page.Markup);
        Assert.DoesNotContain("Add the first team member", page.Markup);
        initial.SetResult(people);
        page.WaitForAssertion(() => Assert.Equal(2, page.FindComponents<MemberCard>().Count));

        var category = page.FindComponent<CategoryFilter>();
        await page.InvokeAsync(() => category.Instance.ValueChanged.InvokeAsync(SkillCategory.Technical));
        Assert.DoesNotContain("private database error", page.Markup);
        var alert = page.Find("[role=alert]");
        Assert.Contains("Retry", alert.TextContent);
        page.Find("[role=alert] button").Click();
        Assert.Contains("Sam", Assert.Single(page.FindComponents<MemberCard>()).Markup);
        Assert.Empty(page.FindAll("[role=alert]"));
    }

    /// <summary>A slow previous result must never overwrite a newer category selection.</summary>
    [Fact]
    public async Task Stale_load_cannot_replace_the_newer_result()
    {
        var slow = new TaskCompletionSource<TeamMember[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        TeamMember[] members = [Member("Sam", Sql), Member("Taylor", Payroll)];
        _reader.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
            .Returns(async (DirectoryQuery query, CancellationToken _) =>
                Execute(query, query.Category == SkillCategory.Technical ? await slow.Task : members));
        var page = Render<TeamDirectory>();
        var category = page.FindComponent<CategoryFilter>();
        var earlier = page.InvokeAsync(() => category.Instance.ValueChanged.InvokeAsync(SkillCategory.Technical));
        page.WaitForAssertion(() => _reader.Verify(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()), Times.Exactly(2)));
        await page.InvokeAsync(() => category.Instance.ValueChanged.InvokeAsync(SkillCategory.DomainKnowledge));
        slow.SetResult(members);
        await earlier;

        Assert.Contains("Taylor", Assert.Single(page.FindComponents<MemberCard>()).Markup);
        Assert.Empty(page.FindAll("[role=alert]"));
    }

    /// <summary>Leaving the directory cancels the outstanding operation, including the first load.</summary>
    [Fact]
    public async Task Leaving_the_directory_cancels_a_pending_read()
    {
        CancellationToken received = default;
        var pending = new TaskCompletionSource<DirectoryResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _reader.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
            .Returns((DirectoryQuery _, CancellationToken token) =>
            {
                received = token;
                return pending.Task;
            });
        var page = Render<TeamDirectory>();
        Assert.Contains("Loading", page.Markup);
        Assert.False(received.IsCancellationRequested);

        await DisposeComponentsAsync();
        pending.SetCanceled(received);
        Assert.True(received.IsCancellationRequested);
    }

    /// <summary>Page changes reveal later profiles. New filters always restart on the first page.</summary>
    [Fact]
    public async Task Large_directories_page_without_losing_matches()
    {
        var members = Enumerable.Range(1, 25).Select(n => Member($"Person {n:D2}", n == 25 ? Payroll : Sql)).ToArray();
        var page = Show(members);
        var pagination = page.FindComponent<MudPagination>();
        Assert.Equal(12, page.FindComponents<MemberCard>().Count);
        await page.InvokeAsync(() => pagination.Instance.SelectedChanged.InvokeAsync(3));
        Assert.Contains("Page 3 of 3", page.Find("[role=status][tabindex='-1']").TextContent);
        Assert.Contains("Person 25", Assert.Single(page.FindComponents<MemberCard>()).Markup);
        var category = page.FindComponent<CategoryFilter>();
        await page.InvokeAsync(() => category.Instance.ValueChanged.InvokeAsync(SkillCategory.Technical));
        Assert.Contains("Person 01", page.FindComponents<MemberCard>()[0].Markup);
        Assert.Contains("Person 12", page.FindComponents<MemberCard>()[^1].Markup);
    }

    private IRenderedComponent<TeamDirectory> Show(params TeamMember[] members)
    {
        _reader.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DirectoryQuery query, CancellationToken _) => Execute(query, members));
        return Render<TeamDirectory>();
    }
}
