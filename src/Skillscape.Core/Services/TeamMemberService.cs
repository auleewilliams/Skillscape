using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Models;

namespace Skillscape.Core.Services;

/// <summary>Browses the active directory and manages members and their skill assignments.</summary>
public sealed class TeamMemberService(ITeamDirectoryReader reader, IMemberProfileStore profiles)
{
    private const int SkillLimit = 100;

    /// <summary>Allow existing larger profiles to keep or replace their skills without growing further.</summary>
    public static int GetSkillLimit(TeamMember? member) => Math.Max(SkillLimit, member?.Skills.Count ?? 0);

    /// <summary>Returns active profiles in name order, including members with no assigned skills.</summary>
    public async Task<IReadOnlyList<DirectoryMember>> GetActiveMembersAsync(CancellationToken cancellationToken = default)
        => (await BrowseAsync(cancellationToken: cancellationToken)).Members;

    /// <summary>Matches part of an active member's name, ignoring case and surrounding whitespace.</summary>
    public async Task<IReadOnlyList<DirectoryMember>> SearchByNameAsync(string? name, CancellationToken cancellationToken = default)
    {
        var query = new DirectoryQuery(name, null, null, namesOnly: true, page: 1, pageSize: int.MaxValue);
        return (await reader.ReadAsync(query, cancellationToken)).Members;
    }

    /// <summary>Returns members and assignments in the given category without modifying their profiles.</summary>
    public async Task<IReadOnlyList<DirectoryMember>> FilterByCategoryAsync(SkillCategory category, CancellationToken cancellationToken = default)
        => (await BrowseAsync(category: category, cancellationToken: cancellationToken)).Members;

    /// <summary>Searches member details, skills and business applications with optional category and exact skill filters.</summary>
    public Task<DirectoryResult> BrowseAsync(
        string? search = null,
        SkillCategory? category = null,
        string? skillName = null,
        int page = 1,
        int pageSize = int.MaxValue,
        Guid? memberId = null,
        CancellationToken cancellationToken = default)
        => reader.ReadAsync(new DirectoryQuery(search, category, skillName, namesOnly: false, page, pageSize, memberId), cancellationToken);

    /// <summary>Checks for another active member with the same name, using Unicode case-insensitive matching.</summary>
    public async Task<bool> HasDuplicateNameAsync(string name, Guid? exceptMemberId = null, CancellationToken cancellationToken = default)
    {
        var trimmed = ProfileText.Required(name);
        var names = await profiles.ReadNamesAsync(exceptMemberId, cancellationToken);
        return names.Contains(trimmed, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Loads an active member with every assignment and its skill, or null for an unknown or archived ID.</summary>
    public async Task<TeamMember?> GetMemberProfileAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var member = await profiles.FindAsync(id, cancellationToken);
        return member is { IsArchived: false } ? member : null;
    }

    /// <summary>Loads the complete active profile and the version used to detect concurrent edits.</summary>
    public Task<TeamMember?> GetMemberForEditAsync(Guid memberId, CancellationToken cancellationToken = default)
        => GetMemberProfileAsync(memberId, cancellationToken);

    /// <summary>Creates a member with all initial assignments or saves nothing if any row is invalid.</summary>
    /// <exception cref="SkillDetailsConflictException">A shared skill has different details from the submitted row.</exception>
    public Task<TeamMember> AddMemberAsync(string name, string? role = null, string? department = null,
        IReadOnlyList<SkillInput>? skills = null, CancellationToken cancellationToken = default)
    {
        var member = new TeamMember(name, role, department);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(skills?.Count ?? 0, SkillLimit, nameof(skills));
        var entries = ValidateSkills(skills ?? []);
        return profiles.SaveAsync(new ProfileChange(null, entries.Keys, (_, catalog) =>
        {
            EnsureSharedDetails(entries, catalog);
            ApplySkills(member, entries, catalog);
            return member;
        }), cancellationToken);
    }

    /// <summary>Saves a complete form only if the member is still active and has not changed since loading.</summary>
    /// <exception cref="SkillDetailsConflictException">A shared skill has different details from the submitted row.</exception>
    public async Task<TeamMember> UpdateMemberAsync(Guid memberId, DateTimeOffset expectedUpdatedAt, string name,
        string? role, string? department, IReadOnlyList<SkillInput> skills, CancellationToken cancellationToken = default)
    {
        name = ProfileText.Required(name);
        role = ProfileText.Optional(role);
        department = ProfileText.Optional(department);
        if (skills.Count > SkillLimit)
        {
            // Bound catalog lookups before taking the write lock. ChangeAsync rechecks the version under lock.
            var saved = EnsureCurrent(await profiles.FindAsync(memberId, cancellationToken), memberId, expectedUpdatedAt);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(skills.Count, GetSkillLimit(saved), nameof(skills));
        }

        var entries = ValidateSkills(skills);
        return await ChangeAsync(memberId, entries.Keys, (member, catalog) =>
        {
            EnsureSharedDetails(entries, catalog);
            member.UpdateDetails(name, role, department);
            ApplySkills(member, entries, catalog);
        }, cancellationToken, expectedUpdatedAt);
    }

    /// <summary>Hides an active member and retains the saved profile and assignments. Editors supply the version they loaded.</summary>
    /// <exception cref="MemberNotFoundException">The member is missing or already archived.</exception>
    /// <exception cref="ProfileConflictException">The supplied version no longer matches the saved profile.</exception>
    public Task<TeamMember> ArchiveMemberAsync(Guid id, DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default)
        => ChangeAsync(id, [], (member, _) => member.Archive(), cancellationToken, expectedUpdatedAt);

    /// <summary>Assigns one skill without changing any existing assignment.</summary>
    /// <exception cref="DuplicateSkillException">The member already has the requested skill.</exception>
    /// <exception cref="SkillDetailsConflictException">The shared skill has different details from the input.</exception>
    public Task<TeamMember> AddSkillAsync(Guid memberId, SkillInput skill, CancellationToken cancellationToken = default)
    {
        var entries = ValidateSkills([skill]);
        return ChangeAsync(memberId, entries.Keys, (member, catalog) =>
        {
            if (member.Skills.Any(link => entries.ContainsKey(link.Skill.Name)))
            {
                throw new DuplicateSkillException();
            }

            if (member.Skills.Count >= SkillLimit)
            {
                throw new InvalidOperationException("Remove a skill before adding another.");
            }

            EnsureSharedDetails(entries, catalog);
            var (candidate, proficiency) = entries.Values.Single();
            member.AssignSkill(catalog.GetValueOrDefault(candidate.Name, candidate), proficiency);
        }, cancellationToken);
    }

    /// <summary>Removes only this member's assignment, retaining the shared skill.</summary>
    public Task<TeamMember> RemoveSkillAsync(Guid memberId, Guid skillId, CancellationToken cancellationToken = default)
        => ChangeAsync(memberId, [], (member, _) => member.RemoveSkill(Assignment(member, skillId)), cancellationToken);

    /// <summary>Updates a single assignment and the member timestamp when its proficiency changes.</summary>
    public Task<TeamMember> UpdateSkillProficiencyAsync(Guid memberId, Guid skillId, Proficiency proficiency,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(proficiency))
        {
            throw new ArgumentOutOfRangeException(nameof(proficiency));
        }

        return ChangeAsync(memberId, [], (member, _) => Assignment(member, skillId).UpdateProficiency(proficiency), cancellationToken);
    }

