using Skillscape.Core.Entities;
using Skillscape.Core.Enums;

namespace Skillscape.Core.Tests.Entities;

/// <summary>Checks the shared skill catalog's matching key and category rules.</summary>
public class SkillTests
{
    /// <summary>Persisted enum numbers define the only categories and the search ranking.</summary>
    [Fact]
    public void Category_and_proficiency_ordinals_are_stable()
    {
        Assert.Equal([SkillCategory.Technical, SkillCategory.DomainKnowledge], Enum.GetValues<SkillCategory>());
        Assert.Equal([1, 2], Enum.GetValues<SkillCategory>().Select(value => (int)value));
        Assert.Equal([Proficiency.Beginner, Proficiency.Intermediate, Proficiency.Expert], Enum.GetValues<Proficiency>());
        Assert.Equal([1, 2, 3], Enum.GetValues<Proficiency>().Select(value => (int)value));
    }

    /// <summary>Display casing is independent of the invariant, trimmed lookup key.</summary>
    [Theory]
    [InlineData("  C#\t", "C#", "c#")]
    [InlineData("JavaScript", "JavaScript", "javascript")]
    [InlineData(" ÉQUIPE API ", "ÉQUIPE API", "équipe api")]
    public void Skill_preserves_the_first_spelling_and_normalizes_the_key(string input, string display, string key)
    {
        var skill = new Skill(input, SkillCategory.Technical);

        Assert.NotEqual(Guid.Empty, skill.Id);
        Assert.Equal(display, skill.DisplayName);
        Assert.Equal(key, skill.Name);
        Assert.Equal(key, Skill.NormalizeName(input));
        Assert.Equal(SkillCategory.Technical, skill.Category);
        Assert.Null(skill.BusinessApplication);
        Assert.Empty(skill.TeamMembers);
        Assert.NotEqual(default, skill.CreatedAt);
        Assert.Equal(TimeSpan.Zero, skill.CreatedAt.Offset);
    }

    /// <summary>Required and optional fields share the documented length limit.</summary>
    [Fact]
    public void Text_limits_apply_to_trimmed_values()
    {
        var limit = new string('A', 200);
        var tooLong = limit + "X";
        var skill = new Skill($" {limit} ", SkillCategory.DomainKnowledge, limit);
        Assert.Equal(limit, skill.DisplayName);
        Assert.Equal(limit, skill.BusinessApplication);
        Assert.Throws<ArgumentException>(() => new Skill(tooLong, SkillCategory.Technical));
        Assert.Throws<ArgumentException>(() => new Skill("Orders", SkillCategory.DomainKnowledge, tooLong));
    }

    /// <summary>Whitespace alone cannot identify a catalog entry.</summary>
    [Theory]
    [InlineData("")]
    [InlineData(" \t\n")]
    public void Blank_skills_are_invalid(string input)
    {
        Assert.Throws<ArgumentException>(() => new Skill(input, SkillCategory.Technical));
        Assert.Throws<ArgumentException>(() => Skill.NormalizeName(input));
    }

    /// <summary>Invalid numeric categories must be caught before a database operation.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void Unknown_categories_are_invalid(int category)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Skill("Orders", (SkillCategory)category));
    }

    /// <summary>Business applications qualify domain knowledge only.</summary>
    [Fact]
    public void Business_application_is_optional_and_limited_to_domain_knowledge()
    {
        var skill = new Skill("Orders", SkillCategory.DomainKnowledge, "  Sample ERP ");
        Assert.Equal("Sample ERP", skill.BusinessApplication);
        Assert.Null(new Skill("Orders", SkillCategory.DomainKnowledge, "  ").BusinessApplication);
        Assert.Null(new Skill("C#", SkillCategory.Technical, "  ").BusinessApplication);
        Assert.Throws<ArgumentException>(() => new Skill("C#", SkillCategory.Technical, "Sample ERP"));
    }
}
