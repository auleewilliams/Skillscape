using Moq;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Models;
using Skillscape.Core.Services;
using static Skillscape.Tests.DirectorySamples;

namespace Skillscape.Core.Tests.Services;

/// <summary>Checks directory rules independently of SQLite and Blazor.</summary>
public sealed class TeamMemberServiceTests
{
    private static readonly DirectorySkill Sql = new("sql", "SQL", SkillCategory.Technical, Proficiency.Beginner);
    private static readonly DirectorySkill Payroll = new("payroll", "Payroll", SkillCategory.DomainKnowledge, Proficiency.Expert, "Sample ERP");

    /// <summary>Include active people with no skills and preserve distinct profiles with the same name.</summary>
    [Fact]
    public async Task GetActiveMembersAsync_orders_by_name_and_excludes_archives()
    {
        var first = Member("alex", "Analyst", "Finance", Sql);
        var second = Member("alex", "Engineer", "Delivery");
        var last = Member("Zoe", Payroll);
        var service = Create(last, second, Archived("A"), first);

        var members = await service.GetActiveMembersAsync();

        Assert.Equal([first.Id, second.Id, last.Id], members.Select(member => member.Id));
        Assert.Equal(("Analyst", "Finance"), (members[0].Role, members[0].Department));
        Assert.Equal(("Engineer", "Delivery"), (members[1].Role, members[1].Department));
        Assert.Empty(members[1].Skills);
    }

    /// <summary>Name search uses literal case-insensitive substrings, including non-ASCII initials.</summary>
    [Theory]
    [InlineData("  ÉLo  ", 1)]
    [InlineData("100%", 1)]
    [InlineData("_", 0)]
    [InlineData("SQL", 0)]
    [InlineData("  ", 2)]
    [InlineData(null, 2)]
    public async Task SearchByNameAsync_matches_only_active_names(string? text, int count)
    {
        var archived = Archived("Héloïse 100%");
        var service = Create(Member("Chloé"), Member("Héloïse 100%", Sql), archived);

        var matches = await service.SearchByNameAsync(text);

        Assert.Equal(count, matches.Count);
        Assert.DoesNotContain(matches, member => member.Id == archived.Id);
        if (count == 1)
        {
            Assert.Equal("Héloïse 100%", matches[0].Name);
        }
    }

    /// <summary>Only matched categories appear on the cards. Filtering must not change later reads.</summary>
    [Theory]
    [InlineData(SkillCategory.Technical, "SQL")]
    [InlineData(SkillCategory.DomainKnowledge, "Payroll")]
    public async Task FilterByCategoryAsync_limits_both_members_and_skills(SkillCategory category, string displayName)
    {
        var mixed = Member("Mixed", Sql, Payroll);
        var service = Create(mixed, Member("Only other", category == SkillCategory.Technical ? Payroll : Sql),
            Member("None"), Archived("Archived", Sql, Payroll));

        var result = Assert.Single(await service.FilterByCategoryAsync(category));

        Assert.Equal(mixed.Id, result.Id);
        Assert.Equal(displayName, Assert.Single(result.Skills).DisplayName);
        Assert.Equal(2, (await service.GetActiveMembersAsync()).Single(m => m.Id == mixed.Id).Skills.Count);
    }

    /// <summary>Both partial and exact skill searches show the most proficient members first.</summary>
    [Theory]
    [InlineData(" sQ ", null)]
    [InlineData(null, " Sql ")]
    [InlineData("sql", "SQL")]
    public async Task BrowseAsync_orders_skill_matches_and_limits_options_to_active_skills(string? search, string? skill)
    {
        var service = Create(Member("A", Sql), Member("Z", Sql with { Proficiency = Proficiency.Expert }),
            Member("B", Sql with { Proficiency = Proficiency.Intermediate }), Member("No skills"),
            Archived("Former", Payroll));

        var result = await service.BrowseAsync(search, skillName: skill);

        Assert.Equal(["Z", "B", "A"], result.Members.Select(member => member.Name));
        Assert.Equal(["SQL"], result.SkillNames);
        Assert.Equal(4, result.ActiveCount);
    }

    /// <summary>Every criterion must be satisfied, including a skill within the selected category.</summary>
    [Fact]
    public async Task BrowseAsync_combines_text_skill_and_category()
    {
        var alex = Member("Alex", Sql, Payroll);
        var service = Create(alex, Member("Blair", Sql), Member("Alexandra", Payroll));

        var result = await service.BrowseAsync("al", SkillCategory.Technical, "SQL");

        var match = Assert.Single(result.Members);
        Assert.Equal(alex.Id, match.Id);
        Assert.Equal(Sql, Assert.Single(match.Skills));
        Assert.Equal(["Payroll", "SQL"], result.SkillNames);
        Assert.Empty((await service.BrowseAsync("payroll", SkillCategory.Technical)).Members);
        Assert.Empty((await service.BrowseAsync("alex", SkillCategory.DomainKnowledge, "SQL")).Members);
        Assert.Empty((await service.BrowseAsync(skillName: "sq")).Members);
    }

