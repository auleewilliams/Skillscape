using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Models;

namespace Skillscape.Core.Services;

/// <summary>Applies the visibility, matching and ordering rules for the team directory.</summary>
public sealed class TeamMemberService(ITeamDirectoryReader reader)
{
    /// <summary>Returns every active profile, including members with no assigned skills.</summary>
    public async Task<IReadOnlyList<DirectoryMember>> GetActiveMembersAsync(CancellationToken cancellationToken = default)
    {
        var members = await reader.ReadAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        return members.Where(member => !member.IsArchived)
            .OrderBy(member => member.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(member => member.Role, StringComparer.OrdinalIgnoreCase)
            .ThenBy(member => member.Department, StringComparer.OrdinalIgnoreCase)
            .ThenBy(member => member.Id)
            .ToArray();
    }

    /// <summary>Matches part of an active member's name, ignoring case and surrounding whitespace.</summary>
    public async Task<IReadOnlyList<DirectoryMember>> SearchByNameAsync(string? name, CancellationToken cancellationToken = default)
    {
        var term = ProfileText.Optional(name);
        var active = await GetActiveMembersAsync(cancellationToken);
        return term is null ? active : active.Where(member => MatchesName(member, term)).ToArray();
    }

    /// <summary>Returns members and assignments in the given category without modifying their profiles.</summary>
    public async Task<IReadOnlyList<DirectoryMember>> FilterByCategoryAsync(SkillCategory category, CancellationToken cancellationToken = default)
    {
        ValidateCategory(category);
        var active = await GetActiveMembersAsync(cancellationToken);
        return InCategory(active, category).ToArray();
    }

    /// <summary>Combines name or skill text with an optional category and exact skill selection.</summary>
    public async Task<DirectoryResult> BrowseAsync(
        string? search = null,
        SkillCategory? category = null,
        string? skillName = null,
        CancellationToken cancellationToken = default)
    {
        ValidateCategory(category);
        var term = ProfileText.Optional(search);
        var fragment = term is null ? null : Skill.NormalizeName(term);
        var selected = string.IsNullOrWhiteSpace(skillName) ? null : Skill.NormalizeName(skillName);
        var active = await GetActiveMembersAsync(cancellationToken);
        var skillNames = active.SelectMany(member => member.Skills)
            .Select(skill => skill.DisplayName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        IEnumerable<DirectoryMember> matches = category.HasValue ? InCategory(active, category.Value) : active;
        if (term is not null && fragment is not null)
        {
            matches = matches.Where(member => MatchesName(member, term) ||
                member.Skills.Any(skill => skill.Name.Contains(fragment, StringComparison.Ordinal)));
        }

        if (selected is not null)
        {
            matches = matches.Where(member => member.Skills.Any(skill => skill.Name == selected));
        }

        if ((selected ?? fragment) is { } rankingKey)
        {
            // Stable sorting retains name order for ties and puts name-only matches after skill matches.
            matches = matches.OrderByDescending(member => member.Skills
                .Where(skill => selected is not null ? skill.Name == selected : skill.Name.Contains(rankingKey, StringComparison.Ordinal))
                .Max(skill => (Proficiency?)skill.Proficiency));
        }

        return new DirectoryResult(matches.ToArray(), skillNames, active.Count);
    }

    private static bool MatchesName(DirectoryMember member, string term) =>
        member.Name.Contains(term, StringComparison.OrdinalIgnoreCase);

    private static void ValidateCategory(SkillCategory? category)
    {
        if (category.HasValue && !Enum.IsDefined(category.Value))
        {
            throw new ArgumentOutOfRangeException(nameof(category));
        }
    }

    private static IEnumerable<DirectoryMember> InCategory(IEnumerable<DirectoryMember> members, SkillCategory category)
    {
        foreach (var member in members)
        {
            var skills = member.Skills.Where(skill => skill.Category == category).ToArray();
            if (skills.Length > 0)
            {
                yield return member with { Skills = skills };
            }
        }
    }
}
