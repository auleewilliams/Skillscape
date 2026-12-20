using Microsoft.EntityFrameworkCore;
using Skillscape.Core.Entities;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Models;
using Skillscape.Data.Context;

namespace Skillscape.Data.Repositories;

/// <summary>Loads and persists one active member's profile per context.</summary>
public sealed class MemberProfileStore(IDbContextFactory<AppDbContext> contexts) : IMemberProfileStore
{
    /// <inheritdoc />
    public async Task<TeamMember?> FindAsync(Guid memberId, CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        return await Profiles(db).AsNoTracking().SingleOrDefaultAsync(m => m.Id == memberId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<TeamMember> SaveAsync(ProfileChange change, CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        // Serialize the version check and catalog lookup with other SQLite writers, never with user input.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var current = change.MemberId is Guid id
            ? await Profiles(db).SingleOrDefaultAsync(m => m.Id == id, cancellationToken)
            : null;
        var names = change.SkillNames.ToArray();
        var catalog = names.Length == 0 ? new Dictionary<string, Skill>() :
            await db.Skills.Where(skill => names.Contains(skill.Name)).ToDictionaryAsync(skill => skill.Name, cancellationToken);

        var member = change.Apply(current, catalog);
        if (change.MemberId is null)
        {
            db.TeamMembers.Add(member);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return member;
    }

    private static IQueryable<TeamMember> Profiles(AppDbContext db)
        => db.TeamMembers.Include(member => member.Skills).ThenInclude(link => link.Skill);
}
