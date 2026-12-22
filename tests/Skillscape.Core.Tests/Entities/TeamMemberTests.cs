using Skillscape.Core.Entities;
using Skillscape.Core.Enums;

namespace Skillscape.Core.Tests.Entities;

/// <summary>Checks member identity, validated profile data and assignment history.</summary>
public class TeamMemberTests
{
    /// <summary>Names may repeat. IDs distinguish profiles with the same name.</summary>
    [Fact]
    public void Members_have_distinct_ids_and_start_active()
    {
        var first = new TeamMember("  Member A  ", "  Developer  ", "  Delivery  ");
        var second = new TeamMember("Member A", " \t ");
        Assert.NotEqual(Guid.Empty, first.Id);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(second.Name, first.Name);
        Assert.Equal("Developer", first.Role);
        Assert.Equal("Delivery", first.Department);
        Assert.Null(second.Role);
        Assert.Null(second.Department);
        Assert.False(first.IsArchived);
        Assert.Null(first.ArchivedAt);
        Assert.Empty(first.Skills);
        Assert.NotEqual(default, first.CreatedAt);
        Assert.Equal(TimeSpan.Zero, first.CreatedAt.Offset);
        Assert.Equal(first.CreatedAt, first.UpdatedAt);
    }

    /// <summary>Reject missing or overlong member fields before persistence.</summary>
    [Fact]
    public void Member_text_is_validated_after_trimming()
    {
        var limit = new string('M', 200);
        var invalid = limit + "X";
        var member = new TeamMember($" {limit} ", limit, limit);

        Assert.Equal(limit, member.Name);
        Assert.Equal(limit, member.Role);
        Assert.Equal(limit, member.Department);
        Assert.Throws<ArgumentException>(() => new TeamMember(" \t\n"));
        Assert.Throws<ArgumentException>(() => new TeamMember(invalid));
        Assert.Throws<ArgumentException>(() => new TeamMember("Member", role: invalid));
        Assert.Throws<ArgumentException>(() => new TeamMember("Member", department: invalid));
    }

    /// <summary>Both navigations point to the same assignment with nonempty keys.</summary>
    [Fact]
    public void Assigning_a_skill_links_both_entities_and_records_the_level()
    {
        var member = new TeamMember("Member");
        var skill = new Skill("SQL", SkillCategory.Technical);
        var link = member.AssignSkill(skill, Proficiency.Intermediate);

        Assert.Same(link, Assert.Single(member.Skills));
        Assert.Same(link, Assert.Single(skill.TeamMembers));
        Assert.Same(member, link.TeamMember);
        Assert.Same(skill, link.Skill);
        Assert.Equal(member.Id, link.TeamMemberId);
        Assert.Equal(skill.Id, link.SkillId);
        Assert.Equal(Proficiency.Intermediate, link.Proficiency);
        Assert.Equal(TimeSpan.Zero, link.LastUpdatedAt.Offset);
        Assert.Equal(member.UpdatedAt, link.LastUpdatedAt);
        Assert.True(link.LastUpdatedAt >= member.CreatedAt);
    }

    /// <summary>Both repeated IDs and alternate spellings are duplicate assignments.</summary>
    [Fact]
    public void Duplicate_assignments_preserve_the_original_link()
    {
        var member = new TeamMember("Member");
        var skill = new Skill("SQL", SkillCategory.Technical);
        var alternate = new Skill(" sql ", SkillCategory.Technical);
        var original = member.AssignSkill(skill, Proficiency.Beginner);

        Assert.Throws<InvalidOperationException>(() => member.AssignSkill(skill, Proficiency.Expert));
        Assert.Throws<InvalidOperationException>(() => member.AssignSkill(alternate, Proficiency.Expert));
        Assert.Same(original, Assert.Single(member.Skills));
        Assert.Same(original, Assert.Single(skill.TeamMembers));
        Assert.Empty(alternate.TeamMembers);
        Assert.Equal(Proficiency.Beginner, original.Proficiency);
    }

