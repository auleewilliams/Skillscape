using System.Linq.Expressions;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;

namespace Skillscape.Core.Models;

/// <summary>The matching flags and scores needed to rank one member before fetching card details.</summary>
public sealed record DirectoryCandidate(
    Guid Id, string Name, string? Role, string? Department, bool IsArchived,
    bool InCategory, Proficiency? SelectedLevel, Proficiency? SearchLevel);

/// <summary>Directory criteria and the provider-independent rules for selecting a page of cards.</summary>
public sealed class DirectoryQuery
{
    private readonly string? _term;
    private readonly string? _fragment;
    private readonly string? _selected;
    private readonly int _page;
    private readonly int _pageSize;
    private readonly Guid? _memberId;

    internal DirectoryQuery(string? search, SkillCategory? category, string? skillName, bool namesOnly, int page, int pageSize, Guid? memberId = null)
    {
        if (category.HasValue && !Enum.IsDefined(category.Value))
        {
            throw new ArgumentOutOfRangeException(nameof(category));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        Category = category;
        _term = ProfileText.Optional(search);
        _fragment = namesOnly || _term is null ? null : Skill.NormalizeName(_term);
        _selected = string.IsNullOrWhiteSpace(skillName) ? null : Skill.NormalizeName(skillName);
        _page = page;
        _pageSize = pageSize;
        _memberId = memberId;
    }

    /// <summary>Restricts matching and displayed skills to this category when set.</summary>
    public SkillCategory? Category { get; }

    /// <summary>Projects only the profile and scores needed for this search, without materializing every assignment.</summary>
    public Expression<Func<TeamMember, DirectoryCandidate>> Candidate => member => new DirectoryCandidate(
        member.Id, member.Name, member.Role, member.Department, member.IsArchived,
        Category == null || member.Skills.Any(link => link.Skill.Category == Category),
        _selected == null ? null : member.Skills
            .Where(link => (Category == null || link.Skill.Category == Category) && link.Skill.Name == _selected)
            .Max(link => (Proficiency?)link.Proficiency),
        _fragment == null ? null : member.Skills
            .Where(link => (Category == null || link.Skill.Category == Category) && link.Skill.Name.Contains(_fragment))
            .Max(link => (Proficiency?)link.Proficiency));

    /// <summary>Applies Unicode name matching, stable ordering and paging to the projected rows.</summary>
    public DirectoryResult SelectPage(IReadOnlyList<DirectoryCandidate> candidates, IReadOnlyList<string> skillNames)
    {
        var active = candidates.Where(row => !row.IsArchived).ToArray();
        var matches = active.Where(row => row.InCategory &&
                (_memberId is null || _memberId == row.Id) &&
                (_selected is null || row.SelectedLevel.HasValue) &&
                (_term is null || row.SearchLevel.HasValue || row.Name.Contains(_term, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(row => row.SelectedLevel ?? row.SearchLevel)
            .ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Role, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Department, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Id)
            .ToArray();

        var lastPage = matches.Length == 0 ? 1 : 1 + (matches.Length - 1) / _pageSize;
        var current = Math.Min(_page, lastPage);
        var members = matches.Skip((current - 1) * _pageSize).Take(_pageSize)
            .Select(row => new DirectoryMember(row.Id, row.Name, row.Role, row.Department, []))
            .ToArray();
        return new DirectoryResult(members, skillNames, active.Length, matches.Length, current);
    }

    /// <summary>Put the exact selection and highest rated text matches first on each card.</summary>
    public DirectoryResult WithSkills(DirectoryResult page, ILookup<Guid, DirectorySkill> assignments)
    {
        var members = page.Members.Select(member => member with
        {
            Skills = assignments[member.Id]
                .OrderByDescending(skill => skill.Name == _selected)
                .ThenByDescending(skill => _fragment is not null && skill.Name.Contains(_fragment, StringComparison.Ordinal)
                    ? skill.Proficiency : (Proficiency?)null)
                .ThenBy(skill => skill.Name, StringComparer.Ordinal)
                .ToArray()
        }).ToArray();
        return page with { Members = members };
    }
}
