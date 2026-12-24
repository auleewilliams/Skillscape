# Working with agents

## Entry points

[AGENTS.md](../AGENTS.md) is the shared project guidance.
[CLAUDE.md](../CLAUDE.md) imports it for Claude Code, and
[Copilot instructions](../.github/copilot-instructions.md) point to it for GitHub
Copilot. For another tool, explicitly provide `AGENTS.md` and the relevant spec;
do not assume the tool automatically loads a filename it does not support.

File conventions follow the official documentation for
[Codex](https://learn.chatgpt.com/docs/agent-configuration/agents-md),
[Claude Code](https://code.claude.com/docs/en/memory), and
[GitHub Copilot](https://docs.github.com/en/copilot/how-tos/copilot-on-github/customize-copilot/add-custom-instructions/add-repository-instructions).
No hooks, credentials, permission overrides, or tool installations are required by
these artifacts. To check loading, start a fresh agent session at the repository
root and ask it to name the instruction files it loaded and summarize the current
project state. File checks alone do not verify a particular client's behavior.

## Starting a task

Read the [constitution](../.specify/memory/constitution.md), then the relevant
feature spec, plan, and tasks. For the current feature these live in
[`specs/001-skillscape-app/`](../specs/001-skillscape-app/).

Useful inspection commands from the repository root:

```sh
git status --short
git branch --show-current
rg --files --hidden -g '!.git'
dotnet --info
dotnet sln Skillscape.sln list
```

The solution contains Core, Data and Web with matching test projects. The
[team directory](../specs/001-skillscape-app/plan.md#team-directory-t018t029)
has tests for matching and ranking, SQLite visibility and concurrency, host
routing and component interaction. The [profile workflow](../specs/001-skillscape-app/quickstart.md#register-and-edit-a-profile)
also covers registration, skill suggestions and editing. Tests exercise
rollback, concurrent saves, archive protection and stale forms against
isolated SQLite files. Put routable components in `src/Skillscape.Web/Pages/`.
`MemberProfile.razor` owns the [full profile](../specs/001-skillscape-app/quickstart.md#view-a-member-profile)
at `/member/{Id:guid}`. Keep the directory's filters and page scoped to the
viewer's circuit. Open directories and the affected profile refresh after a
save or [archive](../specs/001-skillscape-app/quickstart.md#archive-a-member) commits.

For an implementation request, select a bounded task or story and its acceptance
criteria. Write behavior tests first, observe their expected failure, implement,
then refactor and rerun checks. Put tests in the Core/Data/Web test project that
matches the code under test.

## Build and test commands

Use the [quickstart](../specs/001-skillscape-app/quickstart.md) for the .NET 10
SDK and local HTTPS setup. To reproduce the [CI workflow](../.github/workflows/ci.yml)
from the repository root, run the following commands.

```sh
dotnet restore Skillscape.sln
dotnet build Skillscape.sln --configuration Release --no-restore
dotnet format Skillscape.sln --verify-no-changes --no-restore
dotnet test Skillscape.sln --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
```

`dotnet run --project src/Skillscape.Web` starts the local host and applies pending
migrations. Use the HTTPS launch profile directly on localhost. Keep the
loopback and origin checks enabled in every environment. Do not use a proxy
or tunnel to share this demo.

Restore audits direct and transitive dependencies. Review a failing package
with `dotnet nuget why Skillscape.sln <package-id>` and update the version in
`Directory.Packages.props`. Keep warnings as errors in `Directory.Build.props`.
Use `dotnet test Skillscape.sln --list-tests` to inspect test discovery. Verify
results from all three test projects.

The Web host resolves the default SQLite file relative to its content root.
Use the [quickstart](../specs/001-skillscape-app/quickstart.md#sqlite-and-migrations)
to override the database for a test run. Check the model against the migration
snapshot with the repository's EF tool.

```sh
dotnet tool restore
dotnet ef migrations has-pending-model-changes --project src/Skillscape.Data --startup-project src/Skillscape.Web
```

Use `Database.MigrateAsync()` in SQLite integration tests so schema changes
exercise the actual migrations. Keep tests isolated from development data and
never reset a database as a routine check. For business logic, use the
quickstart's coverage command and check the number of executable lines.
Run the [SQLite profiler](../specs/001-skillscape-app/quickstart.md#profile-the-directory)
for changes to directory queries. Compare timings under similar conditions
and record the machine, workload and any queries at or above 50 ms.

## Existing Spec Kit integration

The repository already contains Spec Kit templates, PowerShell scripts, and Claude
skills. Prefer those artifacts over introducing a second planning system.

- Read the relevant `.claude/skills/speckit-*/SKILL.md` before running its workflow.
- `pwsh` is required by the configured integration. The shell wrapper at
  `.specify/integrations/claude/scripts/update-context.sh` delegates to
  `.specify/scripts/bash/update-agent-context.sh`, which is absent in this checkout.
- Context refreshes can edit instruction files. Inspect the script and its selected
  feature before running it; review the diff afterward and preserve the `AGENTS.md`
  import and curated guidance. Do not refresh context just to format documentation.
- Existing task IDs are the progress record. Avoid maintaining a competing task
  list in the agent instructions or checking tasks off without verification.

## Known document conflicts

These observations are not approved changes to the spec or constitution. Resolve
each conflict in the owning documents when the relevant work is undertaken; do not
quietly encode a new requirement in application code. Independent work can proceed.

| Topic | Evidence | Required handling |
| --- | --- | --- |
| Authentication and personal data | The constitution requires authentication, authorization and encryption. FR-002 proposes unauthenticated access. | Keep the app local and synthetic. [Microsoft Entra ID is planned for deployment](../specs/001-skillscape-app/checklists/requirements.md#access-policy). Obtain a project decision on access and data protection. Use the constitution's amendment process for any policy change. |

The [foundation design](../specs/001-skillscape-app/plan.md#application-foundation)
resolves the earlier conflicts over member IDs, persistence boundaries and
context lifetime. Both member routes and the model use `Guid`. Keep EF in Data
and the Web composition root. Use a factory-created context for each operation.
The [archive plan](../specs/001-skillscape-app/plan.md#member-archiving-t056t059)
retains assignments and adds `ArchivedAt` in a separate migration.
There is no restore workflow. Use `SeedDevelopmentData=false` when checking
the empty directory with a fresh local database.

## Handoffs and reviews

Use the [handoff template](templates/agent-handoff.md) for substantial unfinished
work. Keep handoff notes with the relevant feature or in the task conversation;
do not commit machine-specific paths, secrets, or speculative success claims.
For parallel work, agree on file ownership and dependencies first. Shared files
such as `Program.cs`, package properties, migrations, and task lists need an owner.

Before review, inspect the entire diff, run appropriate verification, update relevant
documentation, and list any checks that could not run. The
[PR template](../.github/pull_request_template.md) captures spec linkage,
constitution compliance, and evidence.

Under the [development workflow](../.specify/memory/constitution.md#development-workflow),
authors may merge their own PRs once CI passes on the latest commit and they
have reviewed the final diff, verification results and Constitution Check.
Peer review is optional.

Maintain these instructions when scaffolding, commands, architecture, or policy
changes. Keep project facts in `AGENTS.md`, longer procedures here, and tool-specific
loading details in the adapters.
