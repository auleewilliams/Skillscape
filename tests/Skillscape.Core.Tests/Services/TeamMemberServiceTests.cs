using Moq;
using Skillscape.Core.Entities;
using Skillscape.Core.Enums;
using Skillscape.Core.Interfaces;
using Skillscape.Core.Models;
using Skillscape.Core.Services;
using static Skillscape.Tests.DirectorySamples;

namespace Skillscape.Core.Tests.Services;

/// <summary>Checks directory and profile rules independently of SQLite and Blazor.</summary>
public sealed class TeamMemberServiceTests
{
    private static readonly DirectorySkill Sql = new("sql", "SQL", SkillCategory.Technical, Proficiency.Beginner);
    private static readonly DirectorySkill Payroll = new("payroll", "Payroll", SkillCategory.DomainKnowledge, Proficiency.Expert, "Sample ERP");
    private static readonly int SkillLimit = TeamMemberService.GetSkillLimit(null);

    /// <summary>Include active people with no skills and preserve distinct profiles with the same name.</summary>
    [Fact]
    public async Task GetActiveMembersAsync_orders_by_name_and_excludes_archives()
    {
        var first = Member("alex", "Analyst", "Finance", Sql);
        var second = Member("alex", "Engineer", "Delivery");
        var last = Member("Zoe", Payroll);
        var service = Create(last, second, Archived("A"), first);

        var members = await service.GetActiveMembersAsync();

        Assert.Equal([first.Id, second.Id, last.Id], members.Select(member => member.Id));
        Assert.Equal(("Analyst", "Finance"), (members[0].Role, members[0].Department));
        Assert.Equal(("Engineer", "Delivery"), (members[1].Role, members[1].Department));
        Assert.Empty(members[1].Skills);
    }

    /// <summary>Name search uses literal case-insensitive substrings, including non-ASCII initials.</summary>
    [Theory]
    [InlineData("  ÉLo  ", 1)]
    [InlineData("100%", 1)]
    [InlineData("_", 0)]
    [InlineData("SQL", 0)]
    [InlineData("  ", 2)]
    [InlineData(null, 2)]
    public async Task SearchByNameAsync_matches_only_active_names(string? text, int count)
    {
        var archived = Archived("Héloïse 100%");
        var service = Create(Member("Chloé"), Member("Héloïse 100%", Sql), archived);

        var matches = await service.SearchByNameAsync(text);

        Assert.Equal(count, matches.Count);
        Assert.DoesNotContain(matches, member => member.Id == archived.Id);
        if (count == 1)
        {
            Assert.Equal("Héloïse 100%", matches[0].Name);
        }
    }

    /// <summary>Only matched categories appear on the cards. Filtering must not change later reads.</summary>
    [Theory]
    [InlineData(SkillCategory.Technical, "SQL")]
    [InlineData(SkillCategory.DomainKnowledge, "Payroll")]
    public async Task FilterByCategoryAsync_limits_both_members_and_skills(SkillCategory category, string displayName)
    {
        var mixed = Member("Mixed", Sql, Payroll);
        var service = Create(mixed, Member("Only other", category == SkillCategory.Technical ? Payroll : Sql),
            Member("None"), Archived("Archived", Sql, Payroll));

        var result = Assert.Single(await service.FilterByCategoryAsync(category));

        Assert.Equal(mixed.Id, result.Id);
        Assert.Equal(displayName, Assert.Single(result.Skills).DisplayName);
        Assert.Equal(2, (await service.GetActiveMembersAsync()).Single(m => m.Id == mixed.Id).Skills.Count);
    }

    /// <summary>Both partial and exact skill searches show the most proficient members first.</summary>
    [Theory]
    [InlineData(" sQ ", null)]
    [InlineData(null, " Sql ")]
    [InlineData("sql", "SQL")]
    public async Task BrowseAsync_orders_skill_matches_and_limits_options_to_active_skills(string? search, string? skill)
    {
        var service = Create(Member("A", Sql), Member("Z", Sql with { Proficiency = Proficiency.Expert }),
            Member("B", Sql with { Proficiency = Proficiency.Intermediate }), Member("No skills"),
            Archived("Former", Payroll));

        var result = await service.BrowseAsync(search, skillName: skill);

        Assert.Equal(["Z", "B", "A"], result.Members.Select(member => member.Name));
        Assert.Equal(["SQL"], result.SkillNames);
        Assert.Equal(4, result.ActiveCount);
    }

