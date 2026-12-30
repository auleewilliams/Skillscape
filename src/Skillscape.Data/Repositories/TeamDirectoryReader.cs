using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Skillscape.Core.Enums;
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

    private sealed record CardSkill(Guid MemberId, DirectorySkill Skill);

    private static readonly Func<AppDbContext, Guid[], SkillCategory?, IAsyncEnumerable<CardSkill>> CardSkills =
        EF.CompileAsyncQuery((AppDbContext db, Guid[] ids, SkillCategory? category) =>
            db.TeamMemberSkills.Where(link => ids.Contains(link.TeamMemberId) &&
                (category == null || link.Skill.Category == category))
            .Select(link => new CardSkill(link.TeamMemberId, new DirectorySkill(
                link.Skill.Name, link.Skill.DisplayName, link.Skill.Category, link.Proficiency, link.Skill.BusinessApplication))));

    /// <summary>Compiles the skill selector and card projections without reading or caching any rows.</summary>
    public static void PrepareSkillQuery(AppDbContext db)
    {
        _ = ActiveSkillNames(db);
        _ = CardSkills(db, [], null);
    }

    /// <inheritdoc />
    public async Task<DirectoryResult> ReadAsync(DirectoryQuery query, CancellationToken cancellationToken = default)
    {
        // SQLite executes reads synchronously. Let the caller render while this operation runs.
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        await db.Database.OpenConnectionAsync(cancellationToken);
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        // SQLite lower() folds only ASCII. Application names keep their original spelling.
        connection.CreateFunction<string?, string?, bool>(nameof(DirectoryQuery.ContainsText),
            DirectoryQuery.ContainsText, isDeterministic: true);
        // SQLite's default transaction reserves the writer slot even for a SELECT.
        // Only the provider's deferred overload lets the first read establish the snapshot.
        await using var snapshot = connection.BeginTransaction(deferred: true);
        await using var transaction = await db.Database.UseTransactionAsync(snapshot, cancellationToken);
        var result = await ReadPageAsync(db, query, cancellationToken);
        await snapshot.CommitAsync(cancellationToken);
        return result;
    }

    private static async Task<DirectoryResult> ReadPageAsync(
        AppDbContext db, DirectoryQuery query, CancellationToken cancellationToken)
    {
        var matches = db.Skills.Where(query.MatchesSearch).Select(skill => skill.Id);
        var candidates = query.SelectedSkill is null
            ? await db.TeamMembers.Select(query.Candidate(matches)).ToListAsync(cancellationToken)
            : await db.TeamMemberSkills.Where(query.MatchesSkill)
                .OrderByDescending(link => link.Proficiency)
                .Select(query.SkillCandidate(matches)).ToListAsync(cancellationToken);
        // An exact search only reads holders. Distinguish no matches from an empty team.
        var activeCount = query.SelectedSkill is null ? candidates.Count : await db.TeamMembers.CountAsync(cancellationToken);
        var skills = await ActiveSkillNames(db).ToListAsync(cancellationToken);
        var page = query.SelectPage(candidates, skills, activeCount);
        if (page.Members.Count == 0)
        {
            return page;
        }

        var ids = page.Members.Select(member => member.Id).ToArray();
        var rows = await CardSkills(db, ids, query.Category).ToListAsync(cancellationToken);
        return query.WithSkills(page, rows.ToLookup(row => row.MemberId, row => row.Skill));
    }
}
