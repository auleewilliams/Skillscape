using Skillscape.Core.Enums;

namespace Skillscape.Core.Models;

/// <summary>One member's proficiency and the catalog fields needed to display and match a skill.</summary>
/// <param name="Name">Normalized catalog key used for matching.</param>
/// <param name="DisplayName">Original spelling shown on the card.</param>
/// <param name="Category">Group in which to display the skill.</param>
/// <param name="Proficiency">The member's self-declared level.</param>
/// <param name="BusinessApplication">Optional application for a domain knowledge skill.</param>
public sealed record DirectorySkill(
    string Name,
    string DisplayName,
    SkillCategory Category,
    Proficiency Proficiency,
    string? BusinessApplication = null);

/// <summary>Read-only profile details for a directory card, independent of a persistence context.</summary>
/// <param name="Id">Profile identity, independent of the display name.</param>
/// <param name="Name">Member's display name.</param>
/// <param name="Role">Optional role to help distinguish members.</param>
/// <param name="Department">Optional department to help distinguish members.</param>
/// <param name="Skills">Assignments in the selected categories, with matches first.</param>
public sealed record DirectoryMember(
    Guid Id,
    string Name,
    string? Role,
    string? Department,
    IReadOnlyList<DirectorySkill> Skills);

/// <summary>Matching cards, available skill names and the active count before filtering.</summary>
/// <param name="Members">Cards on the requested page in display order.</param>
/// <param name="SkillNames">Distinct display names in active use across the whole directory.</param>
/// <param name="ActiveCount">Number of active members before applying filters.</param>
/// <param name="MatchCount">Number of matches across all pages.</param>
/// <param name="Page">One-based page, clamped to the available results.</param>
/// <param name="LevelCounts">Counts for an exact skill before level filtering and paging, or null when browsing.</param>
public sealed record DirectoryResult(
    IReadOnlyList<DirectoryMember> Members,
    IReadOnlyList<string> SkillNames,
    int ActiveCount,
    int MatchCount,
    int Page,
    IReadOnlyDictionary<Proficiency, int>? LevelCounts = null);
