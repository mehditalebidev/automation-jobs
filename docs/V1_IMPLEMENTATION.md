# V1 Implementation Notes (.NET 10)

This document captures the agreed implementation decisions for the first build.

## Goal

Build a simple, one-developer-friendly CLI pipeline that fetches fresh jobs and ranks fit against a profile.

## Agreed Scope

- Core pipeline only.
- LinkedIn first, via mock adapter in v1.
- Keep only jobs from the last 24 hours.
- Keep only Munich or Remote jobs.
- Keep only relevant software-engineering titles.
- AI matching with Gemini using model `gemini-2.5-flash`.
- Output a console table plus JSON files.

## Runtime and Stack

- Runtime: .NET 10.
- App type: single console app.
- Tests: xUnit.
- AI integration: direct REST with `HttpClient`.
- Dedup persistence: SQLite file.
- Scheduling: Linux cron + scheduler runner command.

## Simplicity Constraints

- Keep one app project plus one test project.
- Avoid over-engineering and deep abstraction trees.
- Add interfaces at external boundaries only.
- Keep files and classes small and focused.

## Proposed Project Shape

- `src/JobMatcher/Domain/`
- `src/JobMatcher/Application/`
- `src/JobMatcher/Infrastructure/JobBoards/`
- `src/JobMatcher/Infrastructure/Ai/`
- `src/JobMatcher/Infrastructure/Storage/`
- `src/JobMatcher/Interfaces/Cli/`
- `src/JobMatcher/Interfaces/Scheduler/`
- `tests/JobMatcher.Tests/`

## Core Contracts

- `IJobBoardClient`: fetches postings from a provider.
- `IAiMatcher`: returns fit score and short reason.
- `IClock`: provides UTC now for deterministic recency filtering.

## Core Models

- `JobPosting`: normalized fields + optional raw payload.
- `CandidateProfile`: loaded from `data/profile.md`.
- `MatchResult`: score `0-100` + short reason.

## Filtering Rules (Hard Gates)

- Drop jobs older than 24h.
- Drop jobs not in Munich and not remote.
- Drop jobs whose titles do not match keyword list.

## Dedup Rules

- Persist seen jobs in SQLite.
- Dedup by stable source ID when available.
- Fallback dedup by deterministic fingerprint (title/company/location/date/source).

## Output Rules

- Console: aligned table sorted by score descending.
- JSON latest: `output/latest.json` (overwrite each run).
- JSON archive: `output/archive/run_yyyyMMdd_HHmmss.json` (append-only).

## Error Handling

- Do not stop the whole run on one bad job or one failed match call.
- Log failure details and continue with remaining jobs.
- Use explicit timeouts for external calls.
- Wrap external failures in infrastructure-specific exceptions.

## Test Plan (Balanced)

- Unit tests:
- recency boundary handling
- Munich/Remote filtering
- title keyword filtering
- dedup behavior
- score ordering and bounds validation
- Integration tests:
- pipeline run with LinkedIn mock adapter
- mocked Gemini HTTP response handling
- output file generation (`latest` + archive)

## Scheduler

- Runner command: `dotnet run --project src/JobMatcher/JobMatcher.csproj -- schedule-run`
- Default cadence: every 6 hours.
- Example crontab entry:

```cron
0 */6 * * * cd /path/to/repo && dotnet run --project src/JobMatcher/JobMatcher.csproj -- schedule-run >> /path/to/repo/output/cron.log 2>&1
```

- To change cadence, edit only the left cron expression in that single line.

## Configuration

- Use `.env` + settings class binding.
- Keep secrets out of source control.
- Keep Gemini key in environment variable only.

## Near-Term Next Steps

1. Scaffold solution and projects.
2. Add domain contracts and models.
3. Implement filtering + dedup services.
4. Implement LinkedIn mock adapter.
5. Implement Gemini matcher adapter.
6. Implement pipeline orchestration and CLI output.
7. Add unit and integration tests.
