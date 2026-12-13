# AGENTS.md

Guidance for coding agents working in this repository.

## Repository Snapshot

- Current state: repository is nearly empty and being bootstrapped.
- Target runtime: C# with .NET 10.
- Product goal: fetch fresh software jobs and rank fit vs candidate profile.
- Team size: one developer; optimize for clarity and low complexity.

## Product Scope (v1)

- Build the core pipeline only (no web UI, no distributed components).
- Search jobs from LinkedIn in v1 via mock adapter first.
- Keep only jobs newer than 24 hours.
- Keep only Munich or Remote jobs.
- Keep only relevant software-engineering titles.
- Score jobs against profile using Gemini (`gemini-2.5-flash`).
- Output CLI table and JSON files.

## Required Design Rules

- Keep architecture simple but layered: `Domain`, `Application`, `Infrastructure`, `Interfaces`.
- Use Adapter pattern for job boards (`IJobBoardClient`).
- Use Strategy pattern for AI matching (`IAiMatcher`).
- Use constructor dependency injection.
- Keep domain logic independent from HTTP/SQLite/Gemini details.
- Add providers without changing core filtering/matching logic.

## Recommended Layout (Single App)

- `src/JobMatcher/Domain/` entities, value objects, domain contracts.
- `src/JobMatcher/Application/` pipeline orchestration and use cases.
- `src/JobMatcher/Infrastructure/JobBoards/` LinkedIn adapters.
- `src/JobMatcher/Infrastructure/Ai/` Gemini adapter.
- `src/JobMatcher/Infrastructure/Storage/` SQLite dedup repository.
- `src/JobMatcher/Interfaces/Cli/` command entrypoint and table output.
- `src/JobMatcher/Interfaces/Scheduler/` cron-safe runner wrapper.
- `tests/JobMatcher.Tests/` unit tests and lightweight integrations.

## .NET and Tooling Defaults

- SDK target: `.NET 10`.
- Language features: latest stable C# supported by .NET 10 SDK.
- Test framework: `xUnit`.
- Assertions/mocking: default xUnit assertions; add mocking lib only if needed.
- Formatting: `dotnet format`.
- Static analysis: enable nullable + warnings as errors where practical.

## Build, Lint, Test Commands

- Restore deps: `dotnet restore`
- Build: `dotnet build`
- Run app: `dotnet run --project src/JobMatcher/JobMatcher.csproj`
- Format code: `dotnet format`
- Run all tests: `dotnet test`
- Run one test class: `dotnet test --filter "FullyQualifiedName~FilteringServiceTests"`
- Run one test: `dotnet test --filter "FullyQualifiedName~FilteringServiceTests.Keeps_Recent_Munich_Jobs"`
- Run integration tests: `dotnet test --filter "Category=Integration"`
- Verbose tests: `dotnet test -v normal`

## Imports and Dependencies

- Follow standard .NET conventions and keep code straightforward.
- Prefer small focused classes and methods over deep inheritance.
- Keep methods short; extract private helpers when logic branches grow.
- Avoid premature abstractions; add interfaces at external boundaries only.
- Use file-scoped namespaces.
- Prefer immutable records for value-like payloads.
- Place `using` directives at top of file.
- Order: BCL namespaces, third-party namespaces, local namespaces.
- Remove unused `using` directives.
- Avoid global usings unless they materially reduce noise.
- Avoid static imports except for test assertions if already adopted.

## Typing and Nullability

- Nullable reference types must be enabled.
- Public APIs must use explicit, precise types.
- Avoid `object`/`dynamic` in domain and application layers.
- Use `DateTimeOffset` (UTC) for timestamps.
- Prefer `IReadOnlyList<T>` for read-only collections in contracts.

## Naming Conventions

- Classes/records/interfaces: `PascalCase` (`IJobBoardClient`).
- Methods/properties: `PascalCase`.
- Private fields: `_camelCase`.
- Locals/parameters: `camelCase`.
- Constants: `PascalCase` or `UPPER_SNAKE_CASE` only if already established.
- Test naming: `MethodName_ShouldExpectedBehavior_WhenCondition`.

## Domain and Filtering Rules

- Core models: `JobPosting`, `CandidateProfile`, `MatchResult`.
- Preserve normalized fields (`Title`, `Location`, `PostedAtUtc`) plus raw payload.
- Hard filters before scoring:
- location must be Munich or Remote
- posted time must be within 24 hours
- title must match relevant keyword list
- Inject a clock provider (`IClock`) for deterministic tests.

## Suggested Title Keywords

- `software engineer`
- `software developer`
- `software entwickler`
- `backend developer`
- `backend engineer`
- `c# developer` / `c# engineer`
- `.net developer` / `.net engineer`
- `full stack developer`
- `full stack engineer`
- `platform engineer`
- `api developer` / `api engineer`
- `cloud engineer`
- `integration engineer`

## AI Matching Rules

- Default provider in v1: Gemini via REST `HttpClient` adapter.
- Default model: `gemini-2.5-flash`.
- Output contract: score `0-100` + short reason.
- Keep Gemini prompt templates in infrastructure layer.
- Do not leak provider-specific DTOs into domain/application types.

## Error Handling and Reliability

- Never swallow exceptions silently.
- Throw domain-specific exceptions in domain/application logic.
- Wrap external HTTP/serialization failures in infrastructure exceptions.
- Set explicit HTTP timeouts.
- Use bounded retries with backoff for transient HTTP failures.
- Continue processing remaining jobs if one match call fails.

## Logging, Security, and Runtime

- Use structured logs suitable for cron runs.
- Log milestones at Information, recoverable issues at Warning, failures at Error.
- Never log API keys or full profile/resume content.
- Keep runs idempotent with SQLite dedup state.
- Dedup by stable fingerprint and/or source job ID.

## Output and Storage Rules

- CLI output: simple aligned table for top matches.
- JSON outputs:
- `output/latest.json` (always overwritten)
- `output/archive/run_yyyyMMdd_HHmmss.json` (append-only history)
- SQLite file stores seen jobs across runs.

## Scheduling Rules

- Use Linux cron invoking scheduler runner.
- Default cadence: every 6 hours.
- Document cadence change by editing one crontab line.
- Scheduler command should be safe for repeated retries.

## Testing Expectations

- Unit tests for filtering, recency boundaries, keyword matching, and dedup.
- Unit tests for ranking ordering and score validation.
- Integration tests for end-to-end pipeline with mock LinkedIn + mocked Gemini response.
- Negative tests for malformed payloads and provider failures.
- Keep test suite fast; avoid real external API calls in CI.

## Cursor and Copilot Rules

- Checked `.cursor/rules/`, `.cursorrules`, and `.github/copilot-instructions.md`.
- No Cursor/Copilot rule files were present when this document was updated.
- If those files are later added, they take priority over this document.
