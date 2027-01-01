using Skillscape.Core.Entities;

namespace Skillscape.Core.Models;

/// <summary>A validated change applied to the current profile and catalog within a single write operation.</summary>
public sealed class ProfileChange
{
    private readonly Func<TeamMember?, IReadOnlyDictionary<string, Skill>, TeamMember> _apply;

    internal ProfileChange(Guid? memberId, IReadOnlyCollection<string> skillNames,
        Func<TeamMember?, IReadOnlyDictionary<string, Skill>, TeamMember> apply)
    {
        MemberId = memberId;
        SkillNames = skillNames;
        _apply = apply;
    }

    /// <summary>The active member to load, or null for registration.</summary>
    public Guid? MemberId { get; }

    /// <summary>Normalized names that the store can resolve in a single catalog lookup.</summary>
    public IReadOnlyCollection<string> SkillNames { get; }

    /// <summary>Updates the supplied member or creates a new one, reusing existing catalog objects.</summary>
    public TeamMember Apply(TeamMember? member, IReadOnlyDictionary<string, Skill> catalog)
        => _apply(member, catalog);
}

/// <summary>The same normalized skill was assigned twice to one member.</summary>
public sealed class DuplicateSkillException() : InvalidOperationException("You've already added this skill");

/// <summary>The form proposes a different category or business application for skills the team already shares.</summary>
/// <param name="skills">Catalog entries whose details differ from the submitted rows.</param>
public sealed class SkillDetailsConflictException(IReadOnlyList<Skill> skills)
    : InvalidOperationException("A skill with this name already exists with different details.")
{
    /// <summary>The shared details to review before saving again.</summary>
    public IReadOnlyList<Skill> Skills { get; } = skills;
}

/// <summary>The requested member no longer exists or has been archived.</summary>
public sealed class MemberNotFoundException() : InvalidOperationException("Member not found");

/// <summary>The submitted form is based on an older version of the member.</summary>
public sealed class ProfileConflictException() : InvalidOperationException("The profile has changed since it was loaded.");
