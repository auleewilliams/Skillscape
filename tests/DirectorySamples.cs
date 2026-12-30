using Skillscape.Core.Entities;
using Skillscape.Core.Models;

namespace Skillscape.Tests;

/// <summary>Exercises the same Core projection in memory in unit and component tests.</summary>
internal static class DirectorySamples
{
    internal static TeamMember Member(string name, params DirectorySkill[] skills) => Member(name, null, null, skills);

    internal static TeamMember Member(string name, string? role, string? department, params DirectorySkill[] skills)
    {
        var member = new TeamMember(name, role, department);
        foreach (var skill in skills)
        {
            member.AssignSkill(new Skill(skill.DisplayName, skill.Category, skill.BusinessApplication), skill.Proficiency);
        }

        return member;
    }

    internal static TeamMember Archived(string name, params DirectorySkill[] skills)
    {
        var member = Member(name, skills);
        member.Archive();
        return member;
    }

    internal static DirectoryResult Execute(DirectoryQuery query, params TeamMember[] members)
    {
        var active = members.Where(member => !member.IsArchived).ToArray();
        var assignments = active.SelectMany(member => member.Skills).ToArray();
        var matches = assignments.Select(link => link.Skill).Where(query.MatchesSearch.Compile())
            .Select(skill => skill.Id).ToArray().AsQueryable();
        var candidates = query.SelectedSkill is null
            ? members.Select(query.Candidate(matches).Compile()).ToArray()
            : members.SelectMany(member => member.Skills).Where(query.MatchesSkill.Compile())
                .Select(query.SkillCandidate(matches).Compile()).ToArray();
        var names = assignments.Select(link => link.Skill.DisplayName).Distinct().Order().ToArray();
        var page = query.SelectPage(candidates, names, active.Length);
        var skills = assignments.Where(link => query.Category is null || link.Skill.Category == query.Category)
            .ToLookup(link => link.TeamMemberId, link => new DirectorySkill(link.Skill.Name, link.Skill.DisplayName,
                link.Skill.Category, link.Proficiency, link.Skill.BusinessApplication));
        return query.WithSkills(page, skills);
    }
}