    /// <summary>Every criterion must be satisfied, including a skill within the selected category.</summary>
    [Fact]
    public async Task BrowseAsync_combines_text_skill_and_category()
    {
        var alex = Member("Alex", Sql, Payroll);
        var service = Create(alex, Member("Blair", Sql), Member("Alexandra", Payroll));

        var result = await service.BrowseAsync("al", SkillCategory.Technical, "SQL");

        var match = Assert.Single(result.Members);
        Assert.Equal(alex.Id, match.Id);
        Assert.Equal(Sql, Assert.Single(match.Skills));
        Assert.Equal(["Payroll", "SQL"], result.SkillNames);
        Assert.Empty((await service.BrowseAsync("payroll", SkillCategory.Technical)).Members);
        Assert.Empty((await service.BrowseAsync("alex", SkillCategory.DomainKnowledge, "SQL")).Members);
        Assert.Empty((await service.BrowseAsync(skillName: "sq")).Members);
    }

    /// <summary>People can be found by their team or job even if they have no skills. Name lookup stays narrow.</summary>
    [Fact]
    public async Task BrowseAsync_finds_roles_and_departments_without_broadening_name_or_exact_skill_lookups()
    {
        var analyst = Member("Alex", "SQL analyst", "Finançe", Sql);
        var trainer = Member("Blair", "SQL trainer", "Finançe");
        var former = Member("Casey", "Analyst", "Finançe", Sql);
        former.Archive();
        var service = Create(trainer, analyst, former, Member("Other"));

        var team = await service.BrowseAsync("  NANÇ  ");
        Assert.Equal([analyst.Id, trainer.Id], team.Members.Select(m => m.Id));
        Assert.Equal(trainer.Id, Assert.Single((await service.BrowseAsync("TrAin")).Members).Id);
        Assert.Equal(analyst.Id, Assert.Single((await service.BrowseAsync("nanÇ", SkillCategory.Technical)).Members).Id);
        Assert.Equal(analyst.Id, Assert.Single((await service.BrowseAsync("ALYST", skillName: "SQL")).Members).Id);
        Assert.Empty((await service.BrowseAsync("trainer", skillName: "SQL")).Members);
        Assert.Empty(await service.SearchByNameAsync("Finançe"));
        Assert.Empty(await service.SearchByNameAsync("analyst"));
    }

    /// <summary>Matching an application promotes that assignment and uses its proficiency for ranking.</summary>
    [Fact]
    public async Task BrowseAsync_ranks_application_matches_and_keeps_the_best_match_visible_on_compact_cards()
    {
        var operations = Payroll with { DisplayName = "Operations", BusinessApplication = "Équipe 100%_+" };
        var planning = operations with { DisplayName = "Planning", Proficiency = Proficiency.Beginner };
        var expert = Member("Zoe", Sql, operations, planning,
            Payroll with { DisplayName = "Accounts" }, Payroll with { DisplayName = "Billing" },
            Payroll with { DisplayName = "Forecasts" });
        var beginner = Member("Blair", Sql, planning);
        var byRole = Member("Alex", "Équipe 100%_+ lead", null);
        var service = Create(byRole, beginner, expert, Archived("Former", operations));

        var result = await service.BrowseAsync("  éQUiPe 100%_+ ");
        Assert.Equal([expert.Id, beginner.Id, byRole.Id], result.Members.Select(m => m.Id));
        Assert.Equal(["Operations", "Planning"], result.Members[0].Skills.Take(2).Select(s => s.DisplayName));
        Assert.Empty((await service.BrowseAsync("équipe", SkillCategory.Technical)).Members);
        Assert.Equal(2, (await service.BrowseAsync("équipe", skillName: "SQL")).MatchCount);
        Assert.Empty(await service.SearchByNameAsync("équipe"));
        Assert.Empty((await service.BrowseAsync("100%_x")).Members);
    }

