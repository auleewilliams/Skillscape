using Moq;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Services;

namespace Skillscape.Core.Tests.Services;

/// <summary>Catalog behavior independent of the storage provider.</summary>
public sealed class SkillServiceTests
{
    private readonly Mock<ISkillCatalog> _catalog = new(MockBehavior.Strict);

    /// <summary>Reuse the first spelling and category, even if the proposed details differ.</summary>
    [Fact]
    public async Task FindOrCreateAsync_reuses_normalized_keys_and_creates_new_skills()
    {
        var saved = new Dictionary<string, Skill>();
        _catalog.Setup(c => c.FindOrCreateAsync(It.IsAny<Skill>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Skill candidate, CancellationToken _) =>
                saved.TryGetValue(candidate.Name, out var existing) ? existing : saved[candidate.Name] = candidate);
        var service = new SkillService(_catalog.Object);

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
        var service = new SkillService(_catalog.Object);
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
        var service = new SkillService(_catalog.Object);

        var suggestions = await service.GetAutocompleteSuggestionsAsync(" SQ ", ["  SQuARE ", "", "sqLITE"], request.Token);

        Assert.Equal(["SQL", "sql Server"], suggestions.Select(skill => skill.DisplayName));
    }
}
