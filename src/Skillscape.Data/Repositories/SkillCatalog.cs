using Microsoft.EntityFrameworkCore;
using Skillscape.Core.Entities;
using Skillscape.Core.Interfaces;
using Skillscape.Data.Context;

namespace Skillscape.Data.Repositories;

/// <summary>Resolves catalog names independently of assignment visibility.</summary>
public sealed class SkillCatalog(IDbContextFactory<AppDbContext> contexts) : ISkillCatalog
{
    /// <inheritdoc />
    public async Task<Skill> FindOrCreateAsync(Skill candidate, CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        // Reserve SQLite's writer slot before lookup so a competing insert cannot race this one.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var existing = await db.Skills.SingleOrDefaultAsync(s => s.Name == candidate.Name, cancellationToken);
        if (existing is null)
        {
            db.Skills.Add(candidate);
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return existing ?? candidate;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Skill>> FindByPrefixAsync(string normalizedPrefix, int limit, CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        return await db.Skills.AsNoTracking()
            .Where(skill => skill.Name.StartsWith(normalizedPrefix) && skill.TeamMembers.Any())
            .OrderBy(skill => skill.Name)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }
}