    /// <summary>Selected and matching skills stay visible in a compact list, including the highest ranked match.</summary>
    [Fact]
    public async Task BrowseAsync_orders_skills_for_each_card_by_relevance_then_name()
    {
        var service = Create(Member("Alex", Sql, Sql with { DisplayName = "Azure" },
            Sql with { DisplayName = "PostgreSQL", Proficiency = Proficiency.Expert },
            Sql with { DisplayName = "TypeScript" }));

        var result = await service.BrowseAsync("sql", skillName: "TypeScript");

        Assert.Equal(["TypeScript", "PostgreSQL", "SQL", "Azure"],
            Assert.Single(result.Members).Skills.Select(skill => skill.DisplayName));
        var unfiltered = Assert.Single(await service.GetActiveMembersAsync());
        Assert.Equal(["Azure", "PostgreSQL", "SQL", "TypeScript"], unfiltered.Skills.Select(skill => skill.DisplayName));
    }

    /// <summary>An empty directory and an unmatched query have different active counts.</summary>
    [Fact]
    public async Task BrowseAsync_distinguishes_empty_and_filtered_results()
    {
        var empty = await Create(Archived("Gone", Sql)).BrowseAsync();
        var unmatched = await Create(Member("Example")).BrowseAsync("no match");

        Assert.Empty(empty.Members);
        Assert.Empty(empty.SkillNames);
        Assert.Equal(0, empty.ActiveCount);
        Assert.Empty(unmatched.Members);
        Assert.Equal(1, unmatched.ActiveCount);
    }

