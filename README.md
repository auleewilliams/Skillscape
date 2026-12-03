# Skillscape

Team skills management software for discovering technical skills and domain or
business-application knowledge across a team.

The repository has completed Phase 1 setup (tasks T001–T007): the solution and
its source and test projects are scaffolded, but no application features exist
yet. The planned stack is .NET 10, ASP.NET Core / Blazor Server, MudBlazor, and
EF Core with SQLite.

With the .NET 10 SDK installed, from the repository root:

```sh
dotnet restore Skillscape.sln
dotnet build Skillscape.sln --no-restore
dotnet test Skillscape.sln --no-build
```

## Working in this repository

- [Agent instructions](AGENTS.md): shared guidance for coding agents.
- [Agent workflow](docs/agent-workflow.md): setup status, verification, known
  specification conflicts, and handoffs.
- [Claude Code instructions](CLAUDE.md) and
  [GitHub Copilot instructions](.github/copilot-instructions.md): tool entry points.
- [Project constitution](.specify/memory/constitution.md): quality and governance.
- [Feature specification](specs/001-skillscape-app/spec.md),
  [implementation plan](specs/001-skillscape-app/plan.md), and
  [tasks](specs/001-skillscape-app/tasks.md): intended application and delivery plan.

The existing [quickstart](specs/001-skillscape-app/quickstart.md) describes the
intended scaffolded application. Its commands and paths still need validation
during implementation; consult the agent workflow before using them.

## Repository layout

The main paths currently in the repository.

| Path | Contents |
| --- | --- |
| `Skillscape.sln` | .NET solution containing the six projects below. |
| `src/` | `Skillscape.Core` (domain, no infrastructure dependencies), `Skillscape.Data` (EF Core persistence; references Core), `Skillscape.Web` (Blazor Web App with Server interactivity; references Core and Data). |
| `tests/` | `Skillscape.Core.Tests`, `Skillscape.Data.Tests`, `Skillscape.Web.Tests` (xUnit; Web tests also use bUnit). |
| `Directory.Packages.props`, `Directory.Build.props` | Central NuGet package versions and shared build settings (nullable, implicit usings, warnings as errors). |
| [`specs/001-skillscape-app/`](specs/001-skillscape-app/) | Feature spec, plan, research, data model, tasks, quickstart, UI route contract (`contracts/`), and requirements checklist (`checklists/`). |
| [`docs/`](docs/) | Agent workflow guide and the agent handoff template (`templates/`). |
| [`.specify/`](.specify/) | Spec Kit configuration: constitution (`memory/`), document templates (`templates/`), PowerShell scripts (`scripts/powershell/`), and agent integration manifests and context-update scripts (`integrations/`). |
| [`.claude/skills/`](.claude/skills/) | Spec Kit skills for Claude Code (`speckit-*`). |
| [`.github/`](.github/) | GitHub Copilot instructions and the pull request template. |
| `AGENTS.md`, `CLAUDE.md` | Shared and Claude Code–specific agent instructions. |
| [`LICENSE`](LICENSE) | Project license. |
