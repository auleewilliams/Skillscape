using Skillscape.Core.Enums;

namespace Skillscape.Core.Models;

/// <summary>Details proposed for a shared skill and the member's own proficiency in it.</summary>
public sealed record SkillInput(string DisplayName, SkillCategory Category, Proficiency Proficiency,
    string? BusinessApplication = null);
