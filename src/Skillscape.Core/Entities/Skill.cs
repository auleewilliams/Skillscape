using Skillscape.Core.Enums;

namespace Skillscape.Core.Entities;

/// <summary>A capability shared by members of the team.</summary>
public sealed class Skill
{
    private readonly List<TeamMemberSkill> _teamMembers = [];

    /// <summary>Creates a catalog entry, preserving the first spelling for display.</summary>
    public Skill(string displayName, SkillCategory category, string? businessApplication = null)
    {
        if (!Enum.IsDefined(category))
        {
            throw new ArgumentOutOfRangeException(nameof(category));
        }

        DisplayName = ProfileText.Required(displayName);
        Name = NormalizeName(DisplayName);
        Category = category;
        BusinessApplication = ProfileText.Optional(businessApplication);
        if (BusinessApplication is not null && category != SkillCategory.DomainKnowledge)
        {
            throw new ArgumentException("Only domain knowledge can specify a business application.", nameof(businessApplication));
        }
    }

    /// <summary>Identifies this skill across all member profiles.</summary>
    public Guid Id { get; private set; } = Guid.NewGuid();

    /// <summary>The unique normalized name used for matching and lookup.</summary>
    public string Name { get; private set; }

    /// <summary>The trimmed name with the original casing.</summary>
    public string DisplayName { get; private set; }

    /// <summary>The type of expertise this skill represents.</summary>
    public SkillCategory Category { get; private set; }

    /// <summary>An optional application associated with domain knowledge.</summary>
    public string? BusinessApplication { get; private set; }

    /// <summary>When the catalog entry was created, in UTC.</summary>
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

    /// <summary>Assignments of this skill to team members.</summary>
    public ICollection<TeamMemberSkill> TeamMembers => _teamMembers.AsReadOnly();

    /// <summary>Returns the invariant, trimmed lookup key for a skill name.</summary>
    public static string NormalizeName(string name) => ProfileText.Required(name).ToLowerInvariant();

    /// <summary>Checks whether another entry proposes the same category and application, ignoring letter case.</summary>
    internal bool HasSameDetails(Skill other) => Category == other.Category &&
        string.Equals(BusinessApplication, other.BusinessApplication, StringComparison.OrdinalIgnoreCase);

    internal void AddAssignment(TeamMemberSkill assignment) => _teamMembers.Add(assignment);

    internal void RemoveAssignment(TeamMemberSkill assignment) => _teamMembers.Remove(assignment);
}
