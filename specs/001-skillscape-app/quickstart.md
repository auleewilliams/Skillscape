# Skillscape developer quickstart

The [application foundation](plan.md#application-foundation) includes a .NET 10
Blazor Server host, MudBlazor components, domain entities and a SQLite schema.
The [team directory](plan.md#team-directory-t018t029) supports browsing,
search and filtering. Registration and editing come in later milestones.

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
| [Skillscape.Core](../../src/Skillscape.Core/) | [Skillscape.Core.Tests](../../tests/Skillscape.Core.Tests/) | Domain validation, assignment history, normalization, directory matching, ordering and paging |
| [Skillscape.Data](../../src/Skillscape.Data/) | [Skillscape.Data.Tests](../../tests/Skillscape.Data.Tests/) | SQLite migrations, indexes, constraints, archive visibility, ranking and concurrent reads |
| [Skillscape.Web](../../src/Skillscape.Web/) | [Skillscape.Web.Tests](../../tests/Skillscape.Web.Tests/) | Host startup and restart, local assets, routes, interactive filters, paging and recovery |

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
80% coverage of business logic. Tests migrate isolated SQLite databases.
Host and concurrent access tests use temporary files.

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
The **Team directory** page shows **Add the first team member** on an empty
database. **Add Team Member** opens a read-only notice until T043 adds
registration. An unknown URL returns a 404 page with a link home. Stop the
host with Ctrl+C.

Keep the host on localhost and use synthetic data only
until the [authentication and data protection conflict](../../docs/agent-workflow.md#known-document-conflicts)
is resolved.

## Try the sample directory

Stop any running host first. From the repository root, run these commands
in a POSIX shell after the Debug build above. The optional [.NET 10 example](examples/DirectorySample.cs)
creates a separate database in a temporary directory. It refuses to replace
an existing file. The host never adds these examples at startup.

```sh
scratch="$(mktemp -d)" &&
  dotnet run --file specs/001-skillscape-app/examples/DirectorySample.cs -- "$scratch" &&
  ConnectionStrings__DefaultConnection="Data Source=$scratch/skillscape.db" \
  dotnet run --project src/Skillscape.Web --no-build
```

1. Open [the directory](https://localhost:7206). Look for five members,
   including two named Casey Example with different roles. Sam Example
   has no skills. Archived Example and the Legacy system skill stay hidden.
2. Type `sQl`. After a 300 ms pause, three people appear with Zoë Example
   first. Select **Domain Knowledge** to see the no-results state.
3. Select **Clear filters**. Choose **Payroll** from **All skills**.
   Both Caseys appear with the payroll manager first.
4. Use Tab and Enter to open a member card. Check the skills and follow
   **Back to directory**. Stop the host with Ctrl+C when finished.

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
