using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Interfaces;

namespace Skillscape.Core.Services;

/// <summary>Matches free-text skill names to the team's shared catalog.</summary>
public sealed class SkillService(ISkillCatalog catalog)
{
    /// <summary>Maximum number of choices shown for one prefix.</summary>
    public const int SuggestionLimit = 10;

    /// <summary>Reuses the original spelling and details of an existing skill, or creates it once.</summary>
    public Task<Skill> FindOrCreateAsync(string displayName, SkillCategory category, string? businessApplication = null,
        CancellationToken cancellationToken = default)
        => catalog.FindOrCreateAsync(new Skill(displayName, category, businessApplication), cancellationToken);

    /// <summary>Suggests active, matching skills in display order, omitting names already in the form.</summary>
    public async Task<IReadOnlyList<Skill>> GetAutocompleteSuggestionsAsync(string? prefix,
        IEnumerable<string>? excludedNames = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(prefix))
        {
            return [];
        }

        var excluded = (excludedNames ?? []).Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(Skill.NormalizeName).ToHashSet(StringComparer.Ordinal);
        // Allow for every excluded name appearing at the start of the matching range.
        var matches = await catalog.FindByPrefixAsync(Skill.NormalizeName(prefix), SuggestionLimit + excluded.Count, cancellationToken);
        return matches.Where(skill => !excluded.Contains(skill.Name))
            .OrderBy(skill => skill.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Take(SuggestionLimit)
            .ToArray();
    }
}
