using Skillscape.Core.Enums;

namespace Skillscape.Web.Components.Directory;

/// <summary>Remembers a viewer's directory controls across navigation within one Blazor circuit.</summary>
public sealed class DirectoryState
{
    /// <summary>Text entered in the directory search.</summary>
    public string? Search { get; set; }

    /// <summary>Exact skill selection, or null for all skills.</summary>
    public string? Skill { get; set; }

    /// <summary>Proficiency for the exact skill, or null to include all levels.</summary>
    public Proficiency? Level { get; set; }

    /// <summary>Visible skill category, or null for both.</summary>
    public SkillCategory? Category { get; set; }

    /// <summary>One-based page, clamped to the available results on each read.</summary>
    public int Page { get; set; } = 1;

    /// <summary>Start over with the whole directory or everyone holding one skill.</summary>
    public void Reset(string? skill = null)
    {
        Search = null;
        Skill = skill;
        Level = null;
        Category = null;
        Page = 1;
    }
}
