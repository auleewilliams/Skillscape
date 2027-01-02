using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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
    private const string SearchInput = "input[aria-label='Search directory']";
    private readonly Mock<ITeamDirectoryReader> _reader = new(MockBehavior.Strict);
    private readonly IRenderedComponent<MudPopoverProvider> _popovers;
    private readonly LogRecorder _log;

    /// <summary>Use real MudBlazor controls and the real application service.</summary>
    public TeamDirectoryTests()
    {
        Services.AddMudServices();
        Services.AddSingleton<DirectoryUpdates>();
        Services.AddScoped<DirectoryState>();
        Services.AddScoped<TeamMemberService>();
        Services.AddScoped<SkillService>();
        Services.AddSingleton(_reader.Object);
        Services.AddSingleton(Mock.Of<ISkillCatalog>(MockBehavior.Strict));
        Services.AddSingleton(Mock.Of<IMemberProfileStore>(MockBehavior.Strict));
        _log = LogRecorder.Register(Services);
        JSInterop.Mode = JSRuntimeMode.Loose;
        SetRendererInfo(new RendererInfo("Server", true));
        _popovers = Render<MudPopoverProvider>();
    }

    // The popover provider uses asynchronously disposable services.
    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;
    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    /// <summary>Duplicate names have individual links, separate from the grouped skill actions.</summary>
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
        await page.Find(SearchInput).InputAsync("Member");
        await page.FindComponent<CategoryFilter>().FindAll("button").Single(c => c.TextContent == "Technical").ClickAsync(new());
        Assert.Equal(SkillCategory.Technical, page.FindComponent<CategoryFilter>().Instance.Value);
        await page.InvokeAsync(() => page.FindComponent<MudSelect<string>>().Instance.ValueChanged.InvokeAsync("SQL"));
        await SelectLevelAsync(page, "Expert");
        var pagination = page.FindComponent<MudPagination>();
        await page.InvokeAsync(() => pagination.Instance.SelectedChanged.InvokeAsync(2));
        Assert.Equal("Member 13", Assert.Single(page.FindAll(".member-card h2")).TextContent);
        Assert.Equal("SQL", Assert.Single(page.FindComponents<SkillChip>()).Instance.Skill.DisplayName);

        var profile = page.Find("main .member-card a").GetAttribute("href");
        await page.InvokeAsync(() => navigation.NavigateTo(profile!));
        page.WaitForAssertion(() => Assert.Equal(2, page.FindComponents<SkillChip>().Count));
        Assert.Empty(page.FindComponents<MemberCard>());
        Assert.Empty(page.FindComponents<TeamDirectory>());

        var back = page.Find("main a[href='/']").GetAttribute("href");
        await page.InvokeAsync(() => navigation.NavigateTo(back!));
        page.WaitForAssertion(() => Assert.Equal("Member 13", Assert.Single(page.FindAll(".member-card h2")).TextContent));
        Assert.Contains("SQL", Assert.Single(page.FindComponents<SkillChip>()).Markup);
        Assert.Equal("Member", page.Find(SearchInput).GetAttribute("value"));
        Assert.Equal("SQL", page.FindComponent<MudSelect<string>>().Find("input").GetAttribute("value"));
        Assert.Equal(SkillCategory.Technical, page.FindComponent<CategoryFilter>().Instance.Value);
        Assert.Contains("Expert", page.Find(".level-filter [aria-pressed=true]").TextContent);
    }

    /// <summary>Jump from a filtered card to all active holders, including people outside the previous search.</summary>
    [Fact]
    public async Task Card_skill_starts_a_fresh_ranked_search_and_focuses_the_first_page()
    {
        var state = Services.GetRequiredService<DirectoryState>();
        state.Search = "Member";
        state.Category = SkillCategory.Technical;
        state.Skill = "C#";
        state.Level = Proficiency.Expert;
        state.Page = 2;
        var members = Enumerable.Range(1, 13).Select(n => Member($"Member {n:D2}",
            Sql with { DisplayName = "C#" }, Sql with { Proficiency = Proficiency.Beginner })).ToArray();
        var page = Show(members);
        Assert.Equal("Member 13", Assert.Single(page.FindAll(".member-card h2")).TextContent);
        Assert.Empty(page.FindAll(".member-identity button"));

        var read = new TaskCompletionSource<TeamMember[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _reader.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
            .Returns(async (DirectoryQuery query, CancellationToken _) => Execute(query, await read.Task));
        var click = page.Find("button.skill-chip[title='Find everyone with SQL']").ClickAsync(new());
        page.WaitForAssertion(() => Assert.Contains("Loading", page.Find("[role=status]").TextContent));
        read.SetResult([.. members, Member("Zoe", Sql, Payroll), Member("Other", Sql with { DisplayName = "SQLite" }),
            Archived("Former", Sql)]);
        await click;

        Assert.Equal("Zoe", page.Find(".member-card h2").TextContent);
        Assert.Contains("14 members with SQL", page.Find(".directory-count").TextContent);
        Assert.Contains("All levels", page.Find(".level-filter [aria-pressed=true]").TextContent);
        Assert.Contains("Page 1 of 2", page.Find(".directory-count").TextContent);
        Assert.Equal("Expert", page.Find(".skill-match .skill-level").TextContent.Trim());
        Assert.Equal("", page.Find(SearchInput).GetAttribute("value") ?? "");
        Assert.Null(page.FindComponent<CategoryFilter>().Instance.Value);
        Assert.Equal("SQL", page.FindComponent<MudSelect<string>>().Find("input").GetAttribute("value"));
        Assert.NotNull(page.Find("button.skill-chip[title='Find everyone with Payroll']"));
        JSInterop.VerifyFocusAsyncInvoke().Arguments[0].ShouldBeElementReferenceTo(page.Find(".directory-count"));
    }

    /// <summary>If the selected skill disappears or the read fails, focus follows the card that was removed.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Card_skill_focuses_the_empty_or_error_message_when_results_are_unavailable(bool fails)
    {
        var holder = Member("Casey", Sql);
        var page = Show(holder);
        holder.Archive();
        if (fails)
        {
            _reader.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException());
        }

        await page.Find("button.skill-chip").ClickAsync(new());

        Assert.Empty(page.FindComponents<MemberCard>());
        var notice = page.Find(fails ? "[role=alert] [tabindex='-1']" : ".directory-empty h2");
        Assert.Contains(fails ? "try again" : "SQL", notice.TextContent);
        JSInterop.VerifyFocusAsyncInvoke().Arguments[0].ShouldBeElementReferenceTo(notice);
    }

    /// <summary>A skill found only on the full profile starts a new search instead of restoring old filters.</summary>
    [Fact]
    public async Task Profile_skill_opens_the_directory_for_everyone_with_that_skill()
    {
        var member = Member("Casey", Sql, Payroll);
        var expert = Member("Zoe", Payroll with { Proficiency = Proficiency.Expert });
        var state = Services.GetRequiredService<DirectoryState>();
        state.Search = "Casey";
        state.Category = SkillCategory.Technical;
        state.Skill = "SQL";
        state.Level = Proficiency.Expert;
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo($"/member/{member.Id}");
        Mock.Get(Services.GetRequiredService<IMemberProfileStore>())
            .Setup(p => p.FindAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(member);
        _reader.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DirectoryQuery query, CancellationToken _) => Execute(query,
                member, expert, Archived("Former", Payroll), Member("Payroll", Sql)));
        var page = Render<Routes>();

        var shortcut = page.WaitForElement("button.skill-chip[title='Find everyone with Payroll']");
        await shortcut.ClickAsync(new());

        page.WaitForAssertion(() => Assert.Equal(["Zoe", "Casey"],
            page.FindAll(".member-card h2").Select(heading => heading.TextContent)));
        Assert.Equal(navigation.BaseUri, navigation.Uri);
        Assert.Contains("2 members with Payroll", page.Find(".directory-count").TextContent);
        Assert.Equal("Payroll", page.FindComponent<MudSelect<string>>().Find("input").GetAttribute("value"));
        Assert.Equal("", page.Find(SearchInput).GetAttribute("value") ?? "");
        Assert.Null(page.FindComponent<CategoryFilter>().Instance.Value);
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
    public async Task Search_filters_by_partial_name_or_skill_and_can_be_cleared()
    {
        var page = Show(Member("River", Sql), Member("Taylor", Payroll));
        var field = page.FindComponent<MudAutocomplete<string>>();
        Assert.Equal(300, field.Instance.DebounceInterval);
        await page.InvokeAsync(() =>
        {
            field.Find("input").Input("Ta");
            field.Find("input").Input(" RiV ");
        });

        page.WaitForAssertion(() => Assert.Equal("River", Assert.Single(page.FindAll(".member-card h2")).TextContent), TimeSpan.FromSeconds(3));
        _reader.Verify(reader => reader.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()), Times.Exactly(2));

        await page.InvokeAsync(() => field.Find("input").Input("paYr"));
        page.WaitForAssertion(() => Assert.Equal("Taylor", Assert.Single(page.FindAll(".member-card h2")).TextContent), TimeSpan.FromSeconds(3));

        await page.InvokeAsync(() => field.Find("input").Input("nobody"));
        page.WaitForAssertion(() => Assert.Contains("No members match your search", page.Markup), TimeSpan.FromSeconds(3));
        Assert.Empty(page.FindComponents<MemberCard>());
        Assert.DoesNotContain("Add the first team member", page.Markup);
        await ClearFiltersAsync(page);
        Assert.Equal(2, page.FindComponents<MemberCard>().Count);
        Assert.Equal("", field.Find("input").GetAttribute("value") ?? "");
    }

    /// <summary>Searchable fields remain visible on narrow displays and while typing.</summary>
    [Fact]
    public void Search_has_a_persistent_description_of_what_matches()
    {
        var page = Show(Member("River", Sql));
        var input = page.FindComponent<MudAutocomplete<string>>().Find("input");
        Assert.Equal("Search directory", input.GetAttribute("aria-label"));
        Assert.Equal("Search directory", input.GetAttribute("placeholder"));
        Assert.False(input.HasAttribute("disabled"));
        var hint = page.Find($"#{input.GetAttribute("aria-describedby")}");
        Assert.Contains("name, role, department, skill or application", hint.TextContent);
    }

    /// <summary>Make the reason for each match visible, including literal punctuation in user-entered text.</summary>
    [Theory]
    [InlineData("  rIv  ", "h2", "Riv")]
    [InlineData("alyST", ".member-details", "alyst")]
    [InlineData("Fina", ".member-details", "Fina")]
    [InlineData("C++", ".skill-label", "C++")]
    [InlineData("eRp", ".skill-application", "ERP")]
    public async Task Directory_search_highlights_the_matching_field_and_clears_it(string search, string field, string match)
    {
        var page = Show(Member("River", "Analyst", "Finance", Sql with { DisplayName = "C++" }, Payroll),
            Member("Other"), Archived("Hidden", Payroll));
        await page.Find(SearchInput).InputAsync(search);

        page.WaitForAssertion(() => Assert.Single(page.FindComponents<MemberCard>()), TimeSpan.FromSeconds(3));
        Assert.Equal(match, page.Find($".member-card {field} mark").TextContent);
        Assert.Equal(search, page.Find(SearchInput).GetAttribute("value"));
        await ClearFiltersAsync(page);
        Assert.Empty(page.FindAll("mark"));
        Assert.Equal("", page.Find(SearchInput).GetAttribute("value") ?? "");
        Assert.Equal(["Other", "River"], page.FindAll(".member-card h2").Select(heading => heading.TextContent));
    }

    /// <summary>Only highlight text. Never interpret a member's details or application as markup.</summary>
    [Fact]
    public void Directory_search_keeps_matching_content_as_plain_text()
    {
        var page = Show(Member("River", "<b>Analyst</b>", null, Payroll with { BusinessApplication = "<b>CRM</b>" }));
        page.FindComponent<MudAutocomplete<string>>().Find("input").Input("<b>");

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".member-card mark").Count), TimeSpan.FromSeconds(3));
        Assert.Empty(page.FindAll(".member-card b"));
        Assert.Contains("<b>Analyst</b>", page.Find(".member-details").TextContent);
        Assert.Contains("<b>CRM</b>", page.Find(".skill-application").TextContent);
    }

    /// <summary>Choosing a suggestion switches from partial matches to holders of that exact skill.</summary>
    [Fact]
    public async Task Selecting_a_skill_suggestion_shows_only_its_holders_and_highlights_their_ranked_levels()
    {
        var sqlite = Sql with { DisplayName = "SQLite" };
        var beginner = Member("Alex", sqlite, Sql with { Proficiency = Proficiency.Beginner });
        var expert = Member("Zoë", Sql, Payroll);
        var intermediate = Member("Casey", Sql with { Proficiency = Proficiency.Intermediate });
        var page = Show(beginner, expert, intermediate, Member("SQL trainer"), Member("Robin", sqlite),
            Archived("Former", Sql, Sql with { DisplayName = "SQL Server" }));
        var input = page.Find(SearchInput);

        input.Input(" sqL ");
        page.WaitForAssertion(() => Assert.Contains("SQL trainer", page.FindAll(".member-card h2")[^1].TextContent),
            TimeSpan.FromSeconds(3));
        Assert.Equal(5, page.FindComponents<MemberCard>().Count);
        _popovers.WaitForAssertion(() => Assert.Equal(["SQL", "SQLite"],
            _popovers.FindAll("[role=option]").Select(option => option.TextContent.Trim())), TimeSpan.FromSeconds(3));
        _popovers.FindAll("[role=option]")[0].Click();

        page.WaitForAssertion(() => Assert.Equal(["Zoë", "Casey", "Alex"],
            page.FindAll(".member-card h2").Select(heading => heading.TextContent)));
        Assert.Equal(["Expert", "Intermediate", "Beginner"],
            page.FindAll(".skill-match .skill-level").Select(label => label.TextContent.Trim()));
        Assert.Contains("SQL", page.Find(".directory-count").TextContent);
        Assert.Contains("Expert first", page.Find(".directory-count").TextContent);
        Assert.Equal("SQL", page.FindComponent<MudSelect<string>>().Find("input").GetAttribute("value"));
        Assert.Equal("", input.GetAttribute("value") ?? "");
        Assert.NotNull(page.Find($"a[href='/member/{expert.Id}']"));

        input.Input("cas");
        page.WaitForAssertion(() => Assert.Equal("Casey", Assert.Single(page.FindAll(".member-card h2")).TextContent),
            TimeSpan.FromSeconds(3));
        await ClearFiltersAsync(page);
        Assert.Equal(5, page.FindComponents<MemberCard>().Count);
        Assert.Empty(page.FindAll(".skill-match"));
        Assert.DoesNotContain("Expert first", page.Markup);
    }

    /// <summary>Counts include later pages and the chosen level belongs only to the selected skill.</summary>
    [Fact]
    public async Task Level_filter_counts_all_pages_and_can_be_changed_without_losing_the_skill()
    {
        var beginners = Enumerable.Range(1, 13).Select(n => Member($"Member {n:D2}", Sql with { Proficiency = Proficiency.Beginner }));
        var page = Show([.. beginners, Member("Expert holder", Sql, Payroll), Member("Other", Payroll), Archived("Hidden", Sql)]);
        Assert.Empty(page.FindAll(".level-filter"));
        await page.InvokeAsync(() => page.FindComponent<MudSelect<string>>().Instance.ValueChanged.InvokeAsync("SQL"));
        Assert.NotNull(page.Find("[role=group][aria-label='Proficiency in SQL']"));
        Assert.Equal(["14", "1", "0", "13"], page.FindAll(".level-count").Select(element => element.TextContent));
        Assert.Contains("Intermediate", page.Find(".level-filter [aria-disabled=true]").TextContent);
        Assert.Contains("All levels", page.Find(".level-filter [aria-pressed=true]").TextContent);
        await page.InvokeAsync(() => page.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));
        Assert.Contains("Page 2 of 2", page.Find(".directory-count").TextContent);

        await SelectLevelAsync(page, "Expert");

        Assert.Equal("Expert holder", Assert.Single(page.FindAll(".member-card h2")).TextContent);
        Assert.Contains("Expert", page.Find(".level-filter [aria-pressed=true]").TextContent);
        Assert.Contains("1 member with SQL", page.Find(".directory-count").TextContent);
        Assert.Contains("Expert", page.Find(".directory-count").TextContent);
        Assert.Equal(["14", "1", "0", "13"], page.FindAll(".level-count").Select(element => element.TextContent));
        Assert.Empty(page.FindComponents<MudPagination>());

        await SelectLevelAsync(page, "Beginner");
        Assert.Contains("Page 1 of 2", page.Find(".directory-count").TextContent);
        Assert.DoesNotContain("Expert first", page.Find(".directory-count").TextContent);
        Assert.All(page.FindAll(".skill-match .skill-level"), badge => Assert.Equal("Beginner", badge.TextContent.Trim()));
        await page.InvokeAsync(() => page.FindComponent<MudSelect<string>>().Instance.ValueChanged.InvokeAsync("Payroll"));
        Assert.Contains("All levels", page.Find(".level-filter [aria-pressed=true]").TextContent);
        Assert.Equal(["2", "0", "2", "0"], page.FindAll(".level-count").Select(element => element.TextContent));
        await ClearFiltersAsync(page);
        Assert.Empty(page.FindAll(".level-filter"));
        Assert.Contains("15 members", page.Find(".directory-count").TextContent);
    }

    /// <summary>Keep a now-empty selection visible and easy to remove after another viewer edits a member.</summary>
    [Fact]
    public async Task Level_filter_reflects_text_and_live_edits_and_recovers_when_a_level_becomes_empty()
    {
        var member = Member("Alex", "Lead", "Finance", Sql);
        var page = Show(member, Member("Blair", "Analyst", "Finance", Sql with { Proficiency = Proficiency.Beginner }),
            Member("Other", Sql));
        await page.Find("button.skill-chip").ClickAsync(new());
        await SelectLevelAsync(page, "Expert");
        page.Find(SearchInput).Input("finance");
        page.WaitForAssertion(() => Assert.Equal(["2", "1", "0", "1"],
            page.FindAll(".level-count").Select(element => element.TextContent)), TimeSpan.FromSeconds(3));
        Assert.Equal("Alex", Assert.Single(page.FindAll(".member-card h2")).TextContent);

        member.Skills.Single().UpdateProficiency(Proficiency.Intermediate);
        await page.InvokeAsync(() => Services.GetRequiredService<DirectoryUpdates>().NotifySaved(member.Id));

        page.WaitForAssertion(() => Assert.Contains("Expert", page.Find(".directory-empty").TextContent));
        Assert.Contains("SQL", page.Find(".directory-empty").TextContent);
        Assert.Contains("Expert", page.Find(".level-filter [aria-pressed=true]").TextContent);
        Assert.Equal(["2", "0", "1", "1"], page.FindAll(".level-count").Select(element => element.TextContent));
        await SelectLevelAsync(page, "All levels");
        Assert.Equal(["Alex", "Blair"], page.FindAll(".member-card h2").Select(heading => heading.TextContent));
        Assert.Equal("finance", page.Find(SearchInput).GetAttribute("value"));
        Assert.Equal("SQL", page.FindComponent<MudSelect<string>>().Find("input").GetAttribute("value"));
    }

    /// <summary>Removing only the level cannot recover results when all counts are zero.</summary>
    [Fact]
    public async Task Empty_category_with_a_level_offers_to_clear_the_filters()
    {
        var page = Show(Member("Alex", Sql), Member("Blair", Payroll));
        await page.Find("button.skill-chip").ClickAsync(new());
        await SelectLevelAsync(page, "Expert");
        await page.FindAll(".category-filter button").Single(b => b.TextContent.Contains("Domain")).ClickAsync(new());

        Assert.Equal(["0", "0", "0", "0"], page.FindAll(".level-count").Select(element => element.TextContent));
        Assert.Contains("clear your filters", page.Find(".directory-empty").TextContent);
        Assert.DoesNotContain("All levels", page.Find(".directory-empty").TextContent);
        await ClearFiltersAsync(page);
        Assert.Empty(page.FindAll(".level-filter"));
        Assert.Equal(2, page.FindComponents<MemberCard>().Count);
    }

    /// <summary>A selected skill can lose its last assignment while the viewer is on the directory.</summary>
    [Fact]
    public async Task Exact_search_stays_visible_and_recoverable_when_no_one_has_the_skill_anymore()
    {
        var member = Member("River", Payroll);
        var page = Show(member, Member("Taylor", Sql));
        page.Find(SearchInput).Input("pay");
        _popovers.WaitForAssertion(() => Assert.Contains("Payroll", _popovers.Markup), TimeSpan.FromSeconds(3));
        _popovers.Find("[role=option]").Click();
        page.WaitForAssertion(() => Assert.Contains("Payroll", page.Find(".directory-count").TextContent));
        Assert.Contains("Example ERP", page.Find(".skill-match").TextContent);

        member.Archive();
        await page.InvokeAsync(() => Services.GetRequiredService<DirectoryUpdates>().NotifySaved(member.Id));

        page.WaitForAssertion(() => Assert.Contains("No members match your search", page.Find(".directory-empty").TextContent));
        Assert.Contains("Payroll", page.Find(".directory-empty").TextContent);
        Assert.Empty(page.FindComponents<MemberCard>());
        Assert.DoesNotContain("Add the first team member", page.Markup);
        await ClearFiltersAsync(page);
        Assert.Equal("Taylor", Assert.Single(page.FindAll(".member-card h2")).TextContent);
    }

    /// <summary>The search field's own clear button removes only the free text, keeping the exact skill.</summary>
    [Fact]
    public async Task Clearing_the_search_input_restores_all_holders_of_the_selected_skill()
    {
        var page = Show(Member("River", Sql), Member("Sam", Sql), Member("Other", Payroll));
        await page.InvokeAsync(() => page.FindComponent<MudSelect<string>>().Instance.ValueChanged.InvokeAsync("SQL"));
        var search = page.FindComponent<MudAutocomplete<string>>();
        search.Find("input").Input("riv");
        page.WaitForAssertion(() => Assert.Equal("River", Assert.Single(page.FindAll(".member-card h2")).TextContent),
            TimeSpan.FromSeconds(3));

        search.Find("button[aria-label='Clear']").Click();

        page.WaitForAssertion(() => Assert.Equal(["River", "Sam"],
            page.FindAll(".member-card h2").Select(heading => heading.TextContent)));
        Assert.Contains("SQL", page.Find(".directory-count").TextContent);
    }

    /// <summary>Moving to the next control during the debounce must not leave stale cards under new text.</summary>
    [Fact]
    public void Leaving_the_search_box_immediately_still_applies_the_typed_name()
    {
        var page = Show(Member("River", Sql), Member("Sam", Payroll));
        var search = page.Find(SearchInput);
        search.Input("sam");
        search.Blur();

        page.WaitForAssertion(() => Assert.Equal("Sam", Assert.Single(page.FindAll(".member-card h2")).TextContent),
            TimeSpan.FromSeconds(3));
        Assert.Equal("sam", search.GetAttribute("value"));
    }

    /// <summary>Clear filters also discards a draft that has not reached the directory reader.</summary>
    [Fact]
    public async Task Clearing_filters_cancels_unfinished_typing()
    {
        var page = Show(Member("River", Sql), Member("Sam", Payroll));
        await page.FindComponent<CategoryFilter>().FindAll("button").Single(c => c.TextContent == "Technical").ClickAsync(new());
        var search = page.Find(SearchInput);
        search.Input("Sam");
        await ClearFiltersAsync(page);

        Assert.Equal("", search.GetAttribute("value") ?? "");
        Assert.Equal(2, page.FindComponents<MemberCard>().Count);
        Assert.Empty(page.FindAll(".clear-filters"));
    }

    /// <summary>The category control limits people and chips, and combines with an exact skill.</summary>
    [Fact]
    public async Task Category_and_skill_filters_combine_and_reset()
    {
        var page = Show(Member("Robin", Sql, Payroll), Member("Sam", Sql), Member("No skills"));
        var category = page.FindComponent<CategoryFilter>();
        await category.FindAll(".mud-chip").Single(c => c.TextContent.Contains("Technical")).ClickAsync(new());
        Assert.Equal(2, page.FindComponents<MemberCard>().Count);
        Assert.All(page.FindComponents<SkillChip>(), chip => Assert.Contains("SQL", chip.Markup));

        var skills = page.FindComponent<MudSelect<string>>();
        await page.InvokeAsync(() => skills.Instance.ValueChanged.InvokeAsync("Payroll"));
        Assert.Contains("No members match your search", page.Markup);
        Assert.Empty(page.FindComponents<MemberCard>());
        await category.FindAll(".mud-chip").Single(c => c.TextContent.Contains("Domain Knowledge")).ClickAsync(new());
        Assert.Contains("Robin", Assert.Single(page.FindComponents<MemberCard>()).Markup);
        Assert.Contains("Payroll", Assert.Single(page.FindComponents<SkillChip>()).Markup);
        await page.FindAll("button").Single(b => b.TextContent.Contains("Clear filters")).ClickAsync(new());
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
    public async Task Empty_directory_guides_the_first_addition()
    {
        var page = Show();
        Assert.Contains("Add the first team member", page.Markup);
        Assert.NotNull(page.Find("a[href='/member/new']"));
        Assert.DoesNotContain("No members match", page.Markup);
        Assert.Empty(page.FindComponents<MemberCard>());

        page.Find(SearchInput).Input("Unknown skill");
        page.WaitForAssertion(() => Assert.Contains("No members match your search", page.Markup), TimeSpan.FromSeconds(3));
        await ClearFiltersAsync(page);
        Assert.Contains("Add the first team member", page.Markup);
    }

    /// <summary>Loading and retry preserve filters, avoid raw exceptions and recover without a page reload.</summary>
    [Fact]
    public async Task Failed_filter_load_preserves_input_and_retries()
    {
        var initial = new TaskCompletionSource<TeamMember[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        TeamMember[] people = [Member("Sam", Sql), Member("Taylor", Payroll)];
        var reads = 0;
        var error = new InvalidOperationException("private database error");
        _reader.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
            .Returns(async (DirectoryQuery query, CancellationToken _) => ++reads switch
            {
                1 => Execute(query, await initial.Task),
                2 => throw error,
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
        var entry = Assert.Single(_log.Entries);
        Assert.Equal((LogLevel.Error, "Could not load the team directory."), (entry.Level, entry.Message));
        Assert.Same(error, entry.Exception);
        page.Find("[role=alert] button").Click();
        Assert.Equal("Sam", Assert.Single(page.FindAll(".member-card h2")).TextContent);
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

        Assert.Equal("Taylor", Assert.Single(page.FindAll(".member-card h2")).TextContent);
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

    private static Task ClearFiltersAsync(IRenderedComponent<IComponent> page)
        => page.Find(".clear-filters").ClickAsync(new());

    private static Task SelectLevelAsync(IRenderedComponent<IComponent> page, string level)
        => page.FindAll(".level-filter button").Single(button => button.TextContent.Contains(level)).ClickAsync(new());

    private IRenderedComponent<TeamDirectory> Show(params TeamMember[] members)
    {
        _reader.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DirectoryQuery query, CancellationToken _) => Execute(query, members));
        return Render<TeamDirectory>();
    }
}
