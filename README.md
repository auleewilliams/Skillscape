# Skillscape

Skillscape is an internal team skills directory for finding colleagues with
technical expertise or knowledge of business applications.

[Milestone 01 – Project Setup](https://github.com/auleewilliams/Skillscape/milestone/2)
provides the .NET 10 solution, a local Blazor Server host and three test projects.
The directory, member profiles and SQLite schema are planned for later milestones.

## Get started

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
and run these commands from the repository root.

```sh
dotnet restore Skillscape.sln
dotnet build Skillscape.sln --no-restore
dotnet test Skillscape.sln --no-build
dotnet run --project src/Skillscape.Web --no-build
```

Open [https://localhost:7206](https://localhost:7206) to see the landing page.
See the [quickstart](specs/001-skillscape-app/quickstart.md) for HTTPS setup,
formatting, dependency audits and coverage. Keep this scaffold local while the
[authentication policy](docs/agent-workflow.md#known-document-conflicts) is unresolved.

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
| [specs/001-skillscape-app/](specs/001-skillscape-app/) | Feature documents, data model, UI route contract and checklist |
| [docs/](docs/) | Agent workflow and handoff template |
| [.specify/](.specify/) and [.claude/skills/](.claude/skills/) | Spec Kit templates, scripts, configuration and Claude skills |
| [.github/](.github/) | [CI workflow](.github/workflows/ci.yml), Copilot guidance and pull request template |
| [LICENSE](LICENSE) | Project license |
