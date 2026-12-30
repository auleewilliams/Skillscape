using Moq;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Models;
using Skillscape.Core.Services;
using static Skillscape.Tests.DirectorySamples;

namespace Skillscape.Core.Tests.Services;

/// <summary>Catalog behavior independent of the storage provider.</summary>
public sealed class SkillServiceTests
{
    private readonly Mock<ISkillCatalog> _catalog = new(MockBehavior.Strict);
    private readonly Mock<ITeamDirectoryReader> _directory = new(MockBehavior.Strict);

    /// <summary>Only the exact assignment counts, even when another skill or the member's name contains the term.</summary>
    [Fact]
    public async Task FindMembersBySkillAsync_ranks_active_holders_by_the_matching_proficiency_then_name()
    {
        var skill = new DirectorySkill("équipe", "Équipe", SkillCategory.DomainKnowledge, Proficiency.Expert, "Sample ERP");
        var similar = skill with { DisplayName = "Équipe Plus" };
        var beginner = Member("Avery", "Analyst", "Finance", similar, skill with { Proficiency = Proficiency.Beginner });
        var expert = Member("avery", "Lead", "Delivery", skill);
        var otherExpert = Member("Zoe", skill);
        var intermediate = Member("Blair", skill with { Proficiency = Proficiency.Intermediate });
        using var request = new CancellationTokenSource();
        _directory.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), request.Token))
            .ReturnsAsync((DirectoryQuery query, CancellationToken _) => Execute(query,
                beginner, intermediate, otherExpert, Archived("Former", skill), Member("Équipe", similar), expert));
        var service = new SkillService(_catalog.Object, _directory.Object);

        var result = await service.FindMembersBySkillAsync("  ÉqUiPe ", cancellationToken: request.Token);

        Assert.Equal([expert.Id, otherExpert.Id, intermediate.Id, beginner.Id], result.Members.Select(m => m.Id));
        Assert.Equal([Proficiency.Expert, Proficiency.Expert, Proficiency.Intermediate, Proficiency.Beginner],
            result.Members.Select(m => m.Skills[0].Proficiency));
        Assert.All(result.Members, m => Assert.Equal(("Équipe", "Sample ERP"),
            (m.Skills[0].DisplayName, m.Skills[0].BusinessApplication)));
        Assert.Equal(("Analyst", "Finance"), (result.Members[^1].Role, result.Members[^1].Department));
        Assert.Equal(4, result.MatchCount);
        Assert.Equal(5, result.ActiveCount);
        _directory.Verify(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), request.Token), Times.Once);
    }

    /// <summary>An unknown or partial key has no exact matches. Invalid input must never open the full directory.</summary>
    [Fact]
    public async Task FindMembersBySkillAsync_requires_a_valid_exact_name()
    {
        var service = new SkillService(_catalog.Object, _directory.Object);
        await Assert.ThrowsAsync<ArgumentException>(() => service.FindMembersBySkillAsync("  "));
        await Assert.ThrowsAsync<ArgumentException>(() => service.FindMembersBySkillAsync(new string('x', ProfileText.MaxLength + 1)));
        _directory.VerifyNoOtherCalls();

        var sqlite = new DirectorySkill("sqlite", "SQLite", SkillCategory.Technical, Proficiency.Expert);
        _directory.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DirectoryQuery query, CancellationToken _) => Execute(query, Member("SQL", sqlite)));
        Assert.Empty((await service.FindMembersBySkillAsync("sql")).Members);
        Assert.Empty((await service.FindMembersBySkillAsync("Missing")).Members);
    }

    /// <summary>Count each active holder once at the selected skill's level after refinement, before paging.</summary>
    [Fact]
    public async Task Level_counts_ignore_other_skills_and_include_holders_outside_the_current_page()
    {
        var sql = new DirectorySkill("sql", "SQL", SkillCategory.Technical, Proficiency.Expert);
        var sqlite = sql with { DisplayName = "SQLite" };
        var beginner = sql with { Proficiency = Proficiency.Beginner };
        _directory.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DirectoryQuery query, CancellationToken _) => Execute(query,
                Member("Team Alex", sql), Member("Team Blair", sql), Member("Team Casey", beginner, sqlite),
                Member("Team Drew", sqlite), Member("Other", sql), Archived("Team Former", sql)));
        var service = new SkillService(_catalog.Object, _directory.Object);

        var result = await service.FindMembersBySkillAsync(" SQL ", "team", SkillCategory.Technical,
            page: 2, pageSize: 1, level: Proficiency.Expert);

        Assert.Equal("Team Blair", Assert.Single(result.Members).Name);
        Assert.Equal(2, result.Page);
        Assert.Equal(2, result.MatchCount);
        Assert.Equal(5, result.ActiveCount);
        Assert.NotNull(result.LevelCounts);
        Assert.Equal(2, result.LevelCounts[Proficiency.Expert]);
        Assert.Equal(1, result.LevelCounts[Proficiency.Beginner]);
        Assert.Equal(3, result.LevelCounts.Values.Sum());

        var empty = await service.FindMembersBySkillAsync("SQL", "team", page: 2, level: Proficiency.Intermediate);
        Assert.Equal(1, empty.Page);
        Assert.Empty(empty.Members);
        Assert.Equal(0, empty.MatchCount);
        Assert.Equal(result.LevelCounts, empty.LevelCounts);
        var incompatible = await service.FindMembersBySkillAsync("SQL", category: SkillCategory.DomainKnowledge);
        Assert.NotNull(incompatible.LevelCounts);
        Assert.Empty(incompatible.LevelCounts);
    }

    /// <summary>Only declared proficiency levels may reach the reader.</summary>
    [Fact]
    public async Task Level_filter_rejects_invalid_proficiency_before_reading()
    {
        var service = new SkillService(_catalog.Object, _directory.Object);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.FindMembersBySkillAsync("SQL", level: (Proficiency)99));
        _directory.VerifyNoOtherCalls();
    }

    /// <summary>Reuse the first spelling and category, even if the proposed details differ.</summary>
    [Fact]
    public async Task FindOrCreateAsync_reuses_normalized_keys_and_creates_new_skills()
    {
        var saved = new Dictionary<string, Skill>();
        _catalog.Setup(c => c.FindOrCreateAsync(It.IsAny<Skill>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Skill candidate, CancellationToken _) =>
                saved.TryGetValue(candidate.Name, out var existing) ? existing : saved[candidate.Name] = candidate);
        var service = new SkillService(_catalog.Object, _directory.Object);

        var first = await service.FindOrCreateAsync("  Équipe ", SkillCategory.DomainKnowledge, " Example ERP ");
        var second = await service.FindOrCreateAsync("éQUIPE", SkillCategory.Technical);
        var other = await service.FindOrCreateAsync(" SQL ", SkillCategory.Technical);

        Assert.Same(first, second);
        Assert.Equal(("équipe", "Équipe", SkillCategory.DomainKnowledge, "Example ERP"),
            (second.Name, second.DisplayName, second.Category, second.BusinessApplication));
        Assert.Equal("sql", other.Name);
        Assert.NotEqual(first.Id, other.Id);
        Assert.Equal(2, saved.Count);
    }

    /// <summary>No catalog read or write is needed for invalid input or an empty search.</summary>
    [Fact]
    public async Task Invalid_catalog_values_do_not_reach_storage()
    {
        var service = new SkillService(_catalog.Object, _directory.Object);
        await Assert.ThrowsAsync<ArgumentException>(() => service.FindOrCreateAsync("  ", SkillCategory.Technical));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.FindOrCreateAsync("SQL", (SkillCategory)9));
        await Assert.ThrowsAsync<ArgumentException>(() => service.FindOrCreateAsync("SQL", SkillCategory.Technical, "ERP"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.GetAutocompleteSuggestionsAsync(new string('s', 201)));
        Assert.Empty(await service.GetAutocompleteSuggestionsAsync("  "));
        Assert.Empty(await service.GetAutocompleteSuggestionsAsync(null));
        _catalog.VerifyNoOtherCalls();
    }

    /// <summary>Exclude all other rows in the form, including unsaved assignments, by normalized name.</summary>
    [Fact]
    public async Task GetAutocompleteSuggestionsAsync_normalizes_prefix_orders_and_excludes_selected_names()
    {
        using var request = new CancellationTokenSource();
        _catalog.Setup(c => c.FindByPrefixAsync("sq", SkillService.SuggestionLimit + 2, request.Token)).ReturnsAsync([
            new Skill("SQLite", SkillCategory.Technical),
            new Skill("SQL", SkillCategory.Technical),
            new Skill("Square", SkillCategory.DomainKnowledge),
            new Skill("sql Server", SkillCategory.Technical)
        ]);
        var service = new SkillService(_catalog.Object, _directory.Object);

        var suggestions = await service.GetAutocompleteSuggestionsAsync(" SQ ", ["  SQuARE ", "", "sqLITE"], request.Token);

        Assert.Equal(["SQL", "sql Server"], suggestions.Select(skill => skill.DisplayName));
    }
}
