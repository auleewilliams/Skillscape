using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Models;

namespace Skillscape.Web.Components.Skills;

/// <summary>One editable row, kept separate from the saved profile until submission.</summary>
public sealed class SkillDraft
{
    /// <summary>The typed name or the original spelling of a selected skill.</summary>
    public string Name { get; set; } = "";

    /// <summary>The category proposed for a new skill.</summary>
    public SkillCategory Category { get; set; } = SkillCategory.Technical;

    /// <summary>The member's own level for this assignment.</summary>
    public Proficiency Proficiency { get; set; } = Proficiency.Beginner;

    /// <summary>Optional application for domain knowledge.</summary>
    public string? BusinessApplication { get; set; }

    /// <summary>Selected catalog details are shared across members and cannot be edited here.</summary>
    public bool IsExisting { get; private set; }

    /// <summary>Current validation feedback for this row.</summary>
    public string? Error { get; set; }

    /// <summary>Shared details that replaced the member's entry and still need their review.</summary>
    public string? Notice { get; private set; }

    internal bool FocusRequested { get; set; }

    /// <summary>Use a catalog entry without changing the member's chosen proficiency.</summary>
    public void Select(Skill skill)
    {
        Name = skill.DisplayName;
        Category = skill.Category;
        BusinessApplication = skill.BusinessApplication;
        IsExisting = true;
        Error = null;
    }

    /// <summary>Replace conflicting details with the shared ones and explain the change before the next save.</summary>
    internal void ReviewSharedDetails(Skill skill)
    {
        Select(skill);
        var category = skill.Category == SkillCategory.Technical ? "Technical" : "Domain Knowledge";
        var application = skill.BusinessApplication is { } name ? $" for {name}" : null;
        Notice = $"{skill.DisplayName} is already in the shared skill list as {category}{application}. " +
            "Save to use these details, or remove this row and add the skill under a different name.";
    }

    internal SkillInput ToInput() => new(Name, Category, Proficiency, BusinessApplication);
}
