using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Models;
using Skillscape.Data.Context;

namespace Skillscape.Data.Repositories;

/// <summary>Projects active profiles and their skills using one short-lived context per directory read.</summary>
public sealed class TeamDirectoryReader(IDbContextFactory<AppDbContext> contexts) : ITeamDirectoryReader
{
    private static readonly Func<AppDbContext, IAsyncEnumerable<string>> ActiveSkillNames = EF.CompileAsyncQuery(
        (AppDbContext db) => db.Skills.Where(skill => skill.TeamMembers.Any())
            .OrderBy(skill => skill.Name)
            .Select(skill => skill.DisplayName));

    /// <summary>Compiles the directory's skill filter query without reading or caching any rows.</summary>
    public static void PrepareSkillQuery(AppDbContext db) => _ = ActiveSkillNames(db);

    /// <inheritdoc />
    public async Task<DirectoryResult> ReadAsync(DirectoryQuery query, CancellationToken cancellationToken = default)
    {
        // SQLite executes reads synchronously. Let the caller render while this operation runs.
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        await db.Database.OpenConnectionAsync(cancellationToken);
        // SQLite's default transaction reserves the writer slot even for a SELECT.
        // Only the provider's deferred overload lets the first read establish the snapshot.
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        await using var snapshot = connection.BeginTransaction(deferred: true);
        await using var transaction = await db.Database.UseTransactionAsync(snapshot, cancellationToken);
        var result = await ReadPageAsync(db, query, cancellationToken);
        await snapshot.CommitAsync(cancellationToken);
        return result;
    }

    private static async Task<DirectoryResult> ReadPageAsync(
        AppDbContext db, DirectoryQuery query, CancellationToken cancellationToken)
    {
        var candidates = query.SelectedSkill is null
            ? await db.TeamMembers.Select(query.Candidate).ToListAsync(cancellationToken)
            : await db.TeamMemberSkills.Where(query.MatchesSkill)
                .OrderByDescending(link => link.Proficiency)
                .Select(query.SkillCandidate).ToListAsync(cancellationToken);
        // An exact search only reads holders. Distinguish no matches from an empty team.
        var activeCount = query.SelectedSkill is null ? candidates.Count : await db.TeamMembers.CountAsync(cancellationToken);
        var skills = await ActiveSkillNames(db).ToListAsync(cancellationToken);
        var page = query.SelectPage(candidates, skills, activeCount);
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
        return query.WithSkills(page, rows.ToLookup(row => row.TeamMemberId, row => row.Skill));
    }
}
