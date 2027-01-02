# Implementation Plan: Skillscape — Team Skills Visibility Application

**Branch**: `001-skillscape-app` | **Date**: 2026-04-09 | **Spec**: [spec.md](./spec.md)
**Input**: Feature specification from `/specs/001-skillscape-app/spec.md`

## Summary

Build a browser-based internal web application that replaces a team skills Excel spreadsheet. Team members self-register, maintain their own skill profiles (technical and domain/application knowledge), and the full team's skills are immediately browsable and searchable by anyone with access. The specification proposes open access. Authentication and protection of personal data remain unresolved under the constitution. Limit the foundation to local development with synthetic data.

## Technical Context

**Language/Version**: C# / .NET 10
**Primary Dependencies**: ASP.NET Core 10, Blazor Server, Entity Framework Core 10 (SQLite provider), MudBlazor (component library), xUnit, bUnit
**Package Management**: NuGet Central Package Management — all package versions declared in `Directory.Packages.props` at solution root; individual project files omit `Version` attributes
**Storage**: SQLite (file-based, zero-configuration; appropriate for up to 500 team members, single-tenant)
**Testing**: xUnit (unit/integration), bUnit (Blazor component tests), Moq (test doubles)
**Target Platform**: Web browser — desktop/laptop (Blazor Server, served from ASP.NET Core host)
**Project Type**: Web application (internal, single-tenant)
**Performance Goals**: Directory page loads in <1s for 500 members; skill search returns results within 200ms
**Constraints**: API/query responses <200ms p95; perceived UI interaction <100ms; DB queries <50ms; no external network calls required at runtime
**Scale/Scope**: ~500 team members, ~50 skills per member, single organisation, single deployment

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-checked after Phase 1 design.*

