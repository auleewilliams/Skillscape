using Microsoft.EntityFrameworkCore;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Models;
using Skillscape.Data.Context;

namespace Skillscape.Data.Repositories;

/// <summary>Projects active profiles and their skills using one short-lived context per directory read.</summary>
public sealed class TeamDirectoryReader(IDbContextFactory<AppDbContext> contexts) : ITeamDirectoryReader
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<DirectoryMember>> ReadAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        return await db.TeamMembers.AsNoTracking()
            .Select(member => new DirectoryMember(
                member.Id,
                member.Name,
                member.Role,
                member.Department,
                member.Skills.Select(link => new DirectorySkill(
                    link.Skill.Name,
                    link.Skill.DisplayName,
                    link.Skill.Category,
                    link.Proficiency,
                    link.Skill.BusinessApplication)).ToList(),
                member.IsArchived))
            .ToListAsync(cancellationToken);
    }
}
