using Microsoft.EntityFrameworkCore;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Models;
using Skillscape.Data.Context;

namespace Skillscape.Data.Repositories;

/// <summary>Projects active profiles and their skills using one short-lived context per directory read.</summary>
public sealed class TeamDirectoryReader(IDbContextFactory<AppDbContext> contexts) : ITeamDirectoryReader
{
    /// <inheritdoc />
    public async Task<DirectoryResult> ReadAsync(DirectoryQuery query, CancellationToken cancellationToken = default)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var candidates = await db.TeamMembers.Select(query.Candidate).ToListAsync(cancellationToken);
        var skills = await db.Skills.Where(skill => skill.TeamMembers.Any())
            .OrderBy(skill => skill.Name)
            .Select(skill => skill.DisplayName)
            .ToListAsync(cancellationToken);
        var page = query.SelectPage(candidates, skills);
        if (page.Members.Count == 0)
        {
            return page;
        }

        var ids = page.Members.Select(member => member.Id).ToArray();
        var assignments = db.TeamMemberSkills.Where(link => ids.Contains(link.TeamMemberId));
        if (query.Category.HasValue)
        {
            assignments = assignments.Where(link => link.Skill.Category == query.Category);
        }

        var rows = await assignments.Select(link => new
        {
            link.TeamMemberId,
            Skill = new DirectorySkill(link.Skill.Name, link.Skill.DisplayName, link.Skill.Category,
                link.Proficiency, link.Skill.BusinessApplication)
        }).ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var byMember = rows.ToLookup(row => row.TeamMemberId, row => row.Skill);
        return page with
        {
            Members = page.Members.Select(member => member with { Skills = byMember[member.Id].ToArray() }).ToArray()
        };
    }
}