| Principle | Status | Notes |
|-----------|--------|-------|
| I — Code Quality | PASS | XML docs on all domain types and public services; proficiency/category as enums (no magic strings); SRP enforced via layered architecture |
| II — TDD (NON-NEGOTIABLE) | Local checks passed | [Core coverage and SQLite integration tests](checklists/milestone-08.md#build-and-startup) meet the local requirements. Hosted CI remains a merge gate. |
| III — UX Consistency | Reviewed locally | [T061](checklists/milestone-08.md#accessibility-review) covers control names, keyboard use and contrast in Chromium. Full conformance remains unverified. |
| IV — Performance | Measured locally | [T062](checklists/milestone-08.md#sqlite-profiling) met the SQLite target on the specified dataset. Other figures remain targets outside the tested conditions. |
| V — Clean Architecture | PASS | Web references Data and Core. Data references Core. Core has no infrastructure dependencies. |
| Security & Data | Open | The constitution requires authentication, authorization and encryption of sensitive data. No deployment or real personnel data until the team resolves the conflict with FR-002. |

The [directory discovery checks](#directory-discovery-t065t067) extend
the MVP verification under the same local access restriction.

### Local security review

Branch `t3/security-review-fixes` follows the [local-only restriction](checklists/requirements.md#access-policy)
for [FR-001 through FR-015](spec.md#functional-requirements). This follow-up to
T015–T016, T038 and T043–T044 keeps the existing access decision open.

- Restrict the Web host to loopback clients and HTTPS, including Blazor
  transports. Check browser origins against the local site. Keep the
  localhost launch profile and synthetic walkthroughs working.
- Bound the number of skill rows a circuit can add and enforce the same
  limit in Core. Allow up to 100 skills, twice the expected profile size.
  Preserve larger existing profiles and allow edits that don't increase
  their size. Never truncate assignments.

## Application foundation

- Use client-generated `Guid` identifiers for members and skills, including
  [member routes](contracts/ui-routes.md). Use the [data model](data-model.md)
  for lengths, enum values, key order and deletion rules. Only `Skill.Name`
  is unique among names. The member name index allows duplicates.
- Core validates entity input and owns the application interfaces. The
  application services consume focused persistence interfaces defined in Core.
  Data implements them with EF Core. Web composes the dependencies.
- Web registers `IDbContextFactory<AppDbContext>` with SQLite. Each operation
  creates and asynchronously disposes its own context, awaits its queries and
  materializes results before returning. Never hold a context in a component
  or circuit-scoped service. Overlapping operations use different contexts.
- Register the factory and configure `DefaultConnection` before generating
  `InitialCreate` so EF tooling can use the Web startup project. The host
  applies migrations once at startup with a separate, short-lived context
  before accepting requests. The default relative SQLite path is resolved
  from the Web content root. Tests override it with isolated databases.
- T010, T012 and T013 on `t3/implement-milestone-2` also cover direct
  assignment edits under [FR-003 and FR-014](spec.md#functional-requirements).
  Load the owning member with the assignment so the same domain rule
  updates both timestamps. Check the original profile version and archive
  status on write. A conflicting save must roll back both changes.
- T028 replaced the landing page with the directory. The MudBlazor providers and router share the
  interactive server render mode in `App.razor`. The shell uses a light
  palette and does not subscribe the circuit to system theme changes.

## Team directory (T018–T029)

- The [US1 acceptance scenarios](spec.md#user-story-1---browse-team-skills-directory-priority-p1)
  and FR-006 require searching for skill names as well as member names.
  [Directory controls](contracts/ui-routes.md#get-) combine partial text,
  a single exact skill and a category. The [expert finder](#expert-finder-t051t055)
  uses the same controls and cards.
- [T023's issue](https://github.com/auleewilliams/Skillscape/issues/26)
  proposed injecting the context into Core. That would introduce a cycle.
  The scoped `TeamMemberService` uses a reader defined in Core. The Data
  implementation uses a fresh context per read and a deferred SQLite
  transaction. A read sees committed data without reserving the writer slot.
- Data projects active profiles with their matching proficiency scores and
  reads the distinct skill names used by active members. Core applies
  case-insensitive Unicode name matching and ranks the candidates before
  paging. Only the resulting 12 cards need assignment details. The directory
  shows three skills per category initially, prioritizing matches, and can
  expand the remaining skills inline.
- Prepare the skill selector and card queries after migration to move compilation
  off the first page request. Each read still gets fresh results from its own
  SQLite snapshot. Yield before starting SQLite work so Blazor can render
  while the provider executes the queries.
- Query filters protect both members and assignments. Keep an empty
  directory distinct from a filtered search with no matches. Ignore stale
  completions when the filter changes and keep the inputs available on errors.
- Directory actions link to the [member routes](contracts/ui-routes.md#navigation-structure).
  The [sample directory](quickstart.md#try-the-sample-directory)
  is a separate local example. Only [Development seeding](#mvp-validation-t060t064)
  may add samples at startup.

## Self-managed profiles (T030–T045)

[Milestone 04](https://github.com/auleewilliams/Skillscape/milestone/5) implements
[US2](spec.md#user-story-2---self-manage-my-skills-profile-priority-p2) on
`t3/implement-milestone-4`. The [route contract](contracts/ui-routes.md)
applies to local development with synthetic data only. The access policy
decision remains open.

- Share the same form and skill rows between registration and editing. Keep
  the form separate from the saved member until Save. A member may have no
  skills. Each entered skill needs a name, category and proficiency.
- Suggest up to ten prefix matches held by active members, excluding skills
  already in the form. A normalized name identifies one shared catalog entry.
  Keep its original spelling, category and application when it is reused.
  Only proficiency belongs to the assignment.
- Submit all rows to the member service together. Apply the same rules as
  individual assignment changes, with one transaction per Save. Separate
  commits for the member and each skill would leave partial profiles on
  failure. Core validates the changes. Data reserves SQLite's writer slot
  before checking the active member, comparing the original `UpdatedAt`
  and resolving catalog names. No transaction spans user input.
- Restrict both sides of the edit query to the requested member. Check for
  duplicate names using just the other active names, with case-insensitive
  Unicode comparison in Core. This avoids loading the directory and its
  assignments on every name check.
- After a form commits, notify open directory views on the same Blazor host
  with the member ID. Each view reads its own filtered page again. Unsubscribe
  on disposal. Editors keep their drafts until an explicit reload.
- Save opens the member's profile. For an unavailable edit target, follow
  T044 and return to the directory with a "Member not found" notice.

## Member profiles (T046–T050)

[Milestone 05](https://github.com/auleewilliams/Skillscape/milestone/6) implements
[US3](spec.md#user-story-3---view-individual-team-member-profile-priority-p3)
and FR-008 on `t3/implement-milestone-5`. Follow the
[profile route contract](contracts/ui-routes.md#get-memberid) and the
[local data restrictions](#constitution-check).

- Use the same single-member read for viewing and editing. The existing
  profile store loads the active member, assignments and catalog entries
  together. Unknown and archived IDs have the same unavailable state.
- T048 returns a `TeamMember`. For T046, group its loaded assignments by
  category and sort each group by normalized skill name. Keep the original
  spelling, proficiency and optional application visible on every chip.
  The [data model](data-model.md) has no separate expertise notes field.
- The profile owns the member route. Keep the directory's filters and
  page in the viewer's Blazor circuit when they open a profile and return.
  Load the complete profile independently of those filters. Refresh open
  views when that member is saved, leaving edit drafts alone.

## Expert finder (T051–T055)

[Milestone 06](https://github.com/auleewilliams/Skillscape/milestone/7) implements
[US4](spec.md#user-story-4---find-who-knows-a-specific-skill-priority-p4)
and FR-012 on `t3/implement-milestone-6`. Follow the
[directory contract](contracts/ui-routes.md#get-) and the
[local data restrictions](#constitution-check).

- Keep the partial name and skill search from US1. Offer prefix suggestions
  from the active skills already loaded for the selector. Choosing a suggestion
  sets the exact skill filter and frees the text field for further refinement.
- Use `SkillService.FindMembersBySkillAsync` and the directory reader for
  exact searches. Look up the normalized skill name and order active
  assignments by proficiency in SQLite. Keep the directory's name ordering
  for ties, paging, category filters and profile links.
- Show the selected skill's level on every result card. Retain the selection
  if a profile update removes the last match, so the viewer can change or
  clear the search.

## Member archiving (T056–T059)

[Milestone 07](https://github.com/auleewilliams/Skillscape/milestone/8) on
`t3/implement-milestone-7` follows the four stories above and implements
[FR-014](spec.md#functional-requirements). The [local data restrictions](#constitution-check)
still apply.

- Confirm archiving in the [editor](contracts/ui-routes.md#get-memberidedit).
  Archive the saved profile, preserving assignments and ignoring unsaved form
  fields. Use the existing transactional profile change and check the version
  the editor loaded. Notify open views only once the change commits.
- Add the nullable [archive timestamp](data-model.md#teammember) in a separate
  migration. The original archive operation recorded its time in `UpdatedAt`
  and protected the record from edits. Copy that value for existing archives.

## MVP validation (T060–T064)

[Milestone 08](https://github.com/auleewilliams/Skillscape/milestone/9)
covers XML documentation, accessibility, SQLite profiling, Development
seeding and the fresh-checkout walkthrough. Milestone 07 landed the
implementation and recorded its initial checks. The
[MVP validation record](checklists/milestone-08.md) captures the rerun.

- T063 supersedes the earlier empty-start convention for Development only.
  After migration, seed ten synthetic profiles together only if there are
  **no** members (including archived members) and no catalog entries.
  Allow `SeedDevelopmentData=false` for an empty walkthrough. Leave other
  environments and the separate sample walkthrough unseeded.
- Check Core and Data XML documentation, keyboard access, control names and
  contrast. Measure the directory's actual paged operations on a migrated
  SQLite file with 500 members and 10,000 assignments. Separate first-use
  costs from repeated timings. Verify the quickstart from a fresh checkout.

## Directory discovery (T065–T067)

Branch `t3/ux-improvements-pr` extends [US1, US3 and US4](spec.md#user-scenarios--testing-mandatory)
under [FR-006 and FR-012](spec.md#functional-requirements). Follow the
[directory contract](contracts/ui-routes.md#get-) and the
[Constitution Check](#constitution-check). Keep synthetic data on local HTTPS.

- Match roles and departments alongside names in Core. Score an application
  match like a skill match in the selected category. Use the same Unicode
  comparison for application names in memory and in SQLite. Match catalog
  entries once in a subquery so a popular application does not require a
  comparison for each assignment. Highlight literal matches on cards and
  keep relevant skills visible before expansion.
- Use the shared skill chip on cards and profiles to start an exact search.
  Keep search state in the viewer's circuit and leave ordinary profile links,
  the back link and form controls independent of this action.
- Count proficiency levels on the filtered set of exact skill holders before
  narrowing to one level and paging. Reuse the existing candidate projection
  and SQLite snapshot. Load assignments only for the resulting page.
  `ProficiencyFilter` uses the same MudBlazor chips as the category filter
  to show counts and an **All levels** choice. The profile editor still
  requires a single declared level.

**Local verification, 2026-12-30.** Each change began with failing tests.
The Release build, formatting and all 245 tests passed. Core covered 297
of 298 lines. EF found no pending model changes. The slowest individual
read in the [SQLite profiler](quickstart.md#profile-the-directory) took
24.55 ms in a sequential run with 500 members and 10,000 assignments.

The [directory walkthrough](quickstart.md#try-directory-discovery) covers
the three changes. Keyboard and layout checks ran in Chromium, Firefox and
WebKit. Two Chromium tabs verified live counts after edits and archiving.
Manual screen reader testing remains open. Full WCAG conformance is unverified.

## Shared skill warnings and error logging (T069–T070)

Branch `t3/skill-warning-and-logging` extends [US2](spec.md#user-story-2---self-manage-my-skills-profile-priority-p2)
under [FR-010, FR-011 and FR-013](spec.md#functional-requirements). Follow the
[registration contract](contracts/ui-routes.md#get-membernew) and the
[Constitution Check](#constitution-check). Keep synthetic data on local HTTPS.

- The first member to enter a skill fixes its details for everyone.
  Suggestions omit skills without active holders, so a later entry could
  silently take on an unexpected category or application. Compare the
  submitted rows with the catalog in Core, inside the existing write
  transaction and before changing the member. Report every conflicting
  skill together. The form replaces those rows with the shared details and
  waits for another Save. Correcting the catalog itself needs its own spec.
- Log each failure that a component turns into a recoverable message, with
  its exception. Use Error for failed loads, saves and archives and Warning
  for optional checks. Identify members by ID only. Leave out names, search
  text and skills. Validation, stale edits and cancelled reads are ordinary
  outcomes and aren't logged. Log storage and retention remain part of
  [deployment planning](https://github.com/auleewilliams/Skillscape/issues/81).

**Local verification, 2027-01-01.** Each change began with failing tests.
The Release build, formatting and all 252 tests passed. Core covered 311
of 312 lines. EF found no pending model changes. A Chromium run against a
disposable database covered the warning, the second Save, a 420 px layout
and the log entry for a failed directory read. Manual screen reader testing
remains open.

## Project Structure

### Documentation (this feature)

```
specs/001-skillscape-app/
+-- plan.md              # This file
+-- research.md          # Phase 0 output
+-- data-model.md        # Phase 1 output
+-- quickstart.md        # Phase 1 output
+-- examples/            # Optional local walkthrough with synthetic directory data
+-- contracts/           # Phase 1 output
|   +-- ui-routes.md
+-- tasks.md             # Implementation tasks and progress
```

### Source Code (repository root)

```
src/
+-- Skillscape.Core/             # Domain entities, enums, application services, interfaces
|   +-- Entities/
|   +-- Enums/
|   +-- Models/
|   +-- Services/
|   +-- Interfaces/
+-- Skillscape.Data/             # EF Core DbContext, migrations, repository implementations
|   +-- Context/
|   +-- Migrations/
|   +-- Repositories/
+-- Skillscape.Web/              # Blazor Server app - pages, components, DI wiring
    +-- Components/
    |   +-- Layout/
    |   +-- Directory/
    |   +-- Profile/             # Profile reading, skill sections and shared form
    |   +-- Skills/
    +-- Pages/                   # Routable pages, including TeamDirectory at /
    +-- Program.cs

tests/
+-- Skillscape.Core.Tests/       # Unit tests for domain logic and application services
+-- Skillscape.Data.Tests/       # SQLite in-memory and temporary-file integration tests
+-- Skillscape.Web.Tests/        # bUnit component tests and in-process Web host tests

Directory.Packages.props         # Central Package Management - all NuGet versions declared here
Directory.Build.props            # Shared MSBuild properties (TreatWarningsAsErrors, Nullable, etc.)
Skillscape.sln
```

**Structure Decision**: Three-project source layout (Core / Data / Web) maps directly to Clean Architecture layers. Tests mirror the source projects one-to-one. Blazor Server is chosen over Blazor WASM to avoid a separate API project and to keep server-side data access simple and fast.
