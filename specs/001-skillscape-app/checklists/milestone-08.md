# Milestone 08 MVP validation

Validated [T060–T064](../tasks.md#phase-7-polish--cross-cutting-concerns)
on 2026-12-22 from a fresh checkout of `49f6926`. That commit delivered
the implementation and the [initial verification](milestone-07.md).
The rerun used an empty NuGet package cache, synthetic data and localhost.

## Build and startup

- T060. Core and Data generated XML documentation. The build passed
  with zero warnings under the repository's warnings-as-errors policy.
- T063. The HTTPS launch profile opened a new database with ten sample
  members. A separate run with `SeedDevelopmentData=false` showed the
  empty directory. The five-member example stayed independent of the
  Development seed and refused a second write to the same file.
- T064. The Debug and Release builds, format check and test runs passed. All 195 tests passed
  across Core (61), Data (53) and Web (81). Core line coverage was
  342 of 343 lines (99.7%). The NuGet audit reported no known vulnerable
  direct or transitive packages. The EF CLI found no pending model
  changes and generated the migration SQL.
- The [quickstart](../quickstart.md) walkthrough covered partial search,
  proficiency ranking, category filtering, opening the full profile and
  preserving directory criteria on return. Registration and editing
  covered required names, normalized duplicates, cancellation, changes
  across tabs and recovery from a stale save. The archive check covered
  Escape, a stale confirmation, live removal from open views and the old
  edit link. The archived profile stayed hidden after restart. A read-only
  SQLite check confirmed the saved details, both assignments, and matching
  archive and update timestamps.

## Accessibility review

T061 verified explicit control names and keyboard operation for skill
autocomplete, category and proficiency selection, profile navigation and
archive cancellation. In Chromium 156, axe-core 4.14.1 reported zero
violations for the tested WCAG 2.0 and 2.1 A/AA rules on the sample and empty
directories, full profile, registration, archive confirmation and unknown
route. Some pages had contrast checks requiring manual review. The computed
proficiency badge text ratios were 7.60:1 (Technical) and 7.81:1 (Domain
Knowledge). Full WCAG conformance and screen reader compatibility remain
unverified.

## SQLite profiling

T062 used the [Release profiler](../quickstart.md#profile-the-directory)
on Ubuntu 26.04.1 x64, .NET SDK 10.0.405 and EF Core 10.0.16, with an ext4
temporary directory. The profiler read pages of 12 from a migrated database
of 500 synthetic members with 20 assignments each. It measures a first call
and 30 sequential repeats per operation.

| Operation | Matches | First call (ms) | Repeat p95 (ms) | Repeat max (ms) | Slowest SQL read (ms) |
| --- | ---: | ---: | ---: | ---: | ---: |
| Directory | 500 | 141.44 | 13.86 | 104.78 | 20.18 |
| Name search | 10 | 35.03 | 16.55 | 21.46 | 12.29 |
| Technical filter | 345 | 21.01 | 12.81 | 12.96 | 8.14 |
| Exact skill search | 100 | 19.77 | 6.09 | 6.94 | 2.62 |

Every SQL read met the 50 ms target, including row materialization through
reader disposal. Whole service call timings also include context creation,
query compilation and ranking. Concurrent load and browser response
times are outside this measurement.

Hosted CI remains a merge gate. The [access policy](requirements.md#access-policy)
remains unresolved.
