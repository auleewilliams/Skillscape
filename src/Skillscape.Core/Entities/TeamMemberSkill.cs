using Skillscape.Core.Enums;

namespace Skillscape.Core.Entities;

/// <summary>One member's self-declared proficiency in a shared skill.</summary>
public sealed class TeamMemberSkill
{
    private TeamMemberSkill() { }

    internal TeamMemberSkill(TeamMember member, Skill skill, Proficiency proficiency)
    {
        TeamMember = member;
        TeamMemberId = member.Id;
        Skill = skill;
        SkillId = skill.Id;
        UpdateProficiency(proficiency);
    }

    /// <summary>The member part of the assignment's composite identity.</summary>
    public Guid TeamMemberId { get; private set; }

    /// <summary>The skill part of the assignment's composite identity.</summary>
    public Guid SkillId { get; private set; }

    /// <summary>The level declared by this member.</summary>
    public Proficiency Proficiency { get; private set; }

    /// <summary>When the proficiency was last recorded, in UTC.</summary>
    public DateTimeOffset LastUpdatedAt { get; private set; }

    /// <summary>The member who holds the skill.</summary>
    public TeamMember TeamMember { get; private set; } = null!;

    /// <summary>The shared skill catalog entry.</summary>
    public Skill Skill { get; private set; } = null!;

    /// <summary>Records a new proficiency and advances the owning profile's version with it.</summary>
    /// <exception cref="InvalidOperationException">The member is archived or has not been loaded.</exception>
    public void UpdateProficiency(Proficiency proficiency)
    {
        if (!Enum.IsDefined(proficiency))
        {
            throw new ArgumentOutOfRangeException(nameof(proficiency));
        }

        if (Proficiency != proficiency)
        {
            var member = TeamMember ?? throw new InvalidOperationException("Load the member before editing a skill.");
            LastUpdatedAt = member.RecordChange();
            Proficiency = proficiency;
        }
    }
}
