using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Models;

namespace Skillscape.Core.Services;

/// <summary>Matches skill names to the shared catalog and finds active members with those skills.</summary>
public sealed class SkillService(ISkillCatalog catalog, ITeamDirectoryReader directory)
{
    /// <summary>Maximum number of choices shown for one prefix.</summary>
    public const int SuggestionLimit = 10;

    /// <summary>
    /// Finds active members with the exact normalized skill, highest proficiency first.
    /// Count levels after text and category filtering, then optionally select one level before paging.
    /// </summary>
    public Task<DirectoryResult> FindMembersBySkillAsync(string skillName, string? search = null,
        SkillCategory? category = null, int page = 1, int pageSize = int.MaxValue, Proficiency? level = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(skillName);
        var query = new DirectoryQuery(search, category, skillName, namesOnly: false, page, pageSize, level: level);
        return directory.ReadAsync(query, cancellationToken);
    }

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
