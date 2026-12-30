# Skillscape

Skillscape is an internal team skills directory for finding colleagues with
technical expertise or knowledge of business applications.

Search by name, role, department, skill or business application. Cards
highlight matching text. Filter by category or choose a suggested skill to
[find everyone who knows it](specs/001-skillscape-app/quickstart.md#find-who-knows-a-skill).
Experts appear first. Check the counts for each proficiency level and
select a level to narrow the results.

Open a card to see the member's [full profile](specs/001-skillscape-app/quickstart.md#view-a-member-profile).
Skills are grouped under **Technical** and **Domain Knowledge**. Each skill
shows a proficiency level and any associated business application.
Select a skill on a card or profile to start a fresh search for its holders.
**Back to directory** restores your filters and page.

Choose **Add Team Member** to register or **Edit Profile** on a member's
profile to make changes. Select a suggested skill or enter a new one, set
proficiency and save. Open directories and profiles update automatically.
In the editor, [**Archive Member**](specs/001-skillscape-app/quickstart.md#archive-a-member)
asks for confirmation before hiding the saved profile from browsing and
search. It keeps the member's skills and history. There is no restore action.

## Get started

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
and run these commands from the repository root.

```sh
dotnet restore Skillscape.sln
dotnet build Skillscape.sln --no-restore
dotnet test Skillscape.sln --no-build
dotnet run --project src/Skillscape.Web --no-build
```

Open [https://localhost:7206](https://localhost:7206) to see the directory.
The host creates or migrates `src/Skillscape.Web/skillscape.db` at startup.
In Development, an empty database starts with ten synthetic profiles.
[Try the directory filters and skill shortcuts](specs/001-skillscape-app/quickstart.md#try-directory-discovery)
with these profiles in a temporary database.
Set `SeedDevelopmentData=false` for an empty first run. For a separate
example with duplicate names and an archived member, follow the
[sample directory walkthrough](specs/001-skillscape-app/quickstart.md#try-the-sample-directory)
and [editing walkthrough](specs/001-skillscape-app/quickstart.md#register-and-edit-a-profile).
See the [quickstart](specs/001-skillscape-app/quickstart.md) for HTTPS setup,
database overrides, EF tooling, dependency audits, coverage and
[SQLite profiling](specs/001-skillscape-app/quickstart.md#profile-the-directory).
**Use synthetic data only.** Open the app directly on localhost over HTTPS.
Anyone with local access can edit and archive any profile. Do not share it
through a proxy or tunnel. [Microsoft Entra sign-in and data protection](specs/001-skillscape-app/checklists/requirements.md#access-policy)
are future deployment work.

## Working in this repository

- [Feature specification](specs/001-skillscape-app/spec.md),
  [implementation plan](specs/001-skillscape-app/plan.md) and
  [tasks](specs/001-skillscape-app/tasks.md) define the scope and delivery order.
- The [constitution](.specify/memory/constitution.md) sets quality and review requirements.
- [Agent instructions](AGENTS.md) and the [workflow guide](docs/agent-workflow.md)
  cover setup, open decisions, verification and handoffs.
- [Claude Code](CLAUDE.md) and [GitHub Copilot](.github/copilot-instructions.md)
  use the shared agent instructions.

## Repository layout

| Path | Contents |
| --- | --- |
| [Skillscape.sln](Skillscape.sln) | The six .NET 10 projects in the solution |
| [src/](src/) | Core owns domain logic. Data references Core and uses EF Core with SQLite. Web references both and hosts Blazor Server. |
| [tests/](tests/) | Core, Data and Web xUnit projects. Web also uses bUnit and an in-process test server. |
| [Directory.Packages.props](Directory.Packages.props) and [Directory.Build.props](Directory.Build.props) | Central NuGet versions and shared build settings |
| [dotnet-tools.json](dotnet-tools.json) | Repository-local EF CLI, restored with `dotnet tool restore` |
| [specs/001-skillscape-app/](specs/001-skillscape-app/) | Feature documents, data model, UI route contract and checklist |
| [docs/](docs/) | Agent workflow and handoff template |
| [.specify/](.specify/) and [.claude/skills/](.claude/skills/) | Spec Kit templates, scripts, configuration and Claude skills |
| [.github/](.github/) | [CI workflow](.github/workflows/ci.yml), Copilot guidance and pull request template |
| [LICENSE](LICENSE) | Project license |
