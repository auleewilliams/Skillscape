using Skillscape.Core.Enums;

namespace Skillscape.Core.Models;

/// <summary>One member's proficiency and the catalog fields needed to display and match a skill.</summary>
public sealed record DirectorySkill(
    string Name,
    string DisplayName,
    SkillCategory Category,
    Proficiency Proficiency,
    string? BusinessApplication = null);

/// <summary>Read-only profile details for a directory card, independent of a persistence context.</summary>
public sealed record DirectoryMember(
    Guid Id,
    string Name,
    string? Role,
    string? Department,
    IReadOnlyList<DirectorySkill> Skills);

/// <summary>Matching cards, available skill names and the active count before filtering.</summary>
public sealed record DirectoryResult(
    IReadOnlyList<DirectoryMember> Members,
    IReadOnlyList<string> SkillNames,
    int ActiveCount,
    int MatchCount,
    int Page);
