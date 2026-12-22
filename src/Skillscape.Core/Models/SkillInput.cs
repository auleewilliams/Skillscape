using Skillscape.Core.Enums;

namespace Skillscape.Core.Models;

/// <summary>Details proposed for a shared skill and the member's own proficiency in it.</summary>
/// <param name="DisplayName">Entered spelling, normalized for catalog lookup.</param>
/// <param name="Category">Category to use when creating a new skill.</param>
/// <param name="Proficiency">Level to record on this member's assignment.</param>
/// <param name="BusinessApplication">Optional application for a new domain knowledge skill.</param>
public sealed record SkillInput(string DisplayName, SkillCategory Category, Proficiency Proficiency,
    string? BusinessApplication = null);
