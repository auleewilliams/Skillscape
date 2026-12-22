using Skillscape.Core.Enums;

namespace Skillscape.Core.Entities;

/// <summary>A directory profile whose skills are retained after archiving.</summary>
public sealed class TeamMember
{
    private readonly List<TeamMemberSkill> _skills = [];

    /// <summary>Creates an active member with a name and optional identifying details.</summary>
    public TeamMember(string name, string? role = null, string? department = null)
    {
        Name = ProfileText.Required(name);
        Role = ProfileText.Optional(role);
        Department = ProfileText.Optional(department);
        CreatedAt = UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>Identifies this member independently of their display name.</summary>
    public Guid Id { get; private set; } = Guid.NewGuid();

    /// <summary>The trimmed display name. Different members can share a name.</summary>
    public string Name { get; private set; }

    /// <summary>The member's optional role.</summary>
    public string? Role { get; private set; }

    /// <summary>The member's optional department.</summary>
    public string? Department { get; private set; }

    /// <summary>Whether the member is hidden from the directory and searches.</summary>
    public bool IsArchived { get; private set; }

    /// <summary>When the member was archived in UTC, or null while active.</summary>
    public DateTimeOffset? ArchivedAt { get; private set; }

    /// <summary>When the member was created, in UTC.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>When the member was last changed, in UTC.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The member's skill assignments and their proficiency levels.</summary>
    public ICollection<TeamMemberSkill> Skills => _skills.AsReadOnly();

    /// <summary>Groups the member's assignments by category, in name order within each group.</summary>
    public IEnumerable<IGrouping<SkillCategory, TeamMemberSkill>> GetSkillsByCategory()
        => _skills.OrderBy(link => link.Skill.Category)
            .ThenBy(link => link.Skill.Name, StringComparer.Ordinal)
            .GroupBy(link => link.Skill.Category);

    /// <summary>Assigns a distinct skill and records its starting proficiency.</summary>
    public TeamMemberSkill AssignSkill(Skill skill, Proficiency proficiency)
    {
        ArgumentNullException.ThrowIfNull(skill);
        if (_skills.Any(link => link.SkillId == skill.Id || link.Skill?.Name == skill.Name))
        {
            throw new InvalidOperationException("This skill is already assigned to the member.");
        }

        var assignment = new TeamMemberSkill(this, skill, proficiency);
        _skills.Add(assignment);
        skill.AddAssignment(assignment);
        return assignment;
    }

    internal void UpdateDetails(string name, string? role, string? department)
    {
        var details = (ProfileText.Required(name), ProfileText.Optional(role), ProfileText.Optional(department));
        if (details != (Name, Role, Department))
        {
            RecordChange();
            (Name, Role, Department) = details;
        }
    }

    internal void RemoveSkill(TeamMemberSkill assignment)
    {
        RecordChange();
        _skills.Remove(assignment);
        assignment.Skill.RemoveAssignment(assignment);
    }

    internal DateTimeOffset RecordChange()
    {
        if (IsArchived)
        {
            throw new InvalidOperationException("An archived member cannot be edited.");
        }

        // An edit must invalidate older forms even if two changes share a clock tick.
        var now = DateTimeOffset.UtcNow;
        UpdatedAt = now > UpdatedAt ? now : UpdatedAt.AddTicks(1);
        return UpdatedAt;
    }

    /// <summary>Hides this member without deleting their profile or assignments.</summary>
    public void Archive()
    {
        if (!IsArchived)
        {
            ArchivedAt = RecordChange();
            IsArchived = true;
        }
    }
}