    /// <summary>Repeating a change cannot make stale history look more recent.</summary>
    [Fact]
    public void Unchanged_proficiency_and_repeated_archive_keep_their_timestamps()
    {
        var member = new TeamMember("Member");
        var link = member.AssignSkill(new Skill("SQL", SkillCategory.Technical), Proficiency.Expert);
        var assigned = link.LastUpdatedAt;
        link.UpdateProficiency(Proficiency.Expert);
        Assert.Equal(assigned, link.LastUpdatedAt);
        Assert.Equal(assigned, member.UpdatedAt);

        member.Archive();
        var archived = member.UpdatedAt;
        Assert.True(archived > assigned);
        Assert.Equal(archived, member.ArchivedAt);
        Assert.Equal(TimeSpan.Zero, member.ArchivedAt?.Offset);
        member.Archive();
        Assert.Equal(archived, member.UpdatedAt);
        Assert.Equal(archived, member.ArchivedAt);
        Assert.Equal(assigned, link.LastUpdatedAt);
    }

    /// <summary>A previously loaded assignment cannot be used to change an archived profile.</summary>
    [Fact]
    public void Archiving_protects_existing_levels_and_prevents_new_assignments()
    {
        var member = new TeamMember("Member");
        var link = member.AssignSkill(new Skill("SQL", SkillCategory.Technical), Proficiency.Beginner);
        var other = new Skill("Orders", SkillCategory.DomainKnowledge);
        var assigned = link.LastUpdatedAt;
        member.Archive();
        var archived = member.UpdatedAt;

        Assert.Throws<InvalidOperationException>(() => link.UpdateProficiency(Proficiency.Expert));
        Assert.Throws<InvalidOperationException>(() => member.AssignSkill(other, Proficiency.Intermediate));

        Assert.Equal(archived, member.UpdatedAt);
        Assert.Same(link, Assert.Single(member.Skills));
        Assert.Equal(assigned, link.LastUpdatedAt);
        Assert.Equal(Proficiency.Beginner, link.Proficiency);
        Assert.Empty(other.TeamMembers);
    }

    /// <summary>An invalid level cannot create a partial link or corrupt an existing one.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void Invalid_proficiency_does_not_mutate_the_graph(int value)
    {
        var member = new TeamMember("Member");
        var skill = new Skill("SQL", SkillCategory.Technical);

        Assert.Throws<ArgumentOutOfRangeException>(() => member.AssignSkill(skill, (Proficiency)value));
        Assert.Empty(member.Skills);
        Assert.Empty(skill.TeamMembers);
        var link = member.AssignSkill(skill, Proficiency.Beginner);
        var originalTime = link.LastUpdatedAt;
        Assert.Throws<ArgumentOutOfRangeException>(() => link.UpdateProficiency((Proficiency)value));
        Assert.Equal(Proficiency.Beginner, link.Proficiency);
        Assert.Equal(originalTime, link.LastUpdatedAt);
        Assert.Equal(originalTime, member.UpdatedAt);
    }

    /// <summary>Changes to one assignment do not affect another member or the shared skill.</summary>
    [Fact]
    public void Updating_a_level_and_archiving_keep_the_history()
    {
        var first = new TeamMember("Member A");
        var second = new TeamMember("Member B");
        var created = first.CreatedAt;
        var skill = new Skill("SQL", SkillCategory.Technical);
        var link = first.AssignSkill(skill, Proficiency.Beginner);
        var other = second.AssignSkill(skill, Proficiency.Intermediate);
        var assigned = link.LastUpdatedAt;

        link.UpdateProficiency(Proficiency.Expert);
        Assert.Equal(Proficiency.Expert, link.Proficiency);
        Assert.True(link.LastUpdatedAt > assigned);
        Assert.Equal(link.LastUpdatedAt, first.UpdatedAt);
        Assert.Equal(other.LastUpdatedAt, second.UpdatedAt);
        Assert.Equal(Proficiency.Intermediate, other.Proficiency);
        first.Archive();
        Assert.True(first.IsArchived);
        Assert.True(first.UpdatedAt >= link.LastUpdatedAt);
        Assert.Equal(created, first.CreatedAt);
        Assert.Same(link, Assert.Single(first.Skills));
        Assert.Equal(2, skill.TeamMembers.Count);
        Assert.False(second.IsArchived);
    }
}
