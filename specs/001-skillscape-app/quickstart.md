# Skillscape developer quickstart

The [application foundation](plan.md#application-foundation) includes a .NET 10
Blazor Server host, MudBlazor components, domain entities and a SQLite schema.
The [team directory](plan.md#team-directory-t018t029) supports browsing,
search and filtering. [Member profiles](plan.md#member-profiles-t046t050)
show every assignment. [Profile management](plan.md#self-managed-profiles-t030t045)
supports registration and editing through a shared form. The editor also
lets you [archive the saved profile](#archive-a-member).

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
| [Skillscape.Core](../../src/Skillscape.Core/) | [Skillscape.Core.Tests](../../tests/Skillscape.Core.Tests/) | Profile validation, skill matching, assignment changes, directory ranking and paging |
| [Skillscape.Data](../../src/Skillscape.Data/) | [Skillscape.Data.Tests](../../tests/Skillscape.Data.Tests/) | SQLite migrations, constraints, archive visibility, concurrent reads and writes, rollback and catalog reuse |
| [Skillscape.Web](../../src/Skillscape.Web/) | [Skillscape.Web.Tests](../../tests/Skillscape.Web.Tests/) | Development seeding, restart, routes, filters, paging, full profiles, forms, archive confirmation and recovery |

## Build and verify

```sh
dotnet restore Skillscape.sln
dotnet build Skillscape.sln --no-restore
dotnet test Skillscape.sln --no-build -- RunConfiguration.TreatNoTestsAsError=true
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
With a fresh database the Development host shows ten synthetic team members.
**Add Team Member** opens the registration form. An unknown URL returns a
404 page with a link home. Stop the host with Ctrl+C. To check **Add the
first team member**, use the [empty database option](#sqlite-and-migrations).

Keep the host on localhost and use synthetic data only
until the [authentication and data protection conflict](../../docs/agent-workflow.md#known-document-conflicts)
is resolved. Kestrel rejects non-loopback bindings. Use the HTTPS URL
directly, without a proxy or tunnel. HTTP redirects when a secure port
is available and returns 403 otherwise. An environment name such as
`Production` does not enable remote access.

## Try directory discovery

Use the ten synthetic Development profiles. To keep an existing database
untouched, stop the host and run this from the repository root in a POSIX
shell. Each run uses a new temporary directory.

```sh
scratch="$(mktemp -d)" &&
  ConnectionStrings__DefaultConnection="Data Source=$scratch/skillscape.db" \
  dotnet run --project src/Skillscape.Web
```

1. Open [the directory](https://localhost:7206) and type `ERP`. Look for
   the highlighted **ERP** under Payroll on Casey's and Morgan's cards.
   Try `Finance` for their department or `engineer` for three roles.
2. Type `ERP` again. Select **SQL** on Casey's card. The previous text
   clears and all three SQL holders appear, with Drew first.
3. Select **Expert**. Only Drew remains, and the counts still show one
   person at each level. Open Drew's profile and select **Python** to see
   Drew, Ellis and Riley across all levels.

Use **Back to directory** on a profile to keep your existing filters and
page instead of starting a new skill search. Stop the host with Ctrl+C.

## Try the sample directory

Stop any running host first. From the repository root, run these commands
in a POSIX shell after the Debug build above. The optional [.NET 10 example](examples/DirectorySample.cs)
creates a separate database in a temporary directory. It refuses to replace
an existing file. The Development seeder leaves this directory alone.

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
   first. Press Escape to dismiss suggestions, then select **Domain Knowledge**
   to see the no-results state.
3. Select **Clear filters**. Choose **Payroll** from **All skills**.
   Both Caseys appear with the payroll manager first.
4. Clear the filters and type `ERP`. Both Payroll holders appear with the
   application match highlighted. Replace it with `Operations` to find the
   analyst by department, then `engineer` to find two people by role.
5. Clear the filters. Keep the host running for the profile walkthroughs
   or stop it with Ctrl+C.

## Find who knows a skill

Use the [sample directory](#try-the-sample-directory) to check
[Milestone 06](https://github.com/auleewilliams/Skillscape/milestone/7).

1. Type `sq` in the directory search box. Choose **SQL** with Enter
   or click the suggestion. The skill moves into the selector and the
   search field clears.
2. Check the highlighted SQL levels in order. Zoë Example is Expert,
   Casey Example is Intermediate and Alex Example is Beginner. Check
   that **All levels** shows three people and each level shows one.
   Select **Expert** to see only Zoë, then choose **All levels**.
3. Type `cas` to narrow the SQL results to Casey. Clear just the text
   field to see all three again. Select **Domain Knowledge** to see
   the no-results message for SQL.
4. Choose **Clear filters**, type `pay` and select **Payroll**.
   The payroll manager appears first. Open the analyst's card to see
   both Payroll and SQL. **Back to directory** restores the Payroll search.
5. Select **SQL** on the analyst's card. All three SQL holders should appear.
   Open the analyst's profile and select **Payroll** with Tab and Enter.
   The directory should show both Payroll holders, with the manager first.
6. Clear the filters and type `Unknown skill`. Check for **No members
   match your search**, then clear the filters again.

## View a member profile

Use the [sample directory](#try-the-sample-directory) to check
[Milestone 05](https://github.com/auleewilliams/Skillscape/milestone/6).

1. Search for `Casey` and select **Technical**. Only the analyst in Operations
   should appear. Use Tab and Enter to open the card.
2. Check that the profile shows **SQL** at Intermediate under **Technical**
   and **Payroll (Example ERP)** at Beginner under **Domain Knowledge**.
   **Edit Profile** opens this member's form. **Cancel** returns to the same
   profile without saving.
3. Follow **Back to directory**. Check that the search and category remain
   selected. Clear the filters and open the payroll manager's card. Only
   **Domain Knowledge** should appear, with **Payroll** at Expert.
4. Open **Sam Example** from the directory. **No skills recorded yet** should
   appear with an **Add a skill** link to the editor.
5. Open [an unknown member](https://localhost:7206/member/00000000-0000-0000-0000-000000000000).
   Check for **Member not found** and a link back to the directory. Archived
   members show the same message. Neither case offers an edit action.

## Register and edit a profile

Use the [sample directory](#try-the-sample-directory) for existing suggestions.
On an empty database, create the first skill by typing its name.

1. Leave the directory open in one tab with a search for `Taylor Example`.
   In another tab, open the directory and choose **Add Team Member**. Leave
   the name blank and choose **Save** to check validation. Enter
   `Taylor Example`, role `Analyst`, department `Delivery`.
2. Type `pay` and choose **Payroll**. Check the Domain Knowledge category and
   Example ERP application. Set proficiency to **Expert**.
3. Choose **Add another skill**. Type ` payroll ` and try saving. The duplicate
   warning should leave both rows in place. Change the new name to `Billing`,
   select **Domain Knowledge**, enter `Example billing` as the business
   application and save. The full profile and the first tab should show
   both assignments without a manual refresh.
4. Choose **Edit Profile**, remove Billing and choose **Cancel**. Both skills
   should remain. Edit again, remove Billing, change Payroll to **Beginner**
   and add **SQL** as **Expert**. Save, return to the directory and search
   for `Taylor Example`. Check the two new levels and the absence of Billing.
5. Edit again and add `billing` as a **Technical** skill. Saving should
   keep the editor open and show the shared Domain Knowledge details for
   Example billing. Remove the row and choose **Cancel**.
6. Open the same editor in two tabs. Save a change in one. A save in the
   older tab should retain its draft and offer **Reload profile**. Copy any
   edits you want to keep before reloading. Keep the host running to try
   archiving.

Different people can share a name. A warning invites you to distinguish them
by role or department. Each skill row needs a name. Remove all rows to save
a profile without skills. Removing an assignment keeps the shared catalog
entry and other members' assignments intact.
The form allows 100 skills per member. For a larger existing profile,
you can replace or remove skills without losing other assignments.
Once you save a smaller list, the new limit is the greater of 100 and
the saved count.

## Archive a member

Use the **Taylor Example** profile from the [editing walkthrough](#register-and-edit-a-profile).
The app keeps archived data and has **no restore action**.

1. Keep a directory search for `Taylor Example` open in one tab and the
   full profile in another. Open **Edit Profile** in a third tab.
2. Change the name without saving and choose **Archive Member**. Check that
   the dialog identifies the saved profile. Escape or **Cancel** closes it,
   preserving the draft and leaving the other tabs unchanged.
3. Reopen the dialog. In the full profile tab, edit and save a change to
   the department. Confirm the archive in the older tab. The conflict alert
   should offer **Reload profile** and the member should still be active.
4. Reload, check the saved department and choose **Archive Member** again.
   Tab through the warning and **Cancel** to **Archive Member** and confirm.
   Expect **Member archived** and a return to the directory. The other tabs
   should show no matches and **Member not found** without a manual refresh.
5. Search for SQL or Payroll. The original holders remain, and Taylor is
   absent. Opening the old edit link takes you home with a **Member not
   found** notice. Stop the host with Ctrl+C.

## SQLite and migrations

The host applies pending [migrations](../../src/Skillscape.Data/Migrations/)
before accepting requests. The default in [appsettings.json](../../src/Skillscape.Web/appsettings.json)
is `Data Source=skillscape.db`. Relative file paths resolve from the Web
content root. With the launch profile above, the database is
`src/Skillscape.Web/skillscape.db`. Only Development seeds sample profiles,
and only when both members (including archives) and skills are empty.
Restarting preserves existing data.

To start with an empty database on a POSIX shell, use a fresh temporary
directory and disable seeding for this run. Keep the directory and reuse
the same settings to return to the database. Disabling seeding never removes
existing records.

```sh
scratch="$(mktemp -d)" &&
  SeedDevelopmentData=false \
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

## Profile the directory

From the repository root, run the [SQLite profiler](examples/DirectoryProfile.cs)
on an otherwise idle machine.

```sh
dotnet run --file specs/001-skillscape-app/examples/DirectoryProfile.cs --configuration Release
```

The example creates and removes its own temporary SQLite file with 500
synthetic members and 20 skills per member. It exercises the directory,
name and application searches, category filtering and exact skill search
with and without a level filter at the UI page size.
It checks the result counts and exits unsuccessfully if a SQLite read takes
50 ms or more. The first call and repeat times include EF and application
work. See the [MVP validation measurements](checklists/milestone-08.md#sqlite-profiling)
for the timing method and limitations.
