using System.Linq.Expressions;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;

namespace Skillscape.Core.Models;

/// <summary>The matching flags and scores needed to rank one member before fetching card details.</summary>
/// <param name="Id">Member identifier used to fetch assignments and break ordering ties.</param>
/// <param name="Name">Display name to search and sort.</param>
/// <param name="Role">Optional role used to distinguish namesakes.</param>
/// <param name="Department">Optional department used to distinguish namesakes.</param>
/// <param name="IsArchived">Whether the member must be excluded from results.</param>
/// <param name="InCategory">True if the category filter is satisfied or absent.</param>
/// <param name="SelectedLevel">Proficiency for the exact skill selection, if any.</param>
/// <param name="SearchLevel">Highest proficiency for a matching skill or business application, if any.</param>
public sealed record DirectoryCandidate(
    Guid Id, string Name, string? Role, string? Department, bool IsArchived,
    bool InCategory, Proficiency? SelectedLevel, Proficiency? SearchLevel);

/// <summary>Directory criteria and the provider-independent rules for selecting a page of cards.</summary>
public sealed class DirectoryQuery
{
    private readonly string? _term;
    private readonly string? _fragment;
    private readonly int _page;
    private readonly int _pageSize;
    private readonly Guid? _memberId;
    private readonly Proficiency? _level;

    internal DirectoryQuery(string? search, SkillCategory? category, string? skillName, bool namesOnly,
        int page, int pageSize, Guid? memberId = null, Proficiency? level = null)
    {
        if (category.HasValue && !Enum.IsDefined(category.Value))
        {
            throw new ArgumentOutOfRangeException(nameof(category));
        }

        if (level.HasValue && !Enum.IsDefined(level.Value))
        {
            throw new ArgumentOutOfRangeException(nameof(level));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        Category = category;
        _term = ProfileText.Optional(search);
        _fragment = namesOnly || _term is null ? null : Skill.NormalizeName(_term);
        SelectedSkill = string.IsNullOrWhiteSpace(skillName) ? null : Skill.NormalizeName(skillName);
        _page = page;
        _pageSize = pageSize;
        _memberId = memberId;
        _level = level;
    }

    /// <summary>Restricts matching and displayed skills to this category when set.</summary>
    public SkillCategory? Category { get; }

    /// <summary>The normalized catalog key for an exact search, or null when browsing.</summary>
    public string? SelectedSkill { get; }

    /// <summary>Matches literal profile and application text with the same Unicode rules across providers.</summary>
    public static bool ContainsText(string? value, string? term)
        => term is not null && value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Matches partial text once per catalog entry, even if many members share the same skill.</summary>
    public Expression<Func<Skill, bool>> MatchesSearch => skill =>
        _fragment != null && (Category == null || skill.Category == Category) &&
        (skill.Name.Contains(_fragment) ||
            (skill.BusinessApplication != null && ContainsText(skill.BusinessApplication, _term)));

    /// <summary>Projects the profile and best partial skill match when browsing all active members.</summary>
    public Expression<Func<TeamMember, DirectoryCandidate>> Candidate(IQueryable<Guid> matches) => member => new DirectoryCandidate(
        member.Id, member.Name, member.Role, member.Department, member.IsArchived,
        Category == null || member.Skills.Any(link => link.Skill.Category == Category),
        null,
        _fragment == null ? null : member.Skills.Where(link => matches.Contains(link.SkillId))
            .Max(link => (Proficiency?)link.Proficiency));

    /// <summary>Restricts the assignment query to the selected catalog entry and category.</summary>
    public Expression<Func<TeamMemberSkill, bool>> MatchesSkill => link =>
        link.Skill.Name == SelectedSkill && (Category == null || link.Skill.Category == Category);

    /// <summary>Uses the exact assignment's level for ranking, even when other skills match the text.</summary>
    public Expression<Func<TeamMemberSkill, DirectoryCandidate>> SkillCandidate(IQueryable<Guid> matches) => link => new DirectoryCandidate(
        link.TeamMemberId, link.TeamMember.Name, link.TeamMember.Role, link.TeamMember.Department, link.TeamMember.IsArchived,
        true, link.Proficiency,
        _fragment == null ? null : link.TeamMember.Skills.Where(other => matches.Contains(other.SkillId))
            .Max(other => (Proficiency?)other.Proficiency));

    /// <summary>Refines active matches, counts each exact skill level and pages the selected results.</summary>
    public DirectoryResult SelectPage(IReadOnlyList<DirectoryCandidate> candidates, IReadOnlyList<string> skillNames, int activeCount)
    {
        var matches = candidates.Where(row => !row.IsArchived && row.InCategory &&
                (_memberId is null || _memberId == row.Id) && MatchesText(row))
            .OrderByDescending(row => row.SelectedLevel ?? row.SearchLevel)
            .ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Role, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Department, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Id)
            .ToArray();

        // Keep the other levels available even if the selected level has no remaining holders.
        var levelCounts = SelectedSkill is null ? null : matches.CountBy(row => row.SelectedLevel!.Value).ToDictionary();
        if (_level is { } level)
        {
            matches = matches.Where(row => row.SelectedLevel == level).ToArray();
        }

        var lastPage = matches.Length == 0 ? 1 : 1 + (matches.Length - 1) / _pageSize;
        var current = Math.Min(_page, lastPage);
        var members = matches.Skip((current - 1) * _pageSize).Take(_pageSize)
            .Select(row => new DirectoryMember(row.Id, row.Name, row.Role, row.Department, []))
            .ToArray();
        return new DirectoryResult(members, skillNames, activeCount, matches.Length, current, levelCounts);
    }

    private bool MatchesText(DirectoryCandidate row)
        => _term is null || row.SearchLevel.HasValue || ContainsText(row.Name, _term) ||
            (_fragment is not null && (ContainsText(row.Role, _term) || ContainsText(row.Department, _term)));

    /// <summary>Put the exact selection and highest rated text matches first on each card.</summary>
    public DirectoryResult WithSkills(DirectoryResult page, ILookup<Guid, DirectorySkill> assignments)
    {
        var members = page.Members.Select(member => member with
        {
            Skills = assignments[member.Id]
                .OrderByDescending(skill => skill.Name == SelectedSkill)
                .ThenByDescending(skill => _fragment is not null &&
                    (skill.Name.Contains(_fragment, StringComparison.Ordinal) || ContainsText(skill.BusinessApplication, _term))
                    ? skill.Proficiency : (Proficiency?)null)
                .ThenBy(skill => skill.Name, StringComparer.Ordinal)
                .ToArray()
        }).ToArray();
        return page with { Members = members };
    }
}
