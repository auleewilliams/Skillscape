# Tasks: Skillscape — Team Skills Visibility Application

**Input**: Design documents from `/specs/001-skillscape-app/`
**Prerequisites**: plan.md ✅ spec.md ✅ research.md ✅ data-model.md ✅ contracts/ui-routes.md ✅ quickstart.md ✅

**Tests**: Included — TDD is NON-NEGOTIABLE per the project constitution (Principle II). Write each test group FIRST, confirm tests FAIL (Red), then implement (Green), then refactor.

**Organization**: Tasks grouped by user story for independent implementation and delivery.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies on incomplete tasks)
- **[Story]**: Which user story this task belongs to (US1–US4)
- Exact file paths included in all descriptions

---

## Phase 1: Setup

The [01 - Project Setup milestone](https://github.com/auleewilliams/Skillscape/milestone/2)
covers the solution, shared build settings and NuGet packages. The
[quickstart](quickstart.md) describes how to verify this scaffold locally.

- [x] T001 Preserve the existing `Skillscape.sln` at the repository root.
- [x] T002 Add `Skillscape.Core` and `Skillscape.Data` class libraries and the `Skillscape.Web` Blazor Web App to the solution under `src/`. The .NET 10 template for Blazor Server is `dotnet new blazor --interactivity Server --all-interactive --empty`.
- [x] T003 Add matching `Skillscape.Core.Tests`, `Skillscape.Data.Tests` and `Skillscape.Web.Tests` xUnit projects under `tests/`.
- [x] T004 Wire Data → Core, Web → Core + Data, Core.Tests → Core, Data.Tests → Data + Core, Web.Tests → Web + Core + Data.
- [x] T005 Enable Central Package Management in `Directory.Packages.props` for `Microsoft.EntityFrameworkCore.Sqlite`, `Microsoft.EntityFrameworkCore.Tools`, `MudBlazor`, `xunit`, `xunit.runner.visualstudio`, `bunit`, `Moq`, `coverlet.collector` and `Microsoft.NET.Test.Sdk`. Keep versions out of individual project files.
- [x] T006 [P] Enable nullable reference types, implicit usings, warnings as errors and the latest C# language version in `Directory.Build.props`.
- [x] T007 [P] Remove template placeholders, sample pages and unused assets. Keep a minimal local home page at `/` until T028 replaces it. Verify a clean build and test run.

**Checkpoint**: `dotnet build` and `dotnet test` both pass with no errors

---

## Phase 2: Foundational (Blocking Prerequisites)

[02 - Application Foundation](https://github.com/auleewilliams/Skillscape/milestone/3)
covers the domain model, SQLite database and MudBlazor shell. Follow the
[foundation decisions](plan.md#application-foundation) and test each
change first. Configure T016 and the factory portion of T015 before running
the T014 CLI command. Enable startup migration after T014.

**⚠️ CRITICAL**: No user story work can begin until this phase is complete

- [x] T008 [P] Create `SkillCategory` enum in `src/Skillscape.Core/Enums/SkillCategory.cs` with values: `Technical = 1`, `DomainKnowledge = 2`; add XML doc comments
- [x] T009 [P] Create `Proficiency` enum in `src/Skillscape.Core/Enums/Proficiency.cs` with ordered values: `Beginner = 1`, `Intermediate = 2`, `Expert = 3`; add XML doc comments
- [x] T010 [P] Create `TeamMember` entity in `src/Skillscape.Core/Entities/TeamMember.cs`: Id (Guid), Name (string, required), Role (string?), Department (string?), IsArchived (bool, default false), CreatedAt (DateTimeOffset), UpdatedAt (DateTimeOffset), Skills (ICollection<TeamMemberSkill>); add XML doc comments
- [x] T011 [P] Create `Skill` entity in `src/Skillscape.Core/Entities/Skill.cs`: Id (Guid), Name (string, normalised), DisplayName (string), Category (SkillCategory), BusinessApplication (string?), CreatedAt (DateTimeOffset), TeamMembers (ICollection<TeamMemberSkill>); add XML doc comments
- [x] T012 Create `TeamMemberSkill` join entity in `src/Skillscape.Core/Entities/TeamMemberSkill.cs`: TeamMemberId (Guid, FK), SkillId (Guid, FK), Proficiency (Proficiency), LastUpdatedAt (DateTimeOffset), navigation properties; add XML doc comments
- [x] T013 Create `AppDbContext` in `src/Skillscape.Data/Context/AppDbContext.cs`: configure entity tables, composite PK for TeamMemberSkill, matching global filters for active members and their assignments, all six indexes from data-model.md, cascade/restrict delete rules
- [x] T014 Add initial EF Core migration: `dotnet ef migrations add InitialCreate --project src/Skillscape.Data --startup-project src/Skillscape.Web`; verify generated migration matches data-model.md schema
- [x] T015 Configure `Program.cs` in `src/Skillscape.Web/Program.cs`: register `IDbContextFactory<AppDbContext>` with SQLite configuration from `appsettings.json`, call `db.Database.MigrateAsync()` on a dedicated startup context, register `MudBlazor` services, register application services (to be added per phase)
- [x] T016 Create `appsettings.json` connection string in `src/Skillscape.Web/appsettings.json`: `"ConnectionStrings": { "DefaultConnection": "Data Source=skillscape.db" }`
- [x] T017 Create `MainLayout.razor` in `src/Skillscape.Web/Components/Layout/MainLayout.razor`: MudBlazor `MudLayout` shell with `MudAppBar` (app title "Skillscape"), `MudNavMenu`, and `MudMainContent`; wire up `MudThemeProvider`, `MudPopoverProvider`, `MudDialogProvider` and `MudSnackbarProvider` in `App.razor`

**Checkpoint**: Run the [local verification steps](quickstart.md#run-locally).
The host applies `InitialCreate` to a fresh SQLite file, preserves data on restart
and serves the interactive MudBlazor shell. Task checks record local verification.
Follow the [development workflow](../../.specify/memory/constitution.md#development-workflow)
for hosted CI and author review before merging.

---

## Phase 3: User Story 1 — Browse Team Skills Directory (Priority: P1) 🎯 MVP

[Milestone 03](https://github.com/auleewilliams/Skillscape/milestone/4) follows
the [directory design](plan.md#team-directory-t018t029) and [route contract](contracts/ui-routes.md#get-).

**Goal**: Any visitor can open the app and see a searchable, filterable directory of all active team members and their skills.

**Independent Test**: Navigate to `/`; verify the directory renders active members with skills; verify search by name filters the list; verify category filter works; verify empty state shows when no members exist.

### Tests for User Story 1 ⚠️ Write FIRST — confirm RED before implementing

- [x] T018 [P] [US1] Write unit tests for `TeamMemberService.GetActiveMembersAsync` (returns only non-archived members, ordered by name) in `tests/Skillscape.Core.Tests/Services/TeamMemberServiceTests.cs`
- [x] T019 [P] [US1] Write unit tests for `TeamMemberService.SearchByNameAsync` (case-insensitive partial match, excludes archived) in `tests/Skillscape.Core.Tests/Services/TeamMemberServiceTests.cs`
- [x] T020 [P] [US1] Write unit tests for `TeamMemberService.FilterByCategoryAsync` (returns members with at least one skill in given category) in `tests/Skillscape.Core.Tests/Services/TeamMemberServiceTests.cs`
- [x] T021 [P] [US1] Extend the existing SQLite archive-filter test in `tests/Skillscape.Data.Tests/Context/AppDbContextTests.cs` to cover the directory reader and archived-only skills
- [x] T022 [P] [US1] Write bUnit component test for `TeamDirectory.razor`: renders member cards, search input filters list, empty state shown when no results in `tests/Skillscape.Web.Tests/Pages/TeamDirectoryTests.cs`

### Implementation for User Story 1

- [x] T023 [US1] Implement `TeamMemberService` in `src/Skillscape.Core/Services/TeamMemberService.cs`: `GetActiveMembersAsync`, `SearchByNameAsync`, `FilterByCategoryAsync` through a Core-defined persistence interface implemented in Data using a context per operation; add XML doc comments
- [x] T024 [US1] Register `TeamMemberService` as scoped in `src/Skillscape.Web/Program.cs`
- [x] T025 [P] [US1] Create `SkillChip` component in `src/Skillscape.Web/Components/Skills/SkillChip.razor`: renders a `MudChip` showing skill DisplayName, proficiency badge, and category colour
- [x] T026 [P] [US1] Create `CategoryFilter` component in `src/Skillscape.Web/Components/Directory/CategoryFilter.razor`: `MudSelect` or `MudChipSet` for Technical / Domain Knowledge filter; emits `EventCallback<SkillCategory?>`
- [x] T027 [P] [US1] Create `MemberCard` component in `src/Skillscape.Web/Components/Directory/MemberCard.razor`: displays member name, role, department, and a row of `SkillChip` components; clicking navigates to `/member/{id}`
- [x] T028 [US1] Replace `Home.razor` with `src/Skillscape.Web/Pages/TeamDirectory.razor` (`@page "/"`): `MudTextField` for name search, `CategoryFilter`, `MudGrid` of `MemberCard` items, empty state with "Add the first team member" prompt, error state with retry, "Add Team Member" `MudButton` navigating to `/member/new`
- [x] T029 [US1] Wire live name and skill search in `TeamDirectory.razor` (FR-006), debounce text input (300 ms), combine the exact skill and category filters, call `TeamMemberService` on change and update the list reactively

**Local checkpoint** — The [sample walkthrough](quickstart.md#try-the-sample-directory)
covers active members, duplicate names, skill ranking and combined filters.
Tests also cover empty and error states, paging and archive visibility.
These task checks record local verification. Hosted CI and author review
remain required before merge.

---

## Phase 4: User Story 2 — Self-Manage My Skills Profile (Priority: P2)

[Milestone 04](https://github.com/auleewilliams/Skillscape/milestone/5) follows
the [profile design](plan.md#self-managed-profiles-t030t045) and
[registration and editing contracts](contracts/ui-routes.md#get-membernew).

**Goal**: Any user can register a new team member and manage that member's skills, including free-text skill entry with autocomplete suggestions.

**Independent Test**: Navigate to `/member/new`; add a member with skills; confirm they appear in the directory. Navigate to `/member/{id}/edit`; add, update proficiency of, and remove a skill; confirm changes appear on profile and in directory.

### Tests for User Story 2 ⚠️ Write FIRST — confirm RED before implementing

- [x] T030 [P] [US2] Write unit tests for `TeamMemberService.AddMemberAsync` (trims name, rejects blank name, creates member) in `tests/Skillscape.Core.Tests/Services/TeamMemberServiceTests.cs`
- [x] T031 [P] [US2] Write unit tests for `SkillService.FindOrCreateAsync` (normalises input, returns existing skill on case-insensitive match, creates new skill for novel name) in `tests/Skillscape.Core.Tests/Services/SkillServiceTests.cs`
- [x] T032 [P] [US2] Write unit tests for `TeamMemberService.AddSkillAsync` (assigns skill with proficiency, prevents duplicate) and `RemoveSkillAsync` in `tests/Skillscape.Core.Tests/Services/TeamMemberServiceTests.cs`
- [x] T033 [P] [US2] Write unit tests for `SkillService.GetAutocompleteSuggestionsAsync` (returns matching skills ordered by DisplayName prefix, excludes skills already on the member) in `tests/Skillscape.Core.Tests/Services/SkillServiceTests.cs`
- [x] T034 [P] [US2] Write integration test confirming skill normalisation deduplication persists correctly in `tests/Skillscape.Data.Tests/Services/SkillServiceIntegrationTests.cs`
- [x] T035 [P] [US2] Write bUnit component test for `AddMember.razor`: name validation, skill chip added on autocomplete selection, form submits in `tests/Skillscape.Web.Tests/Pages/AddMemberTests.cs`
- [x] T036 [P] [US2] Write bUnit component test for `EditProfile.razor`: pre-populated skills shown, chip removal works, save navigates to profile in `tests/Skillscape.Web.Tests/Pages/EditProfileTests.cs`

### Implementation for User Story 2

- [x] T037 [US2] Implement `SkillService` in `src/Skillscape.Core/Services/SkillService.cs`: `FindOrCreateAsync` (normalise → lookup → create), `GetAutocompleteSuggestionsAsync` (prefix search on `Skill.Name`); add XML doc comments
- [x] T038 [US2] Add `AddMemberAsync`, `AddSkillAsync`, `RemoveSkillAsync`, `UpdateSkillProficiencyAsync` to `src/Skillscape.Core/Services/TeamMemberService.cs`; add XML doc comments
- [x] T039 [US2] Register `SkillService` as scoped in `src/Skillscape.Web/Program.cs`
- [x] T040 [P] [US2] Create `SkillAutocomplete` component in `src/Skillscape.Web/Components/Skills/SkillAutocomplete.razor`: wraps `MudAutocomplete<string>` with async `SearchFunc` calling `SkillService.GetAutocompleteSuggestionsAsync`; emits `EventCallback<string>` on selection; supports free-text entry for novel skill names
- [x] T041 [P] [US2] Create `ProficiencySelect` component in `src/Skillscape.Web/Components/Skills/ProficiencySelect.razor`: `MudSelect<Proficiency>` bound to a `Proficiency` value; emits `EventCallback<Proficiency>` on change
- [x] T042 [P] [US2] Create `SkillEntryRow` component in `src/Skillscape.Web/Components/Skills/SkillEntryRow.razor`: combines `SkillAutocomplete` + `ProficiencySelect` + category select + optional BusinessApplication field + remove button; used in both Add and Edit forms
- [x] T043 [US2] Create `AddMember.razor` page in `src/Skillscape.Web/Pages/AddMember.razor` (`@page "/member/new"`): name field with validation, removable `SkillEntryRow` components, "Add another skill" button, Save (pass all rows to `TeamMemberService.AddMemberAsync` to apply the `AddSkillAsync` rules atomically) with redirect to `/member/{id}`, Cancel navigates to `/`
- [x] T044 [US2] Create `EditProfile.razor` page in `src/Skillscape.Web/Pages/EditProfile.razor` (`@page "/member/{Id:guid}/edit"`): pre-loads member + skills, renders existing skills as `SkillEntryRow` (removable), allows adding new rows, Save persists all changes, Cancel returns to `/member/{Id}`, not-found guard redirects to `/`
- [x] T045 [US2] Prevent duplicate skills in the shared `ProfileForm` for `AddMember.razor` and `EditProfile.razor`. Show a `MudSnackbar` warning ("You've already added this skill") when a normalized name repeats or the member service reports a duplicate.

**Local checkpoint** — The [profile walkthrough](quickstart.md#register-and-edit-a-profile)
covers creation, autocomplete, duplicate feedback, editing and conflict
recovery. Open directories reflect saved changes. Registration and editing
share one form and one transaction per save. These checks record local
verification. Hosted CI and author review remain required before merge.

---

## Phase 5: User Story 3 — View Individual Team Member Profile (Priority: P3)

[Milestone 05](https://github.com/auleewilliams/Skillscape/milestone/6) follows
the [profile design](plan.md#member-profiles-t046t050) and
[profile route contract](contracts/ui-routes.md#get-memberid).

**Goal**: Any visitor can click a team member in the directory and see their complete skill profile with skills grouped by category.

**Independent Test**: Navigate to `/member/{id}`; verify all skills are displayed with proficiency and category; verify Technical and Domain Knowledge sections are visually distinct; verify not-found state for unknown id; verify empty skills state shows with prompt to edit.

### Tests for User Story 3 ⚠️ Write FIRST — confirm RED before implementing

- [x] T046 [P] [US3] Write unit tests for `TeamMemberService.GetMemberProfileAsync` (returns member + grouped skills, returns null for unknown id, excludes archived) in `tests/Skillscape.Core.Tests/Services/TeamMemberServiceTests.cs`
- [x] T047 [P] [US3] Write bUnit component test for `MemberProfile.razor`: grouped skills render, not-found state renders for null model, empty-skills state shown with edit link in `tests/Skillscape.Web.Tests/Pages/MemberProfileTests.cs`

### Implementation for User Story 3

- [x] T048 [US3] Add `GetMemberProfileAsync(Guid id)` to `src/Skillscape.Core/Services/TeamMemberService.cs`: returns `TeamMember` with eagerly-loaded `TeamMemberSkill` and `Skill`; returns `null` for unknown or archived id; add XML doc comments
- [x] T049 [P] [US3] Create `SkillCategoryGroup` component in `src/Skillscape.Web/Components/Profile/SkillCategoryGroup.razor`: renders a headed section (Technical or Domain Knowledge) containing a `MudGrid` of `SkillChip` components
- [x] T050 [US3] Create `MemberProfile.razor` page in `src/Skillscape.Web/Pages/MemberProfile.razor` (`@page "/member/{Id:guid}"`): loads member profile, renders name/role/department header, two `SkillCategoryGroup` sections (hidden if empty category), empty-skills state with link to `/member/{Id}/edit`, not-found state with link to `/`, "Edit Profile" button, back link to `/`

**Local checkpoint** — The [profile walkthrough](quickstart.md#view-a-member-profile)
covers both categories, filtering, editing, empty profiles and unknown IDs.
Local tests also cover archived profiles, retry, cancellation and live
updates. The directory, registration and editing remain independently
usable. Hosted CI and author review remain required before merge.

---

## Phase 6: User Story 4 — Find Who Knows a Specific Skill (Priority: P4)

[Milestone 06](https://github.com/auleewilliams/Skillscape/milestone/7) follows
the [expert finder design](plan.md#expert-finder-t051t055) and
[directory contract](contracts/ui-routes.md#get-).

**Goal**: A visitor can search by skill name from the team directory and see all members who have that skill, ordered by proficiency (Expert first).

**Independent Test**: Type a skill name on `/` and choose its suggestion. Verify that only members with that skill appear, ordered Expert → Intermediate → Beginner. Verify the no-results message for an unknown skill.

### Tests for User Story 4 ⚠️ Write FIRST — confirm RED before implementing

- [x] T051 [P] [US4] Write unit tests for `SkillService.FindMembersBySkillAsync` (returns members with matching skill, ordered by Proficiency descending, excludes archived) in `tests/Skillscape.Core.Tests/Services/SkillServiceTests.cs`
- [x] T052 [P] [US4] Write integration test confirming proficiency ordering in SQLite query in `tests/Skillscape.Data.Tests/Services/SkillServiceIntegrationTests.cs`
- [x] T053 [P] [US4] Write bUnit component test for skill-search mode in `TeamDirectory.razor`: results ordered correctly, no-results message shown in `tests/Skillscape.Web.Tests/Pages/TeamDirectoryTests.cs`

### Implementation for User Story 4

- [x] T054 [US4] Add `FindMembersBySkillAsync(string skillName)` to `src/Skillscape.Core/Services/SkillService.cs`: normalise input, query `TeamMemberSkill` joined to `Skill` by normalised name, order by `Proficiency` descending, exclude archived members; add XML doc comments
- [x] T055 [US4] Add skill-search mode to `TeamDirectory.razor`: when search input matches an exact skill name (detected by selecting from autocomplete suggestions), switch to skill-search results showing member cards with proficiency label, ordered Expert → Intermediate → Beginner; "no results" message when skill has no members

**Local checkpoint** — The [expert finder walkthrough](quickstart.md#find-who-knows-a-skill)
covers exact selection, proficiency ordering, combined filters and no results.
Tests also cover archive visibility, paging and changes to the last assignment.
All four stories were checked locally. Hosted CI and author review remain
required before merge.

---

## Phase 7: Polish & Cross-Cutting Concerns

[Milestone 07](https://github.com/auleewilliams/Skillscape/milestone/8) follows
the [archive plan](plan.md#member-archiving-t056t059)
and the [edit route contract](contracts/ui-routes.md#get-memberidedit).

**Purpose**: Archive functionality, WCAG compliance verification, performance profiling, and final code quality pass.

- [x] T056 [P] Add `ArchivedAt (DateTimeOffset?)` field to `TeamMember` entity in `src/Skillscape.Core/Entities/TeamMember.cs`; add EF Core migration `AddArchivedAt`
- [x] T057 [P] Write unit tests for `TeamMemberService.ArchiveMemberAsync` in `tests/Skillscape.Core.Tests/Services/TeamMemberServiceTests.cs`
- [x] T058 Implement `ArchiveMemberAsync(Guid id)` in `src/Skillscape.Core/Services/TeamMemberService.cs`: sets `IsArchived = true`, `ArchivedAt = DateTimeOffset.UtcNow`, updates `UpdatedAt`
- [x] T059 [P] Add "Archive Member" action to `EditProfile.razor` with `MudDialog` confirmation prompt; on confirm calls `ArchiveMemberAsync` and redirects to `/`

[Milestone 08](https://github.com/auleewilliams/Skillscape/milestone/9)
tracks the [MVP validation tasks](plan.md#mvp-validation-t060t064) in this phase.

- [x] T060 [P] Apply XML documentation comments to all remaining public types and methods across `src/Skillscape.Core/` and `src/Skillscape.Data/` not yet documented
- [x] T061 [P] Review all Blazor components for WCAG 2.1 AA compliance: verify `aria-label` attributes on icon buttons, keyboard navigation on `MudAutocomplete` and `MudSelect`, colour contrast on `SkillChip` proficiency badges
- [x] T062 [P] Profile SQLite query performance: seed 500 `TeamMember` records with 20 skills each; run directory load, name search, category filter, and skill search queries; confirm all complete under 50ms
- [x] T063 [P] Add development data seeder: in `src/Skillscape.Web/Program.cs` under `if (app.Environment.IsDevelopment())`, seed 10 sample members with varied skills so the app starts with visible data locally
- [x] T064 Follow `specs/001-skillscape-app/quickstart.md` end-to-end in a fresh environment; fix any discrepancies found

**Local checkpoint** — The [quickstart](quickstart.md#archive-a-member)
covers cancellation, stale edits, confirmation and updates across tabs.
The [archive verification record](checklists/milestone-07.md) includes
SQLite upgrade checks. The [MVP validation record](checklists/milestone-08.md)
includes fresh-checkout results, coverage, accessibility checks and query timings.
Hosted CI and author review remain required before merge. The
[access decision](checklists/requirements.md#access-policy) remains open.

---

## Phase 8: Directory discovery

Follow the [discovery plan](plan.md#directory-discovery-t065t067) and
[route contract](contracts/ui-routes.md#get-) after T064. Write the
corresponding tests before each change.

- [x] T065 [US1] Extend `DirectoryQuery` and SQLite reads to match roles, departments and business applications. Highlight the matching card text in `MemberCard` and `SkillChip`. Cover ranking, filters and archive visibility in Core, SQLite and bUnit.
- [x] T066 [US3, US4] Start a fresh exact skill search from a `SkillChip` on `TeamDirectory` or `MemberProfile`. Test keyboard-accessible controls, navigation and filter replacement.
- [x] T067 [US4] Count exact skill holders by proficiency before paging in `DirectoryQuery` and add a level filter to `TeamDirectory`. Test combined filters, paging, refresh and clearing in Core, SQLite and bUnit.

**Local checkpoint** — See the [walkthrough](quickstart.md#try-directory-discovery)
and [verification results](plan.md#directory-discovery-t065t067). Hosted CI
and author review remain required before merge.

---

## Phase 9: Shared skill warnings and error logging

Follow the [plan](plan.md#shared-skill-warnings-and-error-logging-t069t070).
T068 is reserved for the private trial on `t3/private-lan-trial`. Write the
corresponding tests before each change.

- [x] T069 [US2] Reject conflicting details for a shared skill in `TeamMemberService` before saving. Show the shared details in `ProfileForm` and `SkillEntryRow` and accept them on the next Save. Cover Core, SQLite rollback and bUnit.
- [x] T070 Log failures handled in `TeamDirectory`, `ProfileLoader`, `ProfileForm` and `SkillAutocomplete` without personal details. Test levels, messages and the expected outcomes that stay unlogged.

**Local checkpoint** — Hosted CI and author review remain required before merge.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: No dependencies — start immediately
- **Foundational (Phase 2)**: Depends on Phase 1 — **BLOCKS all user stories**
- **US1 (Phase 3)**: Depends on Phase 2 — no dependency on other user stories
- **US2 (Phase 4)**: Depends on Phase 2 — no dependency on US1 (independently testable; integrates with directory naturally)
- **US3 (Phase 5)**: Depends on Phase 2 — benefits from US2 having created profile data but independently testable with seeded data
- **US4 (Phase 6)**: Depends on Phase 2 — uses `SkillService` introduced in US2; start after T037
- **Polish (Phase 7)**: Depends on all desired user stories being complete
- **Directory discovery (Phase 8)**: Builds on the verified MVP and its exact skill search
- **Shared skill warnings and error logging (Phase 9)**: Builds on the profile form and directory

### Within Each User Story

1. Write tests FIRST — verify they FAIL (Red)
2. Models / entities before services
3. Services before components
4. Components before pages
5. Story complete and all tests Green before moving to next priority

### Parallel Opportunities

- T008, T009, T010, T011 — all entity/enum definitions: run in parallel
- T018–T022 — all US1 test writing: run in parallel
- T025, T026, T027 — all US1 leaf components (no inter-dependency): run in parallel
- T030–T036 — all US2 test writing: run in parallel
- T040, T041, T042 — all US2 sub-components: run in parallel
- T046, T047 — US3 test writing: run in parallel
- T051, T052, T053 — US4 test writing: run in parallel
- T057, T060, T061, T062, T063 — all Polish tasks with no blocking dependency: run in parallel

---

## Parallel Example: User Story 1

```
# Write all US1 tests together (all in different files):
T018 — TeamMemberServiceTests (GetActiveMembersAsync)
T019 — TeamMemberServiceTests (SearchByNameAsync)
T020 — TeamMemberServiceTests (FilterByCategoryAsync)
T021 — AppDbContextTests (global query filter)
T022 — TeamDirectoryTests (bUnit component)

# After T023 (service impl) — build leaf components in parallel:
T025 — SkillChip.razor
T026 — CategoryFilter.razor
T027 — MemberCard.razor
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Complete Phase 1: Setup
2. Complete Phase 2: Foundational
3. Complete Phase 3: User Story 1 (directory browse)
4. **STOP and VALIDATE**: demo the searchable directory with seeded data
5. Keep demos local and synthetic until authentication and data protection are resolved and deployment is authorized.

### Incremental Delivery

1. Phase 1 + 2 → foundation ready
2. + Phase 3 (US1) → **browsable directory MVP** ✅ demo
3. + Phase 4 (US2) → members can self-register and manage skills ✅ demo
4. + Phase 5 (US3) → full profile view ✅ demo
5. + Phase 6 (US4) → skill-first expert finder ✅ demo
6. + Phase 7 → archiving and local quality checks. The [access decision](checklists/requirements.md#access-policy) remains open.
7. + Phase 8 → search more fields, open skill searches from cards and profiles, and filter by proficiency.

### Parallel Team Strategy

With two or more developers — after Phase 2 completes:
- **Developer A**: US1 (directory) → US4 (skill search, extends directory)
- **Developer B**: US2 (self-manage) → US3 (profile view)

Stories integrate cleanly since US3 (profile) is a read-only companion to US2's data.

---

## Notes

- **[P]** tasks operate on different files with no shared in-progress dependencies
- **[Story]** label maps every task to its user story for traceability
- Constitution Principle II (TDD) is non-negotiable — every implementation phase is preceded by its test group
- Each user story phase ends with a named checkpoint — stop and validate before proceeding
- Commit after each logical group (e.g., after all US1 tests pass green, after each component)
- Archive functionality (Phase 7) follows the four independently usable stories.

---

## Summary

| Phase | Story | Tasks | Parallel Tasks |
|-------|-------|-------|---------------|
| 1 — Setup | — | T001–T007 | T006, T007 |
| 2 — Foundational | — | T008–T017 | T008–T011 |
| 3 — US1 Directory | P1 | T018–T029 | T018–T022, T025–T027 |
| 4 — US2 Self-Manage | P2 | T030–T045 | T030–T036, T040–T042 |
| 5 — US3 Profile | P3 | T046–T050 | T046–T047, T049 |
| 6 — US4 Skill Search | P4 | T051–T055 | T051–T053 |
| 7 — Polish | — | T056–T064 | T057, T060–T063 |
| 8 — Directory discovery | P1, P3, P4 | T065–T067 | — |
| 9 — Skill warnings and logging | P2 | T069–T070 | — |
| **Total** | | **69 tasks** | **28 parallelisable** |
