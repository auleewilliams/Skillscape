# Milestone 07 verification

Local checks on 2026-12-22 for [T056–T064](../tasks.md#phase-7-polish--cross-cutting-concerns)
and [FR-014](../spec.md#functional-requirements) used synthetic data on localhost.

## Local verification

- Followed the [quickstart](../quickstart.md) from a fresh local clone with
  an empty NuGet cache and no database. Checked default Development startup
  with ten members, the empty opt-out and the separate five-member example.
  The example refused to overwrite its database. Host tests also cover
  Staging, Production, restarts, archived-only data and an unused catalog.
- Tested both EF migration and exported SQL on a populated original schema.
  The archive timestamp backfill preserves assignments and leaves active
  members unchanged. EF reported no pending model changes.
- Ran the [archive walkthrough](../quickstart.md#archive-a-member), including
  a save from another tab during confirmation. The stale archive preserved
  the draft. After a successful archive and restart, the member stayed hidden.
  A read-only SQLite check found the saved details, both assignments and
  matching UTC archive and update times.
- The local [CI commands](../../../docs/agent-workflow.md#build-and-test-commands)
  passed with zero build warnings, clean formatting and 195 passing tests
  (61 Core, 53 Data and 81 Web).
- Core line coverage was 342/343 (99.7%). The package audit reported no known
  vulnerabilities in direct or transitive packages. Core and Data generate
  XML documentation with compiler warnings treated as errors.

Hosted CI and author review remain merge requirements. The
[access policy](requirements.md#access-policy) remains unresolved.

## Accessibility review

Reviewed the Blazor components and exercised the directory, filters, paging,
profile, forms, archive dialog, validation, conflicts, notifications, empty,
missing and error states in Chromium 156. The tested states had no remaining
violations reported by axe-core 4.14.1 with the WCAG 2.0 and 2.1 A/AA rules.
Some contrast checks needed manual review. These checks cover one browser
and do not establish full WCAG conformance or screen reader compatibility.

- Checked accessible names for icon buttons, including skill removal, clear,
  menu, paging and notification controls. Checked focus after paging and
  validation. Arrow keys move the highlight, Enter selects and Escape
  dismisses a menu without committing the highlighted option.
- Checked keyboard access to long warnings at 320 × 620 CSS pixels. Tab stays
  in the dialog with Cancel as the first action. Escape returns focus to the
  trigger. Checked form reflow from 320 to 1280 CSS pixels with long values.
- Calculated text contrast from the [palette](../../../src/Skillscape.Web/wwwroot/app.css).
  Technical badges use `#184e80` on `#e8f2fc` (7.60:1) and Domain Knowledge
  uses `#593788` on `#f2ecfc` (7.81:1). The archive notice uses white on
  `#00695f` (6.59:1 before opacity). Its Close button has a visible focus ring.

## SQLite profiling

Ran the [Release profiler](../quickstart.md#profile-the-directory) on Ubuntu
26.04 x64, .NET SDK 10.0.405, EF Core 10.0.16 and a local ext4 temporary
directory (`TMPDIR=/var/tmp`). The database held 500 active members with 20
assignments each across 100 skills. Each service read requested page one
with 12 cards. Times are milliseconds for one first call and 30 repeats.

| Operation | Matches | First call | Repeat p95 | Repeat max | Slowest SQL | Max SQL sum |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Directory | 500 | 137.39 | 15.46 | 101.36 | 18.93 | 27.07 |
| Name `member 04` | 10 | 34.30 | 20.56 | 21.96 | 14.10 | 19.33 |
| Technical | 345 | 21.36 | 13.58 | 15.04 | 8.68 | 11.66 |
| Exact `Skill 010` | 100 | 21.55 | 7.16 | 7.56 | 3.21 | 5.60 |

The SQL columns cover the slowest individual read and the largest sum of
reads in any one call, including first use. Timing starts at command execution
and includes row materialization through reader disposal. All reads met the
50 ms target. Whole calls include context creation, query compilation and
ranking. These are sequential timings with a recently populated file.

On a fresh local Release host, Chromium showed the 500-member result count
after 970 ms and the interactive heading after 1,241 ms. A repeat navigation
took 178 ms and 276 ms respectively. Checked all 20 skills on an expanded card,
page two of 42 and 100 exact matches with experts first. These observations
do not measure concurrent load or guarantee a network response time.
