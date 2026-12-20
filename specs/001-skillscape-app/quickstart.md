# Skillscape developer quickstart

[Phase 1](tasks.md#phase-1-setup) provides a buildable .NET 10 solution and a
Blazor Web App with interactive server rendering. The landing page identifies
Skillscape. Member profiles, search and persistence come in later milestones.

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
| [Skillscape.Core](../../src/Skillscape.Core/) | [Skillscape.Core.Tests](../../tests/Skillscape.Core.Tests/) | No dependencies on persistence or UI frameworks |
| [Skillscape.Data](../../src/Skillscape.Data/) | [Skillscape.Data.Tests](../../tests/Skillscape.Data.Tests/) | References Core and the SQLite provider, keeps design tools private |
| [Skillscape.Web](../../src/Skillscape.Web/) | [Skillscape.Web.Tests](../../tests/Skillscape.Web.Tests/) | bUnit page rendering and in-process ASP.NET Core requests |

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
dotnet test Skillscape.sln --no-build --collect:"XPlat Code Coverage"
dotnet package list --project Skillscape.sln --vulnerable --include-transitive --no-restore
```

Coverlet writes Cobertura XML under each test project's `TestResults/`.
Core and Data have no business logic to measure in this milestone.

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
The page shows **Skillscape** and **Team skills directory**. An unknown URL
returns a 404 page with a link home. Stop the host with Ctrl+C.

There is no database setup step. The context, migrations and connection string
belong to T013–T016. Keep the host on localhost and use synthetic data only
until the [authentication and data protection conflict](../../docs/agent-workflow.md#known-document-conflicts)
is resolved.