    private Task<TeamMember> ChangeAsync(Guid memberId, IReadOnlyCollection<string> names,
        Action<TeamMember, IReadOnlyDictionary<string, Skill>> apply, CancellationToken cancellationToken,
        DateTimeOffset? expectedUpdatedAt = null)
        => profiles.SaveAsync(new ProfileChange(memberId, names, (member, catalog) =>
        {
            var current = EnsureCurrent(member, memberId, expectedUpdatedAt);
            apply(current, catalog);
            return current;
        }), cancellationToken);

    private static TeamMember EnsureCurrent(TeamMember? member, Guid memberId, DateTimeOffset? expectedUpdatedAt)
    {
        if (member is null || member.IsArchived || member.Id != memberId)
        {
            throw new MemberNotFoundException();
        }

        if (expectedUpdatedAt.HasValue && member.UpdatedAt != expectedUpdatedAt)
        {
            throw new ProfileConflictException();
        }

        return member;
    }

    private static TeamMemberSkill Assignment(TeamMember member, Guid skillId)
        => member.Skills.SingleOrDefault(link => link.SkillId == skillId)
            ?? throw new KeyNotFoundException("This skill is not on the member's profile.");

    private static Dictionary<string, (Skill Skill, Proficiency Proficiency)> ValidateSkills(IReadOnlyList<SkillInput> skills)
    {
        var entries = new Dictionary<string, (Skill, Proficiency)>(StringComparer.Ordinal);
        foreach (var row in skills)
        {
            if (!Enum.IsDefined(row.Proficiency))
            {
                throw new ArgumentOutOfRangeException(nameof(skills));
            }

            var candidate = new Skill(row.DisplayName, row.Category, row.BusinessApplication);
            if (!entries.TryAdd(candidate.Name, (candidate, row.Proficiency)))
            {
                throw new DuplicateSkillException();
            }
        }

        return entries;
    }

    // Check under the write lock and before changing the member, so a conflict never leaves a partial edit.
    private static void EnsureSharedDetails(IReadOnlyDictionary<string, (Skill Skill, Proficiency Proficiency)> entries,
        IReadOnlyDictionary<string, Skill> catalog)
    {
        var conflicts = entries.Values.Select(entry => entry.Skill)
            .Where(proposed => catalog.TryGetValue(proposed.Name, out var shared) && !shared.HasSameDetails(proposed))
            .Select(proposed => catalog[proposed.Name])
            .ToArray();
        if (conflicts.Length > 0)
        {
            throw new SkillDetailsConflictException(conflicts);
        }
    }

    private static void ApplySkills(TeamMember member, IReadOnlyDictionary<string, (Skill Skill, Proficiency Proficiency)> entries,
        IReadOnlyDictionary<string, Skill> catalog)
    {
        var previous = member.Skills.ToDictionary(link => link.Skill.Name);
        foreach (var link in previous.Values)
        {
            if (entries.TryGetValue(link.Skill.Name, out var entry))
            {
                link.UpdateProficiency(entry.Proficiency);
            }
            else
            {
                member.RemoveSkill(link);
            }
        }

        foreach (var (candidate, proficiency) in entries.Values)
        {
            if (!previous.ContainsKey(candidate.Name))
            {
                member.AssignSkill(catalog.GetValueOrDefault(candidate.Name, candidate), proficiency);
            }
        }
    }
}
