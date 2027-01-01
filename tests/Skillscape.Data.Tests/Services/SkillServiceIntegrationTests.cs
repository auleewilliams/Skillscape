using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Models;
using Skillscape.Core.Services;
using Skillscape.Data.Context;
using Skillscape.Data.Repositories;

namespace Skillscape.Data.Tests.Services;

/// <summary>Real transactions and fresh contexts against a migrated database per test.</summary>
public sealed class SkillServiceIntegrationTests : IAsyncLifetime
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("skillscape-profiles-");
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly TeamMemberService _members;
    private readonly SkillService _skills;
    private static readonly SkillInput Sql = new("SQL", SkillCategory.Technical, Proficiency.Beginner);

    /// <summary>Give each operation an independent connection to this test's file.</summary>
    public SkillServiceIntegrationTests()
    {
        var connection = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(_directory.FullName, "members.db"),
            Pooling = false
        };
        _factory = new ContextFactory(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection.ToString()).Options);
        _members = new TeamMemberService(new TeamDirectoryReader(_factory), new MemberProfileStore(_factory));
        _skills = new SkillService(new SkillCatalog(_factory), new TeamDirectoryReader(_factory));
    }

    /// <summary>Use the application's migrations, including its unique key and foreign keys.</summary>
    public async Task InitializeAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        await db.Database.MigrateAsync();
    }

    /// <summary>Only discard the synthetic database created for this test.</summary>
    public Task DisposeAsync()
    {
        _directory.Delete(recursive: true);
        return Task.CompletedTask;
    }

    /// <summary>SQLite must find literal Unicode application text with or without an exact skill filter.</summary>
    [Fact]
    public async Task Directory_text_search_matches_profile_details_and_applications_before_paging()
    {
        var billing = new SkillInput("Billing", SkillCategory.DomainKnowledge, Proficiency.Beginner, "Équipe_100%");
        var analyst = await _members.AddMemberAsync("Alex", "Analyst", "Business", [Sql, billing]);
        var lead = await _members.AddMemberAsync("Zoe", "Team lead", "Business",
            [Sql, billing with { Proficiency = Proficiency.Expert }]);
        var former = await _members.AddMemberAsync("Former", "Analyst", "Business", [Sql, billing]);
        await _members.ArchiveMemberAsync(former.Id);
        await _members.AddMemberAsync("Other", skills: [Sql]);

        var first = await _members.BrowseAsync("  éQUiPE_100% ", pageSize: 1);
        Assert.Equal(2, first.MatchCount);
        Assert.Equal(lead.Id, Assert.Single(first.Members).Id);
        Assert.Equal("Billing", first.Members[0].Skills[0].DisplayName);
        Assert.Equal(analyst.Id, Assert.Single((await _members.BrowseAsync("ALySt")).Members).Id);
        Assert.Equal(2, (await _skills.FindMembersBySkillAsync("SQL", "BUSIN")).MatchCount);
        Assert.Equal(2, (await _skills.FindMembersBySkillAsync("SQL", "équipe")).MatchCount);
        Assert.Empty((await _skills.FindMembersBySkillAsync("SQL", "équipe", SkillCategory.Technical)).Members);
        Assert.Empty((await _members.BrowseAsync("équipeX100")).Members);
        Assert.Empty((await _members.BrowseAsync("équipe", SkillCategory.Technical)).Members);
        Assert.Empty(await _members.SearchByNameAsync("Business"));
    }

    /// <summary>SQLite ranks the exact active assignments before paging, ignoring similar skills and names.</summary>
    [Fact]
    public async Task FindMembersBySkillAsync_orders_in_SQLite_and_preserves_the_selected_level_across_pages()
    {
        var sqlite = Sql with { DisplayName = "SQLite", Proficiency = Proficiency.Expert };
        var beginner = await _members.AddMemberAsync("Alex", skills: [sqlite, Sql]);
        var expert = await _members.AddMemberAsync("Zoë", skills: [Sql with { Proficiency = Proficiency.Expert }]);
        var intermediate = await _members.AddMemberAsync("Casey", skills: [Sql with { Proficiency = Proficiency.Intermediate }]);
        await _members.AddMemberAsync("SQL", skills: [sqlite]);
        var former = await _members.AddMemberAsync("Former", skills: [Sql with { Proficiency = Proficiency.Expert }]);
        await using var db = await _factory.CreateDbContextAsync();
        (await db.TeamMembers.SingleAsync(m => m.Id == former.Id)).Archive();
        await db.SaveChangesAsync();

        var commands = new List<string>();
        var factory = new ContextFactory(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(db.Database.GetConnectionString())
            .LogTo(commands.Add, [RelationalEventId.CommandExecuted]).Options);
        var service = new SkillService(new SkillCatalog(factory), new TeamDirectoryReader(factory));
        var first = await service.FindMembersBySkillAsync("  sQL ", pageSize: 2);

        Assert.Contains(commands, sql => sql.Contains("ORDER BY") && sql.Contains("\"Proficiency\" DESC"));
        Assert.Equal(4, first.ActiveCount);
        Assert.Equal(3, first.MatchCount);
        Assert.Equal([expert.Id, intermediate.Id], first.Members.Select(m => m.Id));
        Assert.Equal([Proficiency.Expert, Proficiency.Intermediate], first.Members.Select(m => m.Skills[0].Proficiency));
        var second = await _skills.FindMembersBySkillAsync("SQL", page: 2, pageSize: 2);
        var last = Assert.Single(second.Members);
        Assert.Equal(beginner.Id, last.Id);
        Assert.Equal(("SQL", Proficiency.Beginner), (last.Skills[0].DisplayName, last.Skills[0].Proficiency));
        Assert.Empty((await _skills.FindMembersBySkillAsync("SQ")).Members);
        Assert.Empty((await _skills.FindMembersBySkillAsync("SQL", category: SkillCategory.DomainKnowledge)).Members);
        var filtered = await _skills.FindMembersBySkillAsync("SQL", search: "ZOË", category: SkillCategory.Technical);
        Assert.Equal(expert.Id, Assert.Single(filtered.Members).Id);
    }

    /// <summary>Counts use the exact skill and the same active SQLite snapshot as the cards.</summary>
    [Fact]
    public async Task Level_counts_track_proficiency_changes_and_archiving_across_directory_reads()
    {
        var other = new SkillInput("Billing", SkillCategory.DomainKnowledge, Proficiency.Expert, "Example ERP");
        var alex = await _members.AddMemberAsync("Alex", skills: [Sql, other]);
        var expert = await _members.AddMemberAsync("Blair", skills: [Sql with { Proficiency = Proficiency.Expert }, other]);
        await _members.AddMemberAsync("Other", skills: [Sql with { Proficiency = Proficiency.Expert }]);

        Task<DirectoryResult> Experts() => _skills.FindMembersBySkillAsync("SQL", "erp", pageSize: 1, level: Proficiency.Expert);
        var first = await Experts();
        Assert.Equal(expert.Id, Assert.Single(first.Members).Id);
        Assert.NotNull(first.LevelCounts);
        Assert.Equal(1, first.LevelCounts[Proficiency.Beginner]);
        Assert.Equal(1, first.LevelCounts[Proficiency.Expert]);
        Assert.Equal(2, first.LevelCounts.Values.Sum());

        await _members.ArchiveMemberAsync(expert.Id);
        var empty = await Experts();
        Assert.Empty(empty.Members);
        Assert.NotNull(empty.LevelCounts);
        Assert.Equal(1, empty.LevelCounts.Values.Sum());
        Assert.Equal(1, empty.LevelCounts[Proficiency.Beginner]);
        await _members.UpdateSkillProficiencyAsync(alex.Id, alex.Skills.Single(link => link.Skill.DisplayName == "SQL").SkillId, Proficiency.Expert);

        var updated = await Experts();
        Assert.Equal(alex.Id, Assert.Single(updated.Members).Id);
        Assert.NotNull(updated.LevelCounts);
        Assert.Equal(1, updated.LevelCounts.Values.Sum());
        Assert.Equal(1, updated.LevelCounts[Proficiency.Expert]);
    }

    /// <summary>The catalog entry survives removal of the last assignment without returning its former holder.</summary>
    [Fact]
    public async Task FindMembersBySkillAsync_reflects_edits_and_reports_no_matches_after_the_last_removal()
    {
        var member = await _members.AddMemberAsync("Casey", skills: [Sql]);
        var skillId = Assert.Single(member.Skills).SkillId;
        await _members.UpdateSkillProficiencyAsync(member.Id, skillId, Proficiency.Expert);
        var updated = await _skills.FindMembersBySkillAsync("sql");
        Assert.Equal(Proficiency.Expert, Assert.Single(Assert.Single(updated.Members).Skills).Proficiency);

        await _members.RemoveSkillAsync(member.Id, skillId);
        var empty = await _skills.FindMembersBySkillAsync("SQL");

        Assert.Empty(empty.Members);
        Assert.Empty(empty.SkillNames);
        Assert.Equal(1, empty.ActiveCount);
        Assert.Equal(0, empty.MatchCount);
        await using var db = await _factory.CreateDbContextAsync();
        Assert.Equal(skillId, (await db.Skills.SingleAsync()).Id);
    }

    /// <summary>Case, extra whitespace, category and different members cannot create duplicate catalog entries.</summary>
    [Fact]
    public async Task Normalization_reuses_the_first_catalog_entry_across_profiles_and_operations()
    {
        var first = await _skills.FindOrCreateAsync(" Équipe ", SkillCategory.DomainKnowledge, "Example ERP");
        var other = await _skills.FindOrCreateAsync("éQUIPE", SkillCategory.Technical);
        var input = new SkillInput("  ÉQUIPE ", SkillCategory.DomainKnowledge, Proficiency.Beginner, "example erp");
        var member = await _members.AddMemberAsync(" Casey ", " Analyst ", skills: [input]);
        var second = await _members.AddMemberAsync("Casey");
        await _members.AddSkillAsync(second.Id, input with { DisplayName = "équipe", Proficiency = Proficiency.Expert });
        await Assert.ThrowsAsync<DuplicateSkillException>(() => _members.AddSkillAsync(second.Id, Sql with { DisplayName = "  Équipe " }));

        Assert.Equal(first.Id, other.Id);
        Assert.Equal(first.Id, Assert.Single(member.Skills).SkillId);
        await using var db = await _factory.CreateDbContextAsync();
        var shared = await db.Skills.SingleAsync();
        Assert.Equal(("équipe", "Équipe", "Example ERP"), (shared.Name, shared.DisplayName, shared.BusinessApplication));
        Assert.Equal(2, await db.TeamMemberSkills.CountAsync());
        var result = await _members.BrowseAsync(skillName: "Équipe");
        Assert.Equal([second.Id, member.Id], result.Members.Select(m => m.Id));
        Assert.All(result.Members, m => Assert.Equal(SkillCategory.DomainKnowledge, Assert.Single(m.Skills).Category));
    }

    /// <summary>A skill nobody holds is never suggested, so its original details must surface when someone saves.</summary>
    [Fact]
    public async Task Different_details_for_an_unused_skill_are_reported_without_a_partial_save()
    {
        var first = await _members.AddMemberAsync("Alex", skills: [Sql with { DisplayName = "Payroll" }]);
        first = await _members.UpdateMemberAsync(first.Id, first.UpdatedAt, "Alex", null, null, []);
        Assert.Empty(await _skills.GetAutocompleteSuggestionsAsync("payroll"));
        var payroll = new SkillInput("PAYROLL", SkillCategory.DomainKnowledge, Proficiency.Expert, "Example ERP");
        SkillInput[] rows = [Sql, payroll];

        var conflict = await Assert.ThrowsAsync<SkillDetailsConflictException>(() => _members.AddMemberAsync("Casey", skills: rows));
        await Assert.ThrowsAsync<SkillDetailsConflictException>(() =>
            _members.UpdateMemberAsync(first.Id, first.UpdatedAt, "Changed", null, null, rows));

        var shared = Assert.Single(conflict.Skills);
        Assert.Equal(("Payroll", SkillCategory.Technical, null), (shared.DisplayName, shared.Category, shared.BusinessApplication));
        await using (var db = await _factory.CreateDbContextAsync())
        {
            Assert.Equal(("Alex", first.UpdatedAt), await db.TeamMembers.Select(m => ValueTuple.Create(m.Name, m.UpdatedAt)).SingleAsync());
            Assert.Equal(shared.Id, (await db.Skills.SingleAsync()).Id);
            Assert.False(await db.TeamMemberSkills.AnyAsync());
        }

        // Accepting the shared details saves the same form.
        var saved = await _members.AddMemberAsync("Casey", skills: [Sql, new(shared.DisplayName, shared.Category, Proficiency.Expert)]);
        Assert.Equal(shared.Id, saved.Skills.Single(link => link.Skill.Name == "payroll").SkillId);
    }

    /// <summary>Use the normalized prefix literally and suggest only skills in active use.</summary>
    [Fact]
    public async Task Autocomplete_omits_archived_unassigned_and_already_selected_skills()
    {
        await _members.AddMemberAsync("Active", skills: [
            Sql, Sql with { DisplayName = "SQL Server" }, Sql with { DisplayName = "SQLite" },
            Sql with { DisplayName = "PostgreSQL" }, Sql with { DisplayName = "S%_test" }
        ]);
        await _skills.FindOrCreateAsync("SQL unused", SkillCategory.Technical);
        await using var db = await _factory.CreateDbContextAsync();
        var former = new TeamMember("Former");
        former.AssignSkill(new Skill("SQL hidden", SkillCategory.Technical), Proficiency.Expert);
        former.Archive();
        db.TeamMembers.Add(former);
        await db.SaveChangesAsync();

        var matches = await _skills.GetAutocompleteSuggestionsAsync(" SqL ", [" sqlite "]);

        Assert.Equal(["SQL", "SQL Server"], matches.Select(skill => skill.DisplayName));
        Assert.Equal("S%_test", Assert.Single(await _skills.GetAutocompleteSuggestionsAsync("s%_")).DisplayName);
        Assert.Empty(await _skills.GetAutocompleteSuggestionsAsync("_"));
    }

    /// <summary>The first page of suggestions should be full even when earlier names are already selected.</summary>
    [Fact]
    public async Task Suggestions_are_bounded_after_exclusion_and_sorted_before_limiting()
    {
        var entries = Enumerable.Range(1, 15).Reverse().Select(n => Sql with { DisplayName = $"Tool {n:D2}" }).ToArray();
        await _members.AddMemberAsync("Example", skills: entries);

        var matches = await _skills.GetAutocompleteSuggestionsAsync("TOOL", [" tool 01 ", "Tool 02"]);

        Assert.Equal(Enumerable.Range(3, 10).Select(n => $"Tool {n:D2}"), matches.Select(skill => skill.DisplayName));
    }

    /// <summary>Existing oversized profiles can retain or remove assignments and still support archiving.</summary>
    [Fact]
    public async Task Legacy_profiles_can_be_edited_and_archived_without_truncation()
    {
        var member = new TeamMember("Casey");
        var rows = Enumerable.Range(1, TeamMemberService.GetSkillLimit(member) + 2)
            .Select(i => Sql with { DisplayName = $"Skill {i}" }).ToArray();
        foreach (var row in rows)
        {
            member.AssignSkill(new Skill(row.DisplayName, row.Category), row.Proficiency);
        }
        await using (var db = await _factory.CreateDbContextAsync())
        {
            db.TeamMembers.Add(member);
            await db.SaveChangesAsync();
        }

        var edited = await _members.UpdateMemberAsync(member.Id, member.UpdatedAt, "Updated", null, null, rows);
        Assert.Equal("Updated", edited.Name);
        Assert.Equal(rows.Length, edited.Skills.Count);
        await Assert.ThrowsAsync<ProfileConflictException>(() =>
            _members.UpdateMemberAsync(member.Id, member.UpdatedAt, "Stale", null, null, rows));

        var reduced = await _members.UpdateMemberAsync(member.Id, edited.UpdatedAt, edited.Name, null, null, rows[..^1]);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _members.UpdateMemberAsync(member.Id, reduced.UpdatedAt, edited.Name, null, null, rows));
        var archived = await _members.ArchiveMemberAsync(member.Id, reduced.UpdatedAt);
        Assert.True(archived.IsArchived);
        Assert.Equal(rows[..^1].Select(row => row.DisplayName).Order(), archived.Skills.Select(link => link.Skill.DisplayName).Order());
    }

    /// <summary>Editing details and assignments updates the directory without affecting anyone else's skills.</summary>
    [Fact]
    public async Task Saving_a_profile_preserves_unchanged_links_and_allows_removing_the_last_skill()
    {
        var first = await _members.AddMemberAsync("Alex", skills: [Sql, Sql with { DisplayName = "Git" }]);
        var second = await _members.AddMemberAsync("Casey", skills: [Sql]);
        var loaded = await _members.GetMemberForEditAsync(first.Id);
        Assert.NotNull(loaded);
        var sql = loaded.Skills.Single(s => s.Skill.Name == "sql");
        var changed = await _members.UpdateMemberAsync(first.Id, loaded.UpdatedAt, " Alex Example ", " Dev ", " Apps ", [
            Sql with { DisplayName = "sql", Proficiency = Proficiency.Expert },
            new SkillInput("Orders", SkillCategory.DomainKnowledge, Proficiency.Intermediate, " Sample ERP ")
        ]);

        var saved = await _members.GetMemberForEditAsync(first.Id);
        Assert.NotNull(saved);
        Assert.Equal(changed.UpdatedAt, saved.UpdatedAt);
        Assert.True(saved.UpdatedAt > loaded.UpdatedAt);
        Assert.Equal(loaded.CreatedAt, saved.CreatedAt);
        Assert.Equal(("Alex Example", "Dev", "Apps"), (saved.Name, saved.Role, saved.Department));
        Assert.Equal(2, saved.Skills.Count);
        var current = saved.Skills.Single(link => link.SkillId == sql.SkillId);
        Assert.True(current.LastUpdatedAt > sql.LastUpdatedAt);
        Assert.Equal(Proficiency.Expert, current.Proficiency);
        var orders = saved.Skills.Single(link => link.Skill.Name == "orders");
        Assert.Equal("Sample ERP", orders.Skill.BusinessApplication);

        await _members.UpdateSkillProficiencyAsync(first.Id, sql.SkillId, Proficiency.Intermediate);
        var directory = await _members.BrowseAsync(skillName: "SQL");
        Assert.Equal([first.Id, second.Id], directory.Members.Select(m => m.Id));
        Assert.Equal(Proficiency.Intermediate, directory.Members[0].Skills[0].Proficiency);
        Assert.Equal(Proficiency.Beginner, directory.Members[1].Skills[0].Proficiency);
        Assert.DoesNotContain("Git", directory.SkillNames);
        await _members.RemoveSkillAsync(first.Id, sql.SkillId);
        await _members.RemoveSkillAsync(first.Id, orders.SkillId);
        Assert.Empty(Assert.Single((await _members.BrowseAsync(memberId: first.Id)).Members).Skills);
        await using var db = await _factory.CreateDbContextAsync();
        Assert.Equal(3, await db.Skills.CountAsync());
        Assert.Equal(second.Id, (await db.TeamMemberSkills.SingleAsync()).TeamMemberId);
    }

    /// <summary>The profile is usable after the read context closes, even when names and catalog entries overlap.</summary>
    [Fact]
    public async Task Profile_includes_only_the_requested_members_assignments_and_their_catalog_details()
    {
        var selected = await _members.AddMemberAsync("Casey Example", "Analyst", "Operations", [
            Sql, new SkillInput("Payroll", SkillCategory.DomainKnowledge, Proficiency.Intermediate, "Example ERP")
        ]);
        await _members.AddMemberAsync("Casey Example", "Developer", "Apps", [
            Sql with { Proficiency = Proficiency.Expert }, Sql with { DisplayName = "Git" }
        ]);

        var profile = await _members.GetMemberProfileAsync(selected.Id);

        Assert.NotNull(profile);
        Assert.NotSame(selected, profile);
        Assert.Equal((selected.Id, "Analyst", "Operations"), (profile.Id, profile.Role, profile.Department));
        Assert.Equal(2, profile.Skills.Count);
        Assert.All(profile.Skills, link => Assert.Equal(selected.Id, link.TeamMemberId));
        var sql = profile.Skills.Single(link => link.Skill.DisplayName == "SQL");
        Assert.Equal((SkillCategory.Technical, Proficiency.Beginner), (sql.Skill.Category, sql.Proficiency));
        var payroll = profile.Skills.Single(link => link.Skill.DisplayName == "Payroll");
        Assert.Equal((SkillCategory.DomainKnowledge, "Example ERP", Proficiency.Intermediate),
            (payroll.Skill.Category, payroll.Skill.BusinessApplication, payroll.Proficiency));
        Assert.Null(await _members.GetMemberProfileAsync(Guid.NewGuid()));
    }

    /// <summary>Two writers can share a new name, but a stale editor cannot erase another writer's work.</summary>
    [Fact]
    public async Task Concurrent_writes_deduplicate_skills_and_stale_saves_cannot_overwrite_a_newer_profile()
    {
        var registrations = await Task.WhenAll(
            Task.Run(() => _members.AddMemberAsync("First", skills: [Sql])),
            Task.Run(() => _members.AddMemberAsync("Other", skills: [Sql with { DisplayName = " sql " }])));
        var first = registrations[0];
        var skill = Assert.Single(first.Skills);
        Assert.Equal(skill.SkillId, Assert.Single(registrations[1].Skills).SkillId);

        await _members.UpdateSkillProficiencyAsync(first.Id, skill.SkillId, Proficiency.Expert);
        await Assert.ThrowsAsync<ProfileConflictException>(() => _members.UpdateMemberAsync(first.Id,
            first.UpdatedAt, "Stale", null, null, [Sql with { DisplayName = "Unsaved" }]));

        await using var db = await _factory.CreateDbContextAsync();
        Assert.Single(await db.Skills.ToListAsync());
        Assert.Equal("First", (await db.TeamMembers.SingleAsync(m => m.Id == first.Id)).Name);
        Assert.Equal(Proficiency.Expert, (await db.TeamMemberSkills.SingleAsync(s => s.TeamMemberId == first.Id)).Proficiency);
    }

    /// <summary>A direct proficiency edit must also invalidate a form opened before that edit.</summary>
    [Fact]
    public async Task Direct_assignment_edit_prevents_a_stale_profile_save()
    {
        var original = await _members.AddMemberAsync("Example", skills: [Sql]);
        await using (var db = await _factory.CreateDbContextAsync())
        {
            var assignment = await db.TeamMemberSkills.SingleAsync();
            assignment.UpdateProficiency(Proficiency.Expert);
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<ProfileConflictException>(() => _members.UpdateMemberAsync(
            original.Id, original.UpdatedAt, "Stale", null, null, [Sql]));

        var saved = await _members.GetMemberForEditAsync(original.Id);
        Assert.NotNull(saved);
        Assert.Equal(original.Name, saved.Name);
        Assert.Equal(Proficiency.Expert, Assert.Single(saved.Skills).Proficiency);
    }

    /// <summary>Two competing forms based on the same version must never mix their details or skills.</summary>
    [Fact]
    public async Task Only_one_editor_can_commit_a_given_profile_version()
    {
        var original = await _members.AddMemberAsync("Original");

        async Task<string?> TrySaveAsync(string name)
        {
            try
            {
                await _members.UpdateMemberAsync(original.Id, original.UpdatedAt, name, null, null,
                    [Sql with { DisplayName = $"{name} skill" }]);
                return name;
            }
            catch (ProfileConflictException)
            {
                return null;
            }
        }

        var results = await Task.WhenAll(Task.Run(() => TrySaveAsync("First")), Task.Run(() => TrySaveAsync("Second")));
        var winner = Assert.Single(results.OfType<string>());
        var saved = await _members.GetMemberForEditAsync(original.Id);
        Assert.NotNull(saved);
        Assert.Equal(winner, saved.Name);
        Assert.Equal($"{winner} skill", Assert.Single(saved.Skills).Skill.DisplayName);
        await using var db = await _factory.CreateDbContextAsync();
        Assert.Equal(1, await db.Skills.CountAsync());
    }

    /// <summary>Even a valid old form must not modify assignments once an archive has committed.</summary>
    [Fact]
    public async Task Archived_members_are_unavailable_and_keep_their_skills()
    {
        var first = await _members.AddMemberAsync("Former", skills: [Sql]);
        var archived = await _members.ArchiveMemberAsync(first.Id, first.UpdatedAt);

        Assert.Null(await _members.GetMemberProfileAsync(first.Id));
        Assert.Null(await _members.GetMemberForEditAsync(first.Id));
        await Assert.ThrowsAsync<MemberNotFoundException>(() => _members.UpdateMemberAsync(first.Id, first.UpdatedAt, "Changed", null, null, []));
        await Assert.ThrowsAsync<MemberNotFoundException>(() => _members.RemoveSkillAsync(first.Id, Assert.Single(first.Skills).SkillId));
        await Assert.ThrowsAsync<MemberNotFoundException>(() => _members.ArchiveMemberAsync(first.Id));
        Assert.Empty(await _members.GetActiveMembersAsync());
        Assert.Empty((await _skills.FindMembersBySkillAsync("SQL")).Members);
        Assert.Empty(await _skills.GetAutocompleteSuggestionsAsync("sq"));
        await using var db = await _factory.CreateDbContextAsync();
        var history = await db.TeamMembers.IgnoreQueryFilters().Include(m => m.Skills).SingleAsync();
        Assert.Equal("Former", history.Name);
        Assert.True(history.IsArchived);
        Assert.Equal(archived.UpdatedAt, history.ArchivedAt);
        Assert.Equal(archived.UpdatedAt, history.UpdatedAt);
        var original = Assert.Single(first.Skills);
        var saved = Assert.Single(history.Skills);
        Assert.Equal((original.SkillId, original.Proficiency, original.LastUpdatedAt),
            (saved.SkillId, saved.Proficiency, saved.LastUpdatedAt));
    }

    /// <summary>Recheck the version in the write transaction and keep other holders of the same skill visible.</summary>
    [Fact]
    public async Task Archiving_rejects_stale_edits_and_hides_only_the_selected_member()
    {
        var first = await _members.AddMemberAsync("Casey", skills: [Sql]);
        var other = await _members.AddMemberAsync("Casey", skills: [Sql]);
        var skillId = Assert.Single(first.Skills).SkillId;
        var updated = await _members.UpdateSkillProficiencyAsync(first.Id, skillId, Proficiency.Expert);

        await Assert.ThrowsAsync<ProfileConflictException>(() => _members.ArchiveMemberAsync(first.Id, first.UpdatedAt));
        Assert.Equal(2, (await _skills.FindMembersBySkillAsync("SQL")).MatchCount);
        await _members.ArchiveMemberAsync(first.Id, updated.UpdatedAt);

        var visible = Assert.Single((await _skills.FindMembersBySkillAsync("SQL")).Members);
        Assert.Equal(other.Id, visible.Id);
        Assert.Equal(Proficiency.Beginner, Assert.Single(visible.Skills).Proficiency);
        await using var db = await _factory.CreateDbContextAsync();
        Assert.Equal(skillId, (await db.Skills.SingleAsync()).Id);
        var retained = await db.TeamMemberSkills.IgnoreQueryFilters().SingleAsync(link => link.TeamMemberId == first.Id);
        Assert.Equal(Proficiency.Expert, retained.Proficiency);
    }

    /// <summary>Only another active member should trigger the non-blocking duplicate name warning.</summary>
    [Fact]
    public async Task Duplicate_name_check_ignores_archived_members_and_the_profile_being_edited()
    {
        var current = await _members.AddMemberAsync("Riley Example");
        await using var db = await _factory.CreateDbContextAsync();
        var former = new TeamMember("Riley Example");
        former.Archive();
        db.TeamMembers.Add(former);
        await db.SaveChangesAsync();

        Assert.False(await _members.HasDuplicateNameAsync("Riley Example", current.Id));
        Assert.True(await _members.HasDuplicateNameAsync("riley example"));
        await _members.AddMemberAsync("RILEY EXAMPLE");
        Assert.True(await _members.HasDuplicateNameAsync(" Riley Example ", current.Id));
    }

    /// <summary>A database failure on a later assignment rolls back the whole form, including new catalog entries.</summary>
    [Fact]
    public async Task Failed_assignment_rolls_back_the_member_and_catalog_changes()
    {
        await using var db = await _factory.CreateDbContextAsync();
        await RejectExpertAssignmentAsync(db);
        await Assert.ThrowsAsync<DbUpdateException>(() => _members.AddMemberAsync("Test", skills: [
            Sql, Sql with { DisplayName = "Git", Proficiency = Proficiency.Expert }
        ]));

        Assert.Empty(await db.TeamMembers.ToListAsync());
        Assert.Empty(await db.TeamMemberSkills.ToListAsync());
        Assert.Empty(await db.Skills.ToListAsync());
    }

    /// <summary>Rolling back an edit also restores removed assignments and the version needed for retry.</summary>
    [Fact]
    public async Task Failed_edit_preserves_the_original_profile_and_version()
    {
        var original = await _members.AddMemberAsync("Casey", skills: [Sql]);
        await using var db = await _factory.CreateDbContextAsync();
        await RejectExpertAssignmentAsync(db);

        await Assert.ThrowsAsync<DbUpdateException>(() => _members.UpdateMemberAsync(
            original.Id, original.UpdatedAt, "Changed", "Engineer", null,
            [Sql with { DisplayName = "Rust", Proficiency = Proficiency.Expert }]));

        var saved = await _members.GetMemberForEditAsync(original.Id);
        Assert.NotNull(saved);
        Assert.Equal((original.Name, original.Role, original.UpdatedAt), (saved.Name, saved.Role, saved.UpdatedAt));
        Assert.Equal(Assert.Single(original.Skills).SkillId, Assert.Single(saved.Skills).SkillId);
        Assert.Equal("SQL", (await db.Skills.SingleAsync()).DisplayName);
    }

    private static Task RejectExpertAssignmentAsync(AppDbContext db)
        => db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER reject_assignment BEFORE INSERT ON TeamMemberSkill
            WHEN NEW.Proficiency = 3 BEGIN SELECT RAISE(ABORT, 'test failure'); END;
            """);

    private sealed class ContextFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
    }
}
