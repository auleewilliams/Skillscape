# Skillscape – Architectural Research

Technical decisions for the Skillscape internal skills visibility web app (ASP.NET Core 10, Blazor Server, EF Core 10, SQLite, MudBlazor).

---

## Blazor Server vs Blazor WebAssembly

**Decision**: Blazor Server  
**Rationale**: The app runs on an internal network with a stable server connection, so the latency trade-off of Blazor Server is negligible. Server-side rendering keeps all data access logic on the server (no API layer needed), simplifies EF Core integration, and produces a fast initial load with no large WASM download. Up to 500 concurrent users is well within Blazor Server's connection scaling limits on a single host.  
**Alternatives considered**: Blazor WebAssembly requires a separate API, cannot use EF Core directly, and has a heavier initial payload — all unnecessary overhead for an intranet app with no offline requirement.

---

## MudBlazor vs Other Blazor Component Libraries

**Decision**: MudBlazor  
**Rationale**: MudBlazor is free, open-source (MIT), and offers a comprehensive Material Design component set including `MudAutocomplete`, `MudDataGrid`, and `MudSelect` — all needed for this app. It has the largest community of the OSS Blazor UI libraries, strong documentation, and active maintenance. No per-developer licensing cost matters for an internal tool.  
**Alternatives considered**: Radzen Blazor is also free but has a smaller component surface and less polish. Telerik UI for Blazor is production-quality but requires a paid license, unjustifiable for an internal app. Ant Design Blazor is a community port with slower release cadence and less complete documentation.

---

## EF Core + SQLite for This Scale

Use EF Core 10 with SQLite, matching the .NET 10 target in the [plan](plan.md).
SQLite keeps development local and requires no separate database server. The
[data model](data-model.md#indexes) defines the indexes. The [T062 profile](checklists/milestone-07.md#sqlite-profiling)
measured paged reads for 500 active members and 10,000 assignments.
Prepare both skill projections after migration to avoid compiling the card
query on the first request. Each read supplies current page IDs and a category.

**Alternatives considered**: SQL Server LocalDB adds operational complexity with no performance benefit at this scale. PostgreSQL is appropriate for larger deployments but introduces a server dependency that is not warranted here.

---

## SQLite migrations and lifetime

Use the EF Core 10 CLI and [migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying)
for the schema. Local startup calls `MigrateAsync` before serving requests.
Do not mix `EnsureCreated` with migrations on an application database.
Revisit the deployment strategy when authentication and data protection are decided.

A Blazor Server DI scope lasts for a circuit. Components can overlap operations
in that scope, and a shared context cannot safely run them concurrently.
Follow [Microsoft's Blazor EF guidance](https://learn.microsoft.com/en-us/aspnet/core/blazor/blazor-ef-core?view=aspnetcore-10.0)
and use `AddDbContextFactory`. Use `await using` with `CreateDbContextAsync` for
each operation. Keep a single unit of work together and await all work before
disposing it. No context, tracked query or lazy-loading proxy crosses into Core
or the UI.

## Skill matching and autocomplete

Trim the first spelling into `Skill.DisplayName`. Store its invariant lowercase
form in `Skill.Name` under a unique index. This keeps the [data model](data-model.md)
and autocomplete queries on one matching key. The earlier shadow-column proposal
would have duplicated that key. The [profile workflow](plan.md#self-managed-profiles-t030t045)
also uses this key to match all form rows in one lookup. Autocomplete limits
its prefix read to ten choices plus the number of names it may have to
exclude. Only skills held by active members can appear in suggestions.

## Archive visibility

An archived member retains assignments and changes `IsArchived`, `ArchivedAt` and `UpdatedAt`.
Apply [matching query filters](https://learn.microsoft.com/en-us/ef/core/querying/filters#query-filters-and-required-navigations)
to members and their assignments. This keeps a direct query of the join table
consistent with a query that includes the required member. The catalog remains
shared. T056 adds the [archive timestamp](data-model.md#teammember) to
the initial schema. There is no restore workflow.

---

## bUnit for Blazor Component Testing

**Decision**: bUnit  
**Rationale**: bUnit is the de-facto standard for unit-testing Blazor components, integrates naturally with xUnit (already in the stack), and supports both Razor and C# test syntax. It provides a `TestContext` that renders components in-memory, allowing parameter passing, event triggering, and DOM assertions without a browser. Moq can be used to mock injected services within bUnit's `Services` collection.  
**Alternatives considered**: Playwright or Selenium provide full browser-based integration tests but are slower, require a running host, and are disproportionate for component-level logic validation. There is no meaningful alternative to bUnit for in-process Blazor component testing.

---

## Persistence boundary

Application services in Core will depend on use-case-specific interfaces in
Core. Their implementations in Data own EF queries and use the context factory.
Direct injection of Data's `AppDbContext` into Core would create a dependency
cycle. A generic repository is unnecessary.

## Access and personal data

FR-002 proposes access without a login. That conflicts with the
[constitution](../../.specify/memory/constitution.md#security--data-standards).
The team must decide the authentication, authorization and encryption approach
before any deployment or use of real personnel data. The foundation uses only
local development and synthetic tests. No policy exception is implied.

---

## NuGet Central Package Management

**Decision**: Use NuGet Central Package Management (CPM) with `Directory.Packages.props` at the solution root  
**Rationale**: CPM ensures all three source projects and three test projects reference the same package versions without repetition or drift. Version bumps happen in one file, eliminating the risk of different projects silently running different versions of EF Core, MudBlazor, or xUnit. This is a low-cost practice with high long-term maintainability benefit.  
**Alternatives considered**: Per-project `Version` attributes on `<PackageReference>` elements is the default approach but becomes error-prone as the solution grows. A `Directory.Build.props` `<PackageVersion>` approach is effectively what CPM formalises — CPM is the official Microsoft-supported mechanism for this.

---
