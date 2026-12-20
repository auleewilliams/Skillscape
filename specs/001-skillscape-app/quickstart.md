# Skillscape developer quickstart

The [application foundation](plan.md#application-foundation) includes a .NET 10
Blazor Server host, MudBlazor components, domain entities and a SQLite schema.
The directory, profile forms and search come in later milestones.

## Get the code

Install the [latest stable .NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
The repository's [global.json](../../global.json) selects the latest installed
stable 10.0 SDK. Skip the clone step if you already have a checkout.

```sh
git clone https://github.com/auleewilliams/Skillscape.git
cd Skillscape
```

From the repository root, verify the SDK and confirm your branch contains
all six projects.

```sh
dotnet --version
dotnet sln Skillscape.sln list
```

| Application project | Test project | Current checks |
| --- | --- | --- |
| [Skillscape.Core](../../src/Skillscape.Core/) | [Skillscape.Core.Tests](../../tests/Skillscape.Core.Tests/) | Domain validation, assignment history, normalization, dependency boundaries |
| [Skillscape.Data](../../src/Skillscape.Data/) | [Skillscape.Data.Tests](../../tests/Skillscape.Data.Tests/) | Migrations, indexes, constraints, archived history and relationships in SQLite |
| [Skillscape.Web](../../src/Skillscape.Web/) | [Skillscape.Web.Tests](../../tests/Skillscape.Web.Tests/) | Host startup and restart, local assets, routing and bUnit component interactions |

## Build and verify

```sh
dotnet restore Skillscape.sln
dotnet build Skillscape.sln --no-restore
dotnet test Skillscape.sln --no-build
dotnet format Skillscape.sln --no-restore --verify-no-changes
```

Expect a clean build and passing tests from all three test projects. Restore
audits direct and transitive packages. Add versions to
[Directory.Packages.props](../../Directory.Packages.props) and use versionless
`PackageReference` items in projects. Shared compiler settings live in
[Directory.Build.props](../../Directory.Build.props).

To inspect test discovery, collect coverage or review NuGet advisories, run
these checks after the build.

```sh
dotnet test Skillscape.sln --no-build --list-tests
dotnet test tests/Skillscape.Core.Tests --no-build --collect:"XPlat Code Coverage"
dotnet package list --project Skillscape.sln --vulnerable --include-transitive --no-restore
```

Check the Core package's covered and valid lines in
`tests/Skillscape.Core.Tests/TestResults/*/coverage.cobertura.xml`. The
[constitution](../../.specify/memory/constitution.md) requires at least
80% coverage of business logic. Data tests migrate independent in-memory
SQLite databases. Host tests use temporary files and verify restart behavior.

## Run locally

```sh
dotnet dev-certs https --check
dotnet run --project src/Skillscape.Web --no-build
```

If the certificate check fails, create a development certificate with
`dotnet dev-certs https`. If the browser warns about trust, follow the
[ASP.NET Core development certificate guidance](https://learn.microsoft.com/en-us/aspnet/core/security/enforcing-ssl?view=aspnetcore-10.0#trust-the-aspnet-core-https-development-certificate).

Open [https://localhost:7206](https://localhost:7206) using the default
[launch profile](../../src/Skillscape.Web/Properties/launchSettings.json).
The landing page shows **Skillscape** and **Team skills directory**. Use Tab
and Enter to open **Proficiency levels**. An unknown URL returns a 404 page
with a link home. Stop the host with Ctrl+C.

Keep the host on localhost and use synthetic data only
until the [authentication and data protection conflict](../../docs/agent-workflow.md#known-document-conflicts)
is resolved.

## SQLite and migrations

The host applies pending [migrations](../../src/Skillscape.Data/Migrations/)
before accepting requests. The default in [appsettings.json](../../src/Skillscape.Web/appsettings.json)
is `Data Source=skillscape.db`. Relative file paths resolve from the Web
content root. With the launch profile above, the database is
`src/Skillscape.Web/skillscape.db`. Startup creates an empty schema on the
first run and preserves existing rows on restart.

To start with a separate local database on a POSIX shell, choose a fresh
temporary directory. Keep the directory if you need the database again.

```sh
scratch="$(mktemp -d)" &&
  ConnectionStrings__DefaultConnection="Data Source=$scratch/skillscape.db" \
  dotnet run --project src/Skillscape.Web --no-build
```

For schema work, restore the EF CLI pinned in the [tool manifest](../../dotnet-tools.json).
Run these commands from the repository root to check the model and inspect
the SQL without applying it.

```sh
dotnet tool restore
dotnet ef migrations has-pending-model-changes --project src/Skillscape.Data --startup-project src/Skillscape.Web
dotnet ef migrations script --project src/Skillscape.Data --startup-project src/Skillscape.Web
```

Keep the tool version aligned with the EF packages. Never commit a database
or its sidecar files, and never reset an existing database to verify startup.