    /// <summary>Reject invalid filter inputs before attempting a database read.</summary>
    [Fact]
    public async Task Invalid_search_criteria_are_rejected_before_reading()
    {
        var service = new TeamMemberService(Mock.Of<ITeamDirectoryReader>(MockBehavior.Strict), Mock.Of<IMemberProfileStore>(MockBehavior.Strict));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.FilterByCategoryAsync((SkillCategory)3));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SearchByNameAsync(new string('x', 201)));
        await Assert.ThrowsAsync<ArgumentException>(() => service.BrowseAsync(skillName: new string('x', 201)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.BrowseAsync(page: 0));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.BrowseAsync(pageSize: 0));
    }

    /// <summary>The last page remains reachable when the directory shrinks during browsing.</summary>
    [Fact]
    public async Task BrowseAsync_clamps_the_page_after_filtering_and_ranks_name_only_matches_last()
    {
        var service = Create(Member("A SQL trainer"), Member("Taylor", Sql), Member("Robin", Payroll));

        var result = await service.BrowseAsync("SQL", page: int.MaxValue, pageSize: 1);

        Assert.Equal(2, result.Page);
        Assert.Equal(2, result.MatchCount);
        Assert.Equal("A SQL trainer", Assert.Single(result.Members).Name);
    }

    /// <summary>A linked read-only entry uses identity even when active and archived names collide.</summary>
    [Fact]
    public async Task BrowseAsync_returns_only_the_requested_active_entry()
    {
        var active = Member("Alex", Sql);
        var archived = Archived("Alex", Payroll);
        var service = Create(Member("Alex"), archived, active);

        Assert.Equal(active.Id, Assert.Single((await service.BrowseAsync(memberId: active.Id)).Members).Id);
        Assert.Empty((await service.BrowseAsync(memberId: archived.Id)).Members);
        Assert.Empty((await service.BrowseAsync(memberId: Guid.NewGuid())).Members);
    }

    /// <summary>Replacing a query can cancel work at the persistence boundary.</summary>
    [Fact]
    public async Task BrowseAsync_forwards_cancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var reader = new Mock<ITeamDirectoryReader>(MockBehavior.Strict);
        reader.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), cancellation.Token)).ReturnsAsync(new DirectoryResult([], [], 0, 0, 1));
        await new TeamMemberService(reader.Object, Mock.Of<IMemberProfileStore>(MockBehavior.Strict)).BrowseAsync(cancellationToken: cancellation.Token);
        reader.Verify(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), cancellation.Token), Times.Once);
    }

    /// <summary>Read just the requested member and expose complete, ordered groups without changing their assignments.</summary>
    [Fact]
    public async Task GetMemberProfileAsync_returns_both_categories_with_catalog_details_and_member_levels()
    {
        var member = Member("Casey Example", "Analyst", "Operations", Payroll, Sql,
            Sql with { DisplayName = "Azure", Proficiency = Proficiency.Intermediate });
        using var request = new CancellationTokenSource();
        var store = new Mock<IMemberProfileStore>(MockBehavior.Strict);
        store.Setup(s => s.FindAsync(member.Id, request.Token)).ReturnsAsync(member);
        var service = new TeamMemberService(Mock.Of<ITeamDirectoryReader>(MockBehavior.Strict), store.Object);

        var profile = await service.GetMemberProfileAsync(member.Id, request.Token);

        Assert.NotNull(profile);
        Assert.Equal(member.Id, profile.Id);
        Assert.Equal(("Casey Example", "Analyst", "Operations"), (profile.Name, profile.Role, profile.Department));
        var groups = profile.GetSkillsByCategory().ToArray();
        Assert.Equal([SkillCategory.Technical, SkillCategory.DomainKnowledge], groups.Select(group => group.Key));
        Assert.Equal([("Azure", Proficiency.Intermediate), ("SQL", Proficiency.Beginner)],
            groups[0].Select(link => (link.Skill.DisplayName, link.Proficiency)));
        var domain = Assert.Single(groups[1]);
        Assert.Equal(("Payroll", "Sample ERP", Proficiency.Expert),
            (domain.Skill.DisplayName, domain.Skill.BusinessApplication, domain.Proficiency));
        store.Verify(s => s.FindAsync(member.Id, request.Token), Times.Once);
    }

    /// <summary>An active member can have no skills. Missing and archived members have no visible profile.</summary>
    [Fact]
    public async Task GetMemberProfileAsync_distinguishes_an_empty_profile_from_unknown_and_archived_members()
    {
        var empty = Member("Casey");
        var archived = Archived("Casey", Payroll);

        var profile = await ForProfile(empty).GetMemberProfileAsync(empty.Id);

        Assert.NotNull(profile);
        Assert.Empty(profile.GetSkillsByCategory());
        Assert.Null(await ForProfile(null).GetMemberProfileAsync(Guid.NewGuid()));
        Assert.Null(await ForProfile(archived).GetMemberProfileAsync(archived.Id));
        Assert.Single(archived.Skills);
    }

    /// <summary>Registration validates identifying details while allowing different people to share a name.</summary>
    [Fact]
    public async Task AddMemberAsync_trims_details_creates_active_members_and_allows_repeated_names()
    {
        var service = ForProfile(null);
        var first = await service.AddMemberAsync("  Casey Example  ", " Engineer ", "  ");
        var second = await service.AddMemberAsync("Casey Example", department: " Sales ");

        Assert.NotEqual(first.Id, second.Id);
        Assert.False(first.IsArchived);
        Assert.Equal("Casey Example", first.Name);
        Assert.Equal("Engineer", first.Role);
        Assert.Null(first.Department);
        Assert.Equal("Sales", second.Department);
        Assert.Empty(first.Skills);
    }

    /// <summary>Compare whole names, including non-ASCII capitals, without fetching directory cards.</summary>
    [Fact]
    public async Task Duplicate_name_check_uses_only_other_active_names_and_respects_cancellation()
    {
        var id = Guid.NewGuid();
        using var request = new CancellationTokenSource();
        var store = new Mock<IMemberProfileStore>(MockBehavior.Strict);
        store.Setup(s => s.ReadNamesAsync(id, request.Token)).ReturnsAsync(["Élodie Example"]);
        var service = new TeamMemberService(Mock.Of<ITeamDirectoryReader>(MockBehavior.Strict), store.Object);

        Assert.True(await service.HasDuplicateNameAsync("  élodie EXAMPLE ", id, request.Token));
        Assert.False(await service.HasDuplicateNameAsync("Élodie", id, request.Token));
        await Assert.ThrowsAsync<ArgumentException>(() => service.HasDuplicateNameAsync("  "));
    }

    /// <summary>Check all rows before attempting to write even the first one.</summary>
    [Fact]
    public async Task Invalid_profile_details_and_skill_rows_never_reach_the_store()
    {
        var service = new TeamMemberService(Mock.Of<ITeamDirectoryReader>(), Mock.Of<IMemberProfileStore>(MockBehavior.Strict));
        var sql = new SkillInput("SQL", SkillCategory.Technical, Proficiency.Expert);
        await Assert.ThrowsAsync<ArgumentException>(() => service.AddMemberAsync(" \t "));
        await Assert.ThrowsAsync<ArgumentException>(() => service.AddMemberAsync("Casey", department: new string('d', 201)));
        await Assert.ThrowsAsync<ArgumentException>(() => service.AddMemberAsync("Casey", skills: [sql, sql with { DisplayName = " " }]));
        await Assert.ThrowsAsync<ArgumentException>(() => service.AddMemberAsync("Casey", skills: [sql with { BusinessApplication = "ERP" }]));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.AddSkillAsync(Guid.NewGuid(), sql with { Proficiency = 0 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.UpdateSkillProficiencyAsync(Guid.NewGuid(), Guid.NewGuid(), 0));
        await Assert.ThrowsAsync<DuplicateSkillException>(() => service.AddMemberAsync("Casey", skills: [sql, sql with { DisplayName = " sQl " }]));
    }

    /// <summary>Oversized registrations and edits must stop before catalog resolution or a write.</summary>
    [Fact]
    public async Task Oversized_skill_lists_never_reach_the_write_transaction()
    {
        var member = Member("Casey");
        var store = new Mock<IMemberProfileStore>(MockBehavior.Strict);
        store.Setup(s => s.FindAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(member);
        var service = new TeamMemberService(Mock.Of<ITeamDirectoryReader>(), store.Object);
        var rows = SkillRows(SkillLimit + 1);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.AddMemberAsync("Alex", skills: rows));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.UpdateMemberAsync(member.Id, member.UpdatedAt, "Changed", null, null, rows));
        store.Verify(s => s.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>Adding one assignment must respect the same limit as a complete registration.</summary>
    [Fact]
    public async Task A_full_profile_cannot_grow_by_one_assignment()
    {
        var rows = SkillRows(SkillLimit + 1);
        var member = await ForProfile(null).AddMemberAsync("Casey", skills: rows[..SkillLimit]);
        var version = member.UpdatedAt;

        await Assert.ThrowsAsync<InvalidOperationException>(() => ForProfile(member).AddSkillAsync(member.Id, rows[^1]));

        Assert.Equal(SkillLimit, member.Skills.Count);
        Assert.Equal(version, member.UpdatedAt);
    }

    /// <summary>Reuse a catalog entry and report a duplicate without overwriting its original level.</summary>
    [Fact]
    public async Task AddSkillAsync_assigns_once_and_rejects_a_second_spelling()
    {
        var member = Member("Casey");
        var shared = new Skill("Payroll", SkillCategory.DomainKnowledge, "Example ERP");
        var service = ForProfile(member, shared);
        var input = new SkillInput(" payroll ", SkillCategory.DomainKnowledge, Proficiency.Expert, " example erp ");

        await service.AddSkillAsync(member.Id, input);
        await Assert.ThrowsAsync<DuplicateSkillException>(() => service.AddSkillAsync(member.Id,
            input with { DisplayName = "PAYROLL", Proficiency = Proficiency.Beginner }));

        var link = Assert.Single(member.Skills);
        Assert.Same(shared, link.Skill);
        Assert.Equal(Proficiency.Expert, link.Proficiency);
    }

    /// <summary>Report the shared details before changing a profile that proposed something different.</summary>
    [Theory]
    [InlineData(SkillCategory.Technical, null)]
    [InlineData(SkillCategory.DomainKnowledge, null)]
    [InlineData(SkillCategory.DomainKnowledge, "Other ERP")]
    public async Task Different_details_for_a_shared_skill_are_reported_without_changing_the_member(SkillCategory category, string? application)
    {
        var shared = new Skill("Payroll", SkillCategory.DomainKnowledge, "Example ERP");
        var git = new Skill("Git", SkillCategory.Technical);
        var member = Member("Casey", Sql);
        var version = member.UpdatedAt;
        var service = ForProfile(member, shared, git);
        var input = new SkillInput(" PAYROLL ", category, Proficiency.Expert, application);
        SkillInput[] rows = [input, new("git", SkillCategory.Technical, Proficiency.Beginner), new("New", category, Proficiency.Beginner)];

        var conflicts = new[]
        {
            await Assert.ThrowsAsync<SkillDetailsConflictException>(() => service.AddMemberAsync("Alex", skills: rows)),
            await Assert.ThrowsAsync<SkillDetailsConflictException>(() =>
                service.UpdateMemberAsync(member.Id, version, "Changed", null, null, rows)),
            await Assert.ThrowsAsync<SkillDetailsConflictException>(() => service.AddSkillAsync(member.Id, input))
        };

        Assert.All(conflicts, conflict => Assert.Same(shared, Assert.Single(conflict.Skills)));
        Assert.Equal(("Casey", version), (member.Name, member.UpdatedAt));
        Assert.Equal("sql", Assert.Single(member.Skills).Skill.Name);
        Assert.Empty(shared.TeamMembers);
    }

    /// <summary>A member who already holds the skill cannot silently change its shared details either.</summary>
    [Fact]
    public async Task Different_details_for_an_assigned_skill_are_reported_before_saving_the_form()
    {
        var member = Member("Casey", Sql);
        var skill = Assert.Single(member.Skills).Skill;
        var version = member.UpdatedAt;

        var conflict = await Assert.ThrowsAsync<SkillDetailsConflictException>(() => ForProfile(member, skill).UpdateMemberAsync(
            member.Id, version, "Changed", null, null, [new("SQL", SkillCategory.DomainKnowledge, Proficiency.Expert)]));

        Assert.Same(skill, Assert.Single(conflict.Skills));
        Assert.Equal(("Casey", version), (member.Name, member.UpdatedAt));
        Assert.Equal(Proficiency.Beginner, Assert.Single(member.Skills).Proficiency);
    }

    /// <summary>Changing one member leaves the other side of the shared catalog intact.</summary>
    [Fact]
    public async Task UpdateSkillProficiencyAsync_and_RemoveSkillAsync_only_affect_the_chosen_member()
    {
        var skill = new Skill("SQL", SkillCategory.Technical);
        var member = Member("Casey");
        var other = Member("Robin");
        var link = member.AssignSkill(skill, Proficiency.Beginner);
        var original = other.AssignSkill(skill, Proficiency.Intermediate);
        var service = ForProfile(member, skill);

        await service.UpdateSkillProficiencyAsync(member.Id, skill.Id, Proficiency.Expert);
        Assert.Equal(Proficiency.Expert, link.Proficiency);
        Assert.Equal(link.LastUpdatedAt, member.UpdatedAt);
        var updated = member.UpdatedAt;
        await service.UpdateSkillProficiencyAsync(member.Id, skill.Id, Proficiency.Expert);
        Assert.Equal(updated, member.UpdatedAt);
        await service.RemoveSkillAsync(member.Id, skill.Id);

        Assert.Empty(member.Skills);
        Assert.True(member.UpdatedAt > updated);
        Assert.Same(original, Assert.Single(skill.TeamMembers));
        Assert.Equal(Proficiency.Intermediate, original.Proficiency);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.RemoveSkillAsync(member.Id, skill.Id));
    }

    /// <summary>Save the whole form once, preserving unchanged assignments and removing only discarded rows.</summary>
    [Fact]
    public async Task UpdateMemberAsync_reconciles_skills_and_detects_stale_forms()
    {
        var member = Member("Casey", Sql, Payroll);
        var version = member.UpdatedAt;
        var retained = member.Skills.Single(s => s.Skill.Name == Sql.Name);
        var service = ForProfile(member, retained.Skill);
        SkillInput[] entries = [
            new(" sql ", SkillCategory.Technical, Proficiency.Beginner),
            new("Orders", SkillCategory.DomainKnowledge, Proficiency.Expert, " Sample ")
        ];

        await service.UpdateMemberAsync(member.Id, version, " Casey Example ", "  ", " Finance ", entries);

        Assert.Equal(("Casey Example", null, "Finance"), (member.Name, member.Role, member.Department));
        Assert.Same(retained, member.Skills.Single(s => s.Skill.Name == "sql"));
        Assert.Equal("Sample", member.Skills.Single(s => s.Skill.Name == "orders").Skill.BusinessApplication);
        Assert.Equal(2, member.Skills.Count);
        var savedVersion = member.UpdatedAt;
        await service.UpdateMemberAsync(member.Id, savedVersion, member.Name, member.Role, member.Department, entries);
        Assert.Equal(savedVersion, member.UpdatedAt);
        await Assert.ThrowsAsync<ProfileConflictException>(() => service.UpdateMemberAsync(member.Id, version, "Stale", null, null, []));
        Assert.Equal("Casey Example", member.Name);
        Assert.Equal(2, member.Skills.Count);
    }

    /// <summary>Archiving advances the version once without changing any saved member or skill details.</summary>
    [Fact]
    public async Task ArchiveMemberAsync_preserves_the_saved_profile_and_assignment_history()
    {
        var member = Member("Casey", "Analyst", "Operations", Payroll);
        var version = member.UpdatedAt;
        var assignment = Assert.Single(member.Skills);
        var assigned = assignment.LastUpdatedAt;
        var service = ForProfile(member);

        var result = await service.ArchiveMemberAsync(member.Id);

        Assert.Same(member, result);
        Assert.True(member.IsArchived);
        Assert.True(member.UpdatedAt > version);
        Assert.Equal(member.UpdatedAt, member.ArchivedAt);
        Assert.Equal(TimeSpan.Zero, member.ArchivedAt?.Offset);
        Assert.Equal(("Casey", "Analyst", "Operations"), (member.Name, member.Role, member.Department));
        Assert.Same(assignment, Assert.Single(member.Skills));
        Assert.Equal((Proficiency.Expert, assigned), (assignment.Proficiency, assignment.LastUpdatedAt));
        var archived = member.ArchivedAt;
        await Assert.ThrowsAsync<MemberNotFoundException>(() => service.ArchiveMemberAsync(member.Id));
        Assert.Equal(archived, member.ArchivedAt);
        Assert.Equal(archived, member.UpdatedAt);
    }

    /// <summary>Confirming an old version must not hide a newer profile, even when it has no skills.</summary>
    [Fact]
    public async Task ArchiveMemberAsync_requires_the_requested_active_member_and_checks_the_editor_version()
    {
        var member = Member("Casey");
        var service = ForProfile(member);
        var version = member.UpdatedAt;

        await Assert.ThrowsAsync<MemberNotFoundException>(() => service.ArchiveMemberAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<ProfileConflictException>(() => service.ArchiveMemberAsync(member.Id, version.AddTicks(-1)));
        Assert.False(member.IsArchived);
        Assert.Null(member.ArchivedAt);
        Assert.Equal(version, member.UpdatedAt);

        await service.ArchiveMemberAsync(member.Id, version);
        Assert.True(member.IsArchived);
    }

    /// <summary>Archived profiles behave exactly like missing profiles for both reads and writes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Unavailable_members_cannot_be_edited(bool archived)
    {
        var member = archived ? Archived("Former", Sql) : null;
        var service = ForProfile(member);
        var id = member?.Id ?? Guid.NewGuid();

        Assert.Null(await service.GetMemberForEditAsync(id));
        await Assert.ThrowsAsync<MemberNotFoundException>(() => service.AddSkillAsync(id,
            new SkillInput("New", SkillCategory.Technical, Proficiency.Expert)));
        if (member is not null)
        {
            Assert.Equal("sql", Assert.Single(member.Skills).Skill.Name);
        }
    }

    private static SkillInput[] SkillRows(int count) => Enumerable.Range(1, count)
        .Select(i => new SkillInput($"Skill {i}", SkillCategory.Technical, Proficiency.Beginner)).ToArray();

    private static TeamMemberService ForProfile(TeamMember? member, params Skill[] catalog)
    {
        var store = new Mock<IMemberProfileStore>(MockBehavior.Strict);
        store.Setup(s => s.FindAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(member);
        store.Setup(s => s.SaveAsync(It.IsAny<ProfileChange>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProfileChange change, CancellationToken _) => change.Apply(
                member?.Id == change.MemberId ? member : null,
                catalog.Where(skill => change.SkillNames.Contains(skill.Name)).ToDictionary(skill => skill.Name)));
        return new TeamMemberService(Mock.Of<ITeamDirectoryReader>(), store.Object);
    }

    private static TeamMemberService Create(params TeamMember[] members)
    {
        var reader = new Mock<ITeamDirectoryReader>();
        reader.Setup(r => r.ReadAsync(It.IsAny<DirectoryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DirectoryQuery query, CancellationToken _) => Execute(query, members));
        return new TeamMemberService(reader.Object, Mock.Of<IMemberProfileStore>(MockBehavior.Strict));
    }
}
