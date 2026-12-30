#:project ../../../src/Skillscape.Data/Skillscape.Data.csproj
#:property PublishAot=false

using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Models;
using Skillscape.Core.Services;
using Skillscape.Data.Context;
using Skillscape.Data.Repositories;

// T062 uses the same service calls and page size as TeamDirectory. Never open the app database.
const int memberCount = 500;
const int skillsPerMember = 20;
const int catalogSize = 100;
const int pageSize = 12;
const int repetitions = 30;
const double queryLimitMs = 50;
var scratch = Directory.CreateTempSubdirectory("skillscape-profile-");
try
{
    var connection = new SqliteConnectionStringBuilder
    {
        DataSource = Path.Combine(scratch.FullName, "directory.db"),
        Pooling = false
    };
    await using (var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection.ToString()).Options))
    {
        await db.Database.MigrateAsync();
        await PopulateAsync(db);
        TeamDirectoryReader.PrepareSkillQuery(db);
    }

    // Reads are sequential. Time each command through disposal of its reader, including row materialization.
    var commands = new List<double>();
    var timer = new Stopwatch();
    var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection.ToString())
        .LogTo((id, _) => id == RelationalEventId.CommandExecuting || id == RelationalEventId.DataReaderDisposing,
            data =>
            {
                if (data.EventId == RelationalEventId.CommandExecuting)
                {
                    timer.Restart();
                }
                else
                {
                    commands.Add(timer.Elapsed.TotalMilliseconds);
                }
            }).Options;
    var factory = new ContextFactory(options);
    var directory = new TeamDirectoryReader(factory);
    var members = new TeamMemberService(directory, new MemberProfileStore(factory));
    var skills = new SkillService(new SkillCatalog(factory), directory);

    Console.WriteLine($"{memberCount} active members, {memberCount * skillsPerMember} assignments, {repetitions} repeats (milliseconds)");
    Console.WriteLine("Operation     Matches  First call  Repeat p95  Repeat max  Slowest SQL  Max SQL sum");
    await MeasureAsync("Directory", memberCount, () => members.BrowseAsync(pageSize: pageSize));
    await MeasureAsync("Name", 10, () => members.BrowseAsync("member 04", pageSize: pageSize));
    await MeasureAsync("Application", 100, () => members.BrowseAsync("erp 050", pageSize: pageSize));
    await MeasureAsync("Category", 345, () => members.BrowseAsync(category: SkillCategory.Technical, pageSize: pageSize));
    await MeasureAsync("Skill", 100, () => skills.FindMembersBySkillAsync("Skill 010", pageSize: pageSize));
    await MeasureAsync("Skill level", 33, () =>
        skills.FindMembersBySkillAsync("Skill 010", pageSize: pageSize, level: Proficiency.Expert));

    async Task MeasureAsync(string label, int expected, Func<Task<DirectoryResult>> read)
    {
        var slowestCommand = 0d;
        var slowestSum = 0d;
        var elapsed = new double[repetitions + 1];
        for (var i = 0; i < elapsed.Length; i++)
        {
            commands.Clear();
            var start = Stopwatch.GetTimestamp();
            var page = await read();
            elapsed[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (page.ActiveCount != memberCount || page.MatchCount != expected ||
                page.Members.Count != Math.Min(expected, pageSize) || page.Members.Any(m => m.Skills.Count == 0) ||
                commands.Count == 0)
            {
                throw new InvalidOperationException($"{label} did not read the expected page from SQLite.");
            }

            slowestCommand = Math.Max(slowestCommand, commands.Max());
            slowestSum = Math.Max(slowestSum, commands.Sum());
        }

        var repeated = elapsed.Skip(1).Order().ToArray();
        var p95 = repeated[(int)Math.Ceiling(repetitions * 0.95) - 1];
        Console.WriteLine($"{label,-12} {expected,8} {elapsed[0],11:F2} {p95,11:F2} {repeated[^1],11:F2} {slowestCommand,12:F2} {slowestSum,12:F2}");
        if (slowestCommand >= queryLimitMs)
        {
            Console.Error.WriteLine($"{label} exceeded the {queryLimitMs} ms database query target.");
            Environment.ExitCode = 1;
        }
    }
}
finally
{
    scratch.Delete(recursive: true);
}

static async Task PopulateAsync(AppDbContext db)
{
    // Sliding windows give each skill 100 holders and each category 345 holders.
    var catalog = Enumerable.Range(0, catalogSize).Select(i => i < catalogSize / 2
        ? new Skill($"Skill {i:D3}", SkillCategory.Technical)
        : new Skill($"Skill {i:D3}", SkillCategory.DomainKnowledge, $"Example ERP {i:D3}")).ToArray();
    var levels = Enum.GetValues<Proficiency>();
    for (var i = 0; i < memberCount; i++)
    {
        var member = new TeamMember($"Member {i:D3}", "Example role", "Example department");
        for (var j = 0; j < skillsPerMember; j++)
        {
            member.AssignSkill(catalog[(i + j) % catalog.Length], levels[(2 * i + j) % levels.Length]);
        }

        db.TeamMembers.Add(member);
    }

    await db.SaveChangesAsync();
    if (await db.TeamMemberSkills.CountAsync() != memberCount * skillsPerMember)
    {
        throw new InvalidOperationException("Unexpected number of stored assignments.");
    }
}

file sealed class ContextFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext() => new(options);
}
