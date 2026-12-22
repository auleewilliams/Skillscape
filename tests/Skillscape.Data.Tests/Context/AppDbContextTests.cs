using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Services;
using Skillscape.Data.Context;
using Skillscape.Data.Repositories;

namespace Skillscape.Data.Tests.Context;

/// <summary>Checks the directory model against a fresh SQLite database per test.</summary>
public sealed class AppDbContextTests : IAsyncLifetime
{
    private const int SqliteConstraint = 19;
    private readonly AppDbContext _db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite("Data Source=:memory:;Foreign Keys=True")
        .Options);

    /// <summary>Keeps the in-memory database open across reads and writes.</summary>
    public async Task InitializeAsync()
    {
        await _db.Database.OpenConnectionAsync();
        await _db.Database.MigrateAsync();
    }

    /// <summary>Disposes this test's isolated database.</summary>
    public Task DisposeAsync() => _db.DisposeAsync().AsTask();

    /// <summary>Preparing selector and card queries must not touch the database.</summary>
    [Fact]
    public async Task Preparing_skill_query_does_not_open_a_database()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var opened = false;
        connection.StateChange += (_, change) => opened |= change.CurrentState == System.Data.ConnectionState.Open;
        await using var startup = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection).Options);

        TeamDirectoryReader.PrepareSkillQuery(startup);

        Assert.False(opened);
    }

    /// <summary>Directory projections use a fresh context and never expose archived people or their private skills.</summary>
    [Fact]
    public async Task Directory_reads_only_active_members_with_current_assignments()
    {
        var member = new TeamMember("Example", "Analyst", "Accounts");
        var other = new TeamMember("Example");
        var archived = new TeamMember("Archived");
        var shared = new Skill(" PAYroll ", SkillCategory.DomainKnowledge, "Sample ERP");
        member.AssignSkill(shared, Proficiency.Intermediate);
        archived.AssignSkill(shared, Proficiency.Expert);
        archived.AssignSkill(new Skill("Private", SkillCategory.Technical), Proficiency.Beginner);
        archived.Archive();
        _db.TeamMembers.AddRange(member, other, archived);
        await _db.SaveChangesAsync();
        var factory = new DirectoryContextFactory(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_db.Database.GetDbConnection()).Options);
        var service = new TeamMemberService(new TeamDirectoryReader(factory), new MemberProfileStore(factory));

        var result = await service.GetActiveMembersAsync();

        Assert.Equal(2, result.Count);
        Assert.Empty(Assert.Single(result, m => m.Id == other.Id).Skills);
        var saved = Assert.Single(result, m => m.Id == member.Id);
        Assert.Equal((member.Name, member.Role, member.Department), (saved.Name, saved.Role, saved.Department));
        var skill = Assert.Single(saved.Skills);
        Assert.Equal("payroll", skill.Name);
        Assert.Equal("PAYroll", skill.DisplayName);
        Assert.Equal(SkillCategory.DomainKnowledge, skill.Category);
        Assert.Equal("Sample ERP", skill.BusinessApplication);
        Assert.Equal(Proficiency.Intermediate, skill.Proficiency);
        Assert.Throws<ObjectDisposedException>(() => factory.LastCreated!.TeamMembers);

        member.Archive();
        await _db.SaveChangesAsync();
        Assert.Equal(other.Id, Assert.Single(await service.GetActiveMembersAsync()).Id);
        Assert.Equal(3, await _db.TeamMemberSkills.IgnoreQueryFilters().CountAsync());
    }

    /// <summary>Rank and filter across the directory before loading the page's member details.</summary>
    [Fact]
    public async Task Directory_ranks_all_candidates_before_paging_and_filters_card_details()
    {
        var sql = new Skill("SQL", SkillCategory.Technical);
        var payroll = new Skill("Payroll", SkillCategory.DomainKnowledge);
        var members = new[] { new TeamMember("Alex"), new TeamMember("Blair"), new TeamMember("Zoë") };
        for (var i = 0; i < members.Length; i++)
        {
            members[i].AssignSkill(sql, (Proficiency)(i + 1));
            members[i].AssignSkill(payroll, Proficiency.Beginner);
        }
        var archived = new TeamMember("Hidden");
        archived.AssignSkill(new Skill("Hidden skill", SkillCategory.Technical), Proficiency.Expert);
        archived.Archive();
        _db.TeamMembers.AddRange(members);
        _db.TeamMembers.Add(archived);
        await _db.SaveChangesAsync();
        var factory = new DirectoryContextFactory(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_db.Database.GetDbConnection()).Options);
        var service = new TeamMemberService(new TeamDirectoryReader(factory), new MemberProfileStore(factory));

        var second = await service.BrowseAsync("sq", SkillCategory.Technical, page: 2, pageSize: 1);
        Assert.Equal(3, second.ActiveCount);
        Assert.Equal(3, second.MatchCount);
        Assert.Equal(["Payroll", "SQL"], second.SkillNames);
        var member = Assert.Single(second.Members);
        Assert.Equal("Blair", member.Name);
        Assert.Equal(Proficiency.Intermediate, Assert.Single(member.Skills).Proficiency);
        var first = await service.BrowseAsync(" ZOË ", SkillCategory.Technical, " sqL ", pageSize: 1);
        Assert.Equal("Zoë", Assert.Single(first.Members).Name);
        Assert.Equal(1, first.MatchCount);
        Assert.Empty((await service.BrowseAsync("payroll", SkillCategory.Technical)).Members);
        Assert.Empty((await service.BrowseAsync(category: SkillCategory.DomainKnowledge, skillName: "SQL")).Members);
        Assert.Equal("Zoë", Assert.Single((await service.BrowseAsync(skillName: "SQL", pageSize: 1)).Members).Name);
    }

    /// <summary>Prepared card queries must use the current page IDs, category and saved assignments.</summary>
    [Fact]
    public async Task Prepared_cards_follow_page_size_filters_and_profile_changes()
    {
        TeamDirectoryReader.PrepareSkillQuery(_db);
        var sql = new Skill("SQL", SkillCategory.Technical);
        var payroll = new Skill("Payroll", SkillCategory.DomainKnowledge);
        var members = new[] { new TeamMember("Alex"), new TeamMember("Blair"), new TeamMember("Casey") };
        foreach (var member in members)
        {
            member.AssignSkill(sql, Proficiency.Intermediate);
            member.AssignSkill(payroll, Proficiency.Beginner);
        }

        _db.TeamMembers.AddRange(members);
        await _db.SaveChangesAsync();
        var factory = new DirectoryContextFactory(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_db.Database.GetDbConnection()).Options);
        var service = new TeamMemberService(new TeamDirectoryReader(factory), new MemberProfileStore(factory));

        var first = await service.BrowseAsync(pageSize: 2);
        Assert.Equal(["Alex", "Blair"], first.Members.Select(m => m.Name));
        Assert.All(first.Members, member => Assert.Equal(2, member.Skills.Count));
        var last = await service.BrowseAsync(category: SkillCategory.DomainKnowledge, page: 2, pageSize: 2);
        var card = Assert.Single(last.Members);
        Assert.Equal("Casey", card.Name);
        Assert.Equal("Payroll", Assert.Single(card.Skills).DisplayName);

        members[0].Archive();
        members[2].Skills.Single(link => link.SkillId == sql.Id).UpdateProficiency(Proficiency.Expert);
        await _db.SaveChangesAsync();
        var updated = await service.BrowseAsync(category: SkillCategory.Technical, page: 2, pageSize: 2);
        Assert.Equal(1, updated.Page);
        Assert.Equal(["Blair", "Casey"], updated.Members.Select(m => m.Name));
        Assert.Equal(Proficiency.Expert, Assert.Single(updated.Members[1].Skills).Proficiency);
    }

    /// <summary>A read may run while a different connection has an uncommitted archive. Only committed changes are visible.</summary>
    [Fact]
    public async Task Directory_can_read_the_last_committed_profiles_while_a_writer_is_active()
    {
        var scratch = Directory.CreateTempSubdirectory("skillscape-concurrency-");
        try
        {
            var connection = new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(scratch.FullName, "profiles.db"),
                Pooling = false,
                DefaultTimeout = 1
            };
            var factory = new DirectoryContextFactory(new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connection.ToString()).Options);
            var service = new TeamMemberService(new TeamDirectoryReader(factory), new MemberProfileStore(factory));
            await using var writer = factory.CreateDbContext();
            await writer.Database.MigrateAsync();
            var member = new TeamMember("Example");
            member.AssignSkill(new Skill("SQL", SkillCategory.Technical), Proficiency.Expert);
            writer.TeamMembers.Add(member);
            await writer.SaveChangesAsync();

            await using var pending = await writer.Database.BeginTransactionAsync();
            member.Archive();
            await writer.SaveChangesAsync();
            var visible = await service.BrowseAsync("sql");
            Assert.Equal(member.Id, Assert.Single(visible.Members).Id);
            Assert.Equal("SQL", Assert.Single(visible.SkillNames));

            await pending.CommitAsync();
            var committed = await service.BrowseAsync();
            Assert.Empty(committed.Members);
            Assert.Empty(committed.SkillNames);
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }

    private sealed class DirectoryContextFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext? LastCreated { get; private set; }

        public AppDbContext CreateDbContext() => LastCreated = new AppDbContext(options);
    }

    /// <summary>The committed migrations build the current model and its lookup indexes from scratch.</summary>
    [Fact]
    public async Task Initial_migration_installs_the_directory_schema()
    {
        Assert.Contains(await _db.Database.GetAppliedMigrationsAsync(),
            migration => migration.EndsWith("_InitialCreate", StringComparison.Ordinal));
        Assert.False(_db.Database.HasPendingModelChanges());
        var indexes = await _db.Database.SqlQueryRaw<string>("""
            SELECT name AS Value FROM sqlite_schema WHERE type = 'index' AND name GLOB 'IX_*' ORDER BY name
            """).ToListAsync();

        Assert.Equal([
            "IX_Skill_Category",
            "IX_Skill_Name",
            "IX_TeamMemberSkill_Proficiency",
            "IX_TeamMemberSkill_SkillId",
            "IX_TeamMember_IsArchived",
            "IX_TeamMember_Name"
        ], indexes);
    }

    /// <summary>Upgrading a populated file uses the original archive time and leaves active profiles untouched.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddArchivedAt_preserves_history_from_the_initial_schema(bool useExportedScript)
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.MigrateAsync("InitialCreate");
        var activeId = Guid.NewGuid();
        var archivedId = Guid.NewGuid();
        var skillId = Guid.NewGuid();
        var created = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var archived = created.AddDays(1);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO TeamMember (Id, Name, IsArchived, CreatedAt, UpdatedAt) VALUES
                ({activeId}, 'Active', 0, {created}, {created}),
                ({archivedId}, 'Former', 1, {created}, {archived});
            INSERT INTO Skill (Id, Name, DisplayName, Category, CreatedAt)
                VALUES ({skillId}, 'sql', 'SQL', 1, {created});
            INSERT INTO TeamMemberSkill (TeamMemberId, SkillId, Proficiency, LastUpdatedAt)
                VALUES ({archivedId}, {skillId}, 3, {created});
            """);

        if (useExportedScript)
        {
            var script = db.GetService<IMigrator>().GenerateScript(fromMigration: "InitialCreate");
            await db.Database.ExecuteSqlRawAsync(script);
        }
        else
        {
            await db.Database.MigrateAsync();
        }

        Assert.Contains(await db.Database.GetAppliedMigrationsAsync(), id => id.EndsWith("_AddArchivedAt", StringComparison.Ordinal));
        var active = await db.TeamMembers.SingleAsync();
        Assert.Equal(activeId, active.Id);
        Assert.Null(active.ArchivedAt);
        Assert.Equal(created, active.UpdatedAt);
        var former = await db.TeamMembers.IgnoreQueryFilters().Include(m => m.Skills).SingleAsync(m => m.Id == archivedId);
        Assert.Equal(archived, former.UpdatedAt);
        Assert.Equal(archived, former.ArchivedAt);
        var assignment = Assert.Single(former.Skills);
        Assert.Equal((skillId, Proficiency.Expert, created), (assignment.SkillId, assignment.Proficiency, assignment.LastUpdatedAt));
    }

    /// <summary>Duplicate member names and separate levels for a shared skill survive a round trip.</summary>
    [Fact]
    public async Task Profiles_round_trip_with_their_own_identity_and_shared_skill()
    {
        var first = new TeamMember("Member", "Developer", "Accounts");
        var second = new TeamMember("Member");
        var skill = new Skill(" Équipe Portal ", SkillCategory.DomainKnowledge, "Sample ERP");
        var assignment = first.AssignSkill(skill, Proficiency.Beginner);
        second.AssignSkill(skill, Proficiency.Expert);
        _db.TeamMembers.AddRange(first, second);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var members = await _db.TeamMembers.Include(m => m.Skills).ThenInclude(link => link.Skill).ToListAsync();
        var saved = Assert.Single(members, m => m.Id == first.Id);
        var other = Assert.Single(members, m => m.Id == second.Id);
        Assert.Equal(saved.Name, other.Name);
        Assert.Equal(first.Role, saved.Role);
        Assert.Equal(first.Department, saved.Department);
        Assert.Null(other.Role);
        Assert.Null(other.Department);
        Assert.Equal(first.CreatedAt, saved.CreatedAt);
        Assert.Equal(first.UpdatedAt, saved.UpdatedAt);
        var link = Assert.Single(saved.Skills);
        Assert.Equal(assignment.LastUpdatedAt, link.LastUpdatedAt);
        Assert.Equal(Proficiency.Beginner, link.Proficiency);
        Assert.Equal(Proficiency.Expert, Assert.Single(other.Skills).Proficiency);
        Assert.Same(saved, link.TeamMember);
        Assert.Equal(skill.Id, link.SkillId);
        Assert.Equal("équipe portal", link.Skill.Name);
        Assert.Equal("Équipe Portal", link.Skill.DisplayName);
        Assert.Equal(SkillCategory.DomainKnowledge, link.Skill.Category);
        Assert.Equal("Sample ERP", link.Skill.BusinessApplication);
        Assert.Equal(skill.CreatedAt, link.Skill.CreatedAt);
        Assert.Equal(2, link.Skill.TeamMembers.Count);
        Assert.Equal(1, await _db.Skills.CountAsync());
    }

    /// <summary>Archives cannot leak through join queries or reverse navigation, and history remains intact.</summary>
    [Fact]
    public async Task Archiving_hides_members_and_assignments_without_deleting_them()
    {
        var active = new TeamMember("Active");
        var archived = new TeamMember("Archived");
        var skill = new Skill("SQL", SkillCategory.Technical);
        active.AssignSkill(skill, Proficiency.Intermediate);
        archived.AssignSkill(skill, Proficiency.Expert);
        _db.TeamMembers.AddRange(active, archived);
        await _db.SaveChangesAsync();
        archived.Archive();
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        Assert.Equal(active.Id, await _db.TeamMembers.Select(m => m.Id).SingleAsync());
        Assert.Equal(active.Id, await _db.TeamMemberSkills.Select(link => link.TeamMemberId).SingleAsync());
        var catalog = await _db.Skills.Include(s => s.TeamMembers).ThenInclude(link => link.TeamMember).SingleAsync();
        Assert.Equal(active.Id, Assert.Single(catalog.TeamMembers).TeamMember.Id);

        var history = await _db.TeamMembers.IgnoreQueryFilters().AsNoTracking()
            .Include(m => m.Skills).SingleAsync(m => m.Id == archived.Id);
        Assert.True(history.IsArchived);
        Assert.Equal(archived.UpdatedAt, history.UpdatedAt);
        Assert.Equal(Proficiency.Expert, Assert.Single(history.Skills).Proficiency);
        Assert.Equal(2, await _db.TeamMemberSkills.IgnoreQueryFilters().CountAsync());
    }

    /// <summary>A direct assignment edit updates the member and assignment together, preserving their identity.</summary>
    [Theory]
    [InlineData(Proficiency.Expert)]
    [InlineData(Proficiency.Intermediate)]
    public async Task Updating_proficiency_persists_the_level_and_timestamp(Proficiency finalLevel)
    {
        var member = await InsertAssignmentAsync();
        _db.ChangeTracker.Clear();
        var assignment = await _db.TeamMemberSkills.SingleAsync();

        // Returning to the original level before saving still changes the assignment timestamp.
        assignment.UpdateProficiency(Proficiency.Beginner);
        assignment.UpdateProficiency(finalLevel);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var saved = await _db.TeamMemberSkills.SingleAsync();
        Assert.Equal(member.Id, saved.TeamMemberId);
        Assert.Equal(assignment.SkillId, saved.SkillId);
        Assert.Equal(finalLevel, saved.Proficiency);
        Assert.Equal(assignment.LastUpdatedAt, saved.LastUpdatedAt);
        var profile = await _db.TeamMembers.AsNoTracking().SingleAsync();
        Assert.Equal(member.CreatedAt, profile.CreatedAt);
        Assert.True(profile.UpdatedAt > member.UpdatedAt);
        Assert.Equal(saved.LastUpdatedAt, profile.UpdatedAt);
        Assert.Equal(1, await _db.Skills.CountAsync());
    }

    /// <summary>A newer proficiency change must survive a late save from a different context.</summary>
    [Fact]
    public async Task Direct_assignment_edits_check_the_loaded_profile_version()
    {
        await InsertAssignmentAsync();
        _db.ChangeTracker.Clear();
        var pending = await _db.TeamMemberSkills.SingleAsync();
        await using var other = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_db.Database.GetDbConnection()).Options);
        var first = await other.TeamMemberSkills.SingleAsync();
        first.UpdateProficiency(Proficiency.Expert);
        await other.SaveChangesAsync();

        pending.UpdateProficiency(Proficiency.Beginner);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => _db.SaveChangesAsync());
        _db.ChangeTracker.Clear();
        var profile = await _db.TeamMembers.Include(m => m.Skills).SingleAsync();
        var saved = Assert.Single(profile.Skills);
        Assert.Equal(Proficiency.Expert, saved.Proficiency);
        Assert.Equal(first.LastUpdatedAt, saved.LastUpdatedAt);
        Assert.Equal(first.LastUpdatedAt, profile.UpdatedAt);
    }

    /// <summary>Skipping a required member read cannot bypass the profile's version and archive checks.</summary>
    [Fact]
    public async Task An_assignment_without_its_member_cannot_change_proficiency()
    {
        await InsertAssignmentAsync();
        _db.ChangeTracker.Clear();
        var assignment = await _db.Set<TeamMemberSkill>().SingleAsync();
        var version = assignment.LastUpdatedAt;

        Assert.Throws<InvalidOperationException>(() => assignment.UpdateProficiency(Proficiency.Expert));

        Assert.Equal(Proficiency.Intermediate, assignment.Proficiency);
        Assert.Equal(version, assignment.LastUpdatedAt);
        Assert.False(_db.ChangeTracker.HasChanges());
    }

    /// <summary>A pending proficiency edit cannot overwrite history after another operation archives the member.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Archive_prevents_stale_assignment_edits(bool loadThroughProfile, bool readHistoryBeforeSave)
    {
        var member = await InsertAssignmentAsync();
        _db.ChangeTracker.Clear();
        var assignment = loadThroughProfile
            ? Assert.Single((await _db.TeamMembers.Include(m => m.Skills).SingleAsync()).Skills)
            : await _db.TeamMemberSkills.SingleAsync();
        var originalTime = assignment.LastUpdatedAt;
        assignment.UpdateProficiency(Proficiency.Expert);

        await using var other = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_db.Database.GetDbConnection()).Options);
        var profile = await other.TeamMembers.SingleAsync();
        profile.Archive();
        await other.SaveChangesAsync();

        if (readHistoryBeforeSave)
        {
            await _db.TeamMembers.IgnoreQueryFilters().LoadAsync();
        }

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => _db.SaveChangesAsync());
        _db.ChangeTracker.Clear();
        var history = await _db.TeamMembers.IgnoreQueryFilters().Include(m => m.Skills).SingleAsync();
        Assert.Equal(member.Id, history.Id);
        Assert.True(history.IsArchived);
        Assert.Equal(profile.UpdatedAt, history.UpdatedAt);
        var saved = Assert.Single(history.Skills);
        Assert.Equal(Proficiency.Intermediate, saved.Proficiency);
        Assert.Equal(originalTime, saved.LastUpdatedAt);
    }

    /// <summary>The unique lookup index protects concurrent catalog inserts across categories.</summary>
    [Fact]
    public async Task Alternate_spellings_cannot_create_another_catalog_entry()
    {
        _db.Skills.Add(new Skill("JavaScript", SkillCategory.Technical));
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        _db.Skills.Add(new Skill(" javascript ", SkillCategory.DomainKnowledge));

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());

        var sqlite = Assert.IsType<SqliteException>(error.InnerException);
        Assert.Equal(SqliteConstraint, sqlite.SqliteErrorCode);
        Assert.Contains("Skill.Name", sqlite.Message);
        Assert.Equal("JavaScript", await _db.Skills.Select(s => s.DisplayName).SingleAsync());
    }

    /// <summary>A second insert must hit the composite key even when bypassing the change tracker.</summary>
    [Fact]
    public async Task Duplicate_assignments_are_rejected_by_sqlite()
    {
        await InsertAssignmentAsync();

        var error = await Assert.ThrowsAsync<SqliteException>(() =>
            _db.Database.ExecuteSqlRawAsync("INSERT INTO TeamMemberSkill SELECT * FROM TeamMemberSkill"));

        Assert.Equal(SqliteConstraint, error.SqliteErrorCode);
        Assert.Contains("TeamMemberSkill.TeamMemberId, TeamMemberSkill.SkillId", error.Message);
        Assert.Equal(1, await _db.TeamMemberSkills.CountAsync());
    }

    /// <summary>Archiving does not free the referenced skill for deletion.</summary>
    [Fact]
    public async Task A_referenced_skill_cannot_be_deleted_even_after_archiving()
    {
        var member = await InsertAssignmentAsync();
        member.Archive();
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var error = await Assert.ThrowsAsync<SqliteException>(() => _db.Skills.ExecuteDeleteAsync());

        Assert.Equal(SqliteConstraint, error.SqliteErrorCode);
        Assert.Contains("FOREIGN KEY", error.Message);
        Assert.Equal(1, await _db.TeamMemberSkills.IgnoreQueryFilters().CountAsync());
    }

    /// <summary>Exercise the physical FK cascade on synthetic data, independently of application archiving.</summary>
    [Fact]
    public async Task Physical_member_delete_cascades_only_to_assignments()
    {
        await InsertAssignmentAsync();
        _db.ChangeTracker.Clear();

        Assert.Equal(1, await _db.TeamMembers.ExecuteDeleteAsync());

        Assert.False(await _db.TeamMemberSkills.IgnoreQueryFilters().AnyAsync());
        Assert.Equal(1, await _db.Skills.CountAsync());
    }

    /// <summary>SQLite backs up Core validation even for writes that bypass the domain.</summary>
    [Theory]
    [InlineData("UPDATE TeamMember SET Name = '   '")]
    [InlineData("UPDATE TeamMember SET Name = hex(zeroblob(101))")]
    [InlineData("UPDATE TeamMember SET Role = printf('%201s', 'x')")]
    [InlineData("UPDATE TeamMember SET Department = printf('%201s', 'x')")]
    [InlineData("UPDATE TeamMember SET IsArchived = 2")]
    [InlineData("UPDATE Skill SET DisplayName = ''")]
    [InlineData("UPDATE Skill SET DisplayName = hex(zeroblob(101))")]
    [InlineData("UPDATE Skill SET Name = 'UPPER'")]
    [InlineData("UPDATE Skill SET Name = ' sql '")]
    [InlineData("UPDATE Skill SET Name = hex(zeroblob(101))")]
    [InlineData("UPDATE Skill SET BusinessApplication = 'Sample ERP'")]
    [InlineData("UPDATE Skill SET Category = 2, BusinessApplication = hex(zeroblob(101))")]
    [InlineData("UPDATE Skill SET Category = 3")]
    [InlineData("UPDATE TeamMemberSkill SET Proficiency = 0")]
    [InlineData("UPDATE TeamMemberSkill SET Proficiency = 4")]
    public async Task Invalid_rows_fail_database_checks(string sql)
    {
        await InsertAssignmentAsync();

        var error = await Assert.ThrowsAsync<SqliteException>(() => _db.Database.ExecuteSqlRawAsync(sql));

        Assert.Equal(SqliteConstraint, error.SqliteErrorCode);
        Assert.Contains("CHECK constraint failed", error.Message);
    }

    private async Task<TeamMember> InsertAssignmentAsync()
    {
        var member = new TeamMember("Member");
        member.AssignSkill(new Skill("SQL", SkillCategory.Technical), Proficiency.Intermediate);
        _db.TeamMembers.Add(member);
        await _db.SaveChangesAsync();
        return member;
    }
}