    /// <summary>Selected and matching skills stay visible in a compact list, including the highest ranked match.</summary>
    [Fact]
    public async Task BrowseAsync_orders_skills_for_each_card_by_relevance_then_name()
    {
        var service = Create(Member("Alex", Sql, Sql with { DisplayName = "Azure" },
            Sql with { DisplayName = "PostgreSQL", Proficiency = Proficiency.Expert },
            Sql with { DisplayName = "TypeScript" }));

        var result = await service.BrowseAsync("sql", skillName: "TypeScript");

        Assert.Equal(["TypeScript", "PostgreSQL", "SQL", "Azure"],
            Assert.Single(result.Members).Skills.Select(skill => skill.DisplayName));
        var unfiltered = Assert.Single(await service.GetActiveMembersAsync());
        Assert.Equal(["Azure", "PostgreSQL", "SQL", "TypeScript"], unfiltered.Skills.Select(skill => skill.DisplayName));
    }

    /// <summary>An empty directory and an unmatched query have different active counts.</summary>
    [Fact]
    public async Task BrowseAsync_distinguishes_empty_and_filtered_results()
    {
        var empty = await Create(Archived("Gone", Sql)).BrowseAsync();
        var unmatched = await Create(Member("Example")).BrowseAsync("no match");

        Assert.Empty(empty.Members);
        Assert.Empty(empty.SkillNames);
        Assert.Equal(0, empty.ActiveCount);
        Assert.Empty(unmatched.Members);
        Assert.Equal(1, unmatched.ActiveCount);
    }

    /// <summary>Reject invalid filter inputs before attempting a database read.</summary>
    [Fact]
    public async Task Invalid_search_criteria_are_rejected_before_reading()
    {
        var service = new TeamMemberService(Mock.Of<ITeamDirectoryReader>(MockBehavior.Strict));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.FilterByCategoryAsync((SkillCategory)3));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SearchByNameAsync(new string('x', 201)));
        await Assert.ThrowsAsync<ArgumentException>(() => service.BrowseAsync(skillName: new string('x', 201)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.BrowseAsync(page: 0));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.BrowseAsync(pageSize: 0));
    }

    /// <summary>The last page remains reachable when the directory shrinks during browsing.</summary>
    [Fact]
    public async Task BrowseAsync_clamps_the_page_after_filtering_and_ranks_name_only_matches_last()
    {
        var service = Create(Member("A SQL trainer"), Member("Taylor", Sql), Member("Robin", Payroll));

        var result = await service.BrowseAsync("SQL", page: int.MaxValue, pageSize: 1);

        Assert.Equal(2, result.Page);
        Assert.Equal(2, result.MatchCount);
        Assert.Equal("A SQL trainer", Assert.Single(result.Members).Name);
    }

    /// <summary>A linked read-only entry uses identity even when active and archived names collide.</summary>
    [Fact]
    public async Task BrowseAsync_returns_only_the_requested_active_entry()
    {
        var active = Member("Alex", Sql);
        var archived = Archived("Alex", Payroll);
        var service = Create(Member("Alex"), archived, active);

        Assert.Equal(active.Id, Assert.Single((await service.BrowseAsync(memberId: active.Id)).Members).Id);
        Assert.Empty((await service.BrowseAsync(memberId: archived.Id)).Members);
        Assert.Empty((await service.BrowseAsync(memberId: Guid.NewGuid())).Members);
    }

    /// <summary>Replacing a query can cancel work at the persistence boundary.</summary>
    [Fact]
    public async Task BrowseAsync_forwards_cancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var reader = new Mock<ITeamDirectoryReader>(MockBehavior.Strict);
        reader.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), cancellation.Token)).ReturnsAsync(new DirectoryResult([], [], 0, 0, 1));
        await new TeamMemberService(reader.Object).BrowseAsync(cancellationToken: cancellation.Token);
        reader.Verify(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), cancellation.Token), Times.Once);
    }

    private static TeamMemberService Create(params TeamMember[] members)
    {
        var reader = new Mock<ITeamDirectoryReader>();
        reader.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DirectoryQuery query, CancellationToken _) => Execute(query, members));
        return new TeamMemberService(reader.Object);
    }
}
