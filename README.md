# JobMatcher

A .NET 10 command-line tool for a job search. It gets recent software-engineering jobs, filters and deduplicates them, and scores each job against your own profile with an AI provider (Gemini or the OpenCode CLI). It writes the results to the terminal and to JSON files, and it can send a summary to Telegram.

```
job source (mock | LinkedIn wrapper | LinkedIn guest pages)
      │
      ▼
filter (location, age) ──► dedup (SQLite, 7-day window) ──► AI score vs. data/profile.md
                                                                   │
                                          terminal + output/*.json ◄┴► Telegram (optional)
```

> **Note.** The direct LinkedIn mode reads public guest pages. LinkedIn can change or block these pages at any time. Obey the terms of each job site that you use.

## Prerequisites

- .NET SDK 10.0+
- Gemini API key (`GEMINI_API_KEY`) if using `JM_AI_PROVIDER=gemini`
- OpenCode CLI installed and authenticated if using `JM_AI_PROVIDER=opencode_cli`

## Setup

1. Restore dependencies:

```bash
dotnet restore
```

2. Copy environment template and edit values:

```bash
cp .env.example .env
```

3. Copy the example profile and write your own skills and experience in it:

```bash
cp data/profile.example.md data/profile.md
```

The `data/` and `output/` folders are in `.gitignore`. Your profile, résumés and the job database stay on your computer.

## Environment Variables

- `JM_AI_PROVIDER` (optional, default `gemini`): AI provider (`gemini` or `opencode_cli`).
- `GEMINI_API_KEY` (required for `gemini`): Gemini API key used for scoring.
- `JM_PROFILE_PATH` (optional, default `data/profile.md`): candidate profile markdown path.
- `JM_OUTPUT_DIR` (optional, default `output`): output directory for JSON files.
- `JM_SQLITE_PATH` (optional, default `output/state.db`): SQLite path for seen-job dedup state.
- `JM_GEMINI_MODEL` (optional, default `gemini-2.5-flash`): Gemini model name.
- `JM_OPENCODE_MODEL` (optional, default `openai/gpt-5.3-codex`): OpenCode model id when using `opencode_cli`.
- `JM_OPENCODE_COMMAND` (optional, default `opencode`): CLI command path/name for OpenCode.
- `JM_JOB_SOURCE` (optional, default `mock`): job source selection (`mock`, `linkedin_api`, or `linkedin_direct`).
- `JM_LINKEDIN_API_URL` (optional): LinkedIn wrapper endpoint URL; required when `JM_JOB_SOURCE=linkedin_api`.
- `JM_LINKEDIN_API_KEY` (optional): bearer token passed to the LinkedIn wrapper when provided.
- `JM_LINKEDIN_DIRECT_KEYWORDS` (optional, default `software engineer; backend engineer; .net developer; c# developer; platform engineer; full stack engineer`): OR-search phrases for direct LinkedIn mode (split by `,`, `;`, `|`, or new line).
- `JM_LINKEDIN_DIRECT_LOCATION` (optional, default `Munich`): search location for direct LinkedIn mode.
- `JM_LINKEDIN_DIRECT_MAX_JOBS` (optional, default `100`): max raw jobs collected from LinkedIn direct pagination.
- `JM_LINKEDIN_DIRECT_MAX_PAGES_PER_TERM` (optional, default `8`): hard cap on paged requests per LinkedIn query phrase.
- `JM_LINKEDIN_DIRECT_MIN_FILTERED_CANDIDATES` (optional, default `20`): LinkedIn fetch continues until this many likely filter-passing candidates are found (or page/job caps are reached).
- `JM_LINKEDIN_DIRECT_MAX_DESCRIPTION_FETCHES` (optional, default `20`): max LinkedIn job-detail page fetches per run to enrich full job descriptions.
- `JM_LINKEDIN_DIRECT_REQUEST_DELAY_MIN_MS` (optional, default `1200`): minimum delay between LinkedIn requests.
- `JM_LINKEDIN_DIRECT_REQUEST_DELAY_MAX_MS` (optional, default `2500`): maximum delay between LinkedIn requests.
- `JM_LINKEDIN_DIRECT_THROTTLE_COOLDOWN_MIN_MS` (optional, default `10000`): minimum cooldown before retry after 429/authwall.
- `JM_LINKEDIN_DIRECT_THROTTLE_COOLDOWN_MAX_MS` (optional, default `20000`): maximum cooldown before retry after 429/authwall.
- `JM_LINKEDIN_DIRECT_MAX_THROTTLE_RETRIES_PER_PAGE` (optional, default `4`): max retries for a throttled LinkedIn page before skipping it.
- `JM_LINKEDIN_DIRECT_MAX_THROTTLE_EVENTS_PER_RUN` (optional, default `40`): stop the run only after this many throttling events.
- `JM_LINKEDIN_DIRECT_EXHAUSTIVE_MODE` (optional, default `false`): when `true`, keep scanning all configured pages/terms even after reaching min filtered target.
- `JM_LINKEDIN_DIRECT_MAX_CONSECUTIVE_NO_NEW_PAGES` (optional, default `2`): per-keyword early-stop threshold for pages that add no new jobs.
- `JM_SEEN_JOB_TTL_HOURS` (optional, default `168`): dedup window in hours; jobs seen before this window are eligible again.
- `JM_TELEGRAM_BOT_TOKEN` (optional): Telegram bot token for notifications.
- `JM_TELEGRAM_CHAT_ID` (optional): Telegram chat id to receive run results.

The app automatically loads `.env` from repository root if present. Existing process environment variables are not overwritten.

## Run

Default run:

```bash
dotnet run --project src/JobMatcher/JobMatcher.csproj
```

Run with OpenCode CLI matcher (`openai/gpt-5.3-codex`):

```bash
JM_AI_PROVIDER=opencode_cli JM_OPENCODE_MODEL=openai/gpt-5.3-codex dotnet run --project src/JobMatcher/JobMatcher.csproj
```

Use LinkedIn API-wrapper source:

```bash
JM_JOB_SOURCE=linkedin_api JM_LINKEDIN_API_URL=https://your-wrapper.example/api/jobs dotnet run --project src/JobMatcher/JobMatcher.csproj
```

Use direct LinkedIn guest endpoint source:

```bash
JM_JOB_SOURCE=linkedin_direct JM_LINKEDIN_DIRECT_KEYWORDS="software engineer;.net developer;backend engineer" JM_LINKEDIN_DIRECT_LOCATION=Munich dotnet run --project src/JobMatcher/JobMatcher.csproj
```

Direct mode notes:

- It uses LinkedIn guest search HTML endpoints and parser heuristics.
- It can break if LinkedIn changes page markup or blocks requests.
- For long-term stability, prefer `linkedin_api` with your own wrapper/provider.
- Keyword behavior is OR: each phrase is queried separately and results are merged/deduplicated.
- In `linkedin_direct` mode, only LinkedIn is queried (Indeed/Xing are intentionally disabled).

Optional bearer key for wrapper:

```bash
JM_JOB_SOURCE=linkedin_api JM_LINKEDIN_API_URL=https://your-wrapper.example/api/jobs JM_LINKEDIN_API_KEY=replace-with-wrapper-key dotnet run --project src/JobMatcher/JobMatcher.csproj
```

Scheduler-safe command (same behavior, explicit for cron):

```bash
dotnet run --project src/JobMatcher/JobMatcher.csproj -- schedule-run
```

Runtime reliability notes:

- Gemini, LinkedIn wrapper, and LinkedIn direct HTTP calls use bounded retries for transient failures (`408`, `429`, `5xx`, network errors/timeouts) with up to 3 attempts and exponential backoff (`500ms`, `1s`).
- OpenCode CLI matcher runs `opencode run --format json` and parses score/reason JSON from the CLI output stream.
- Each run prints a concise summary line with: `fetched`, `filtered`, `dedupSkipped`, `matchedSuccess`, `matchFailures`.
- If both Telegram variables are set, the app sends a run summary message with top matches after each run.
- If only one Telegram variable is set, the app skips notification and logs a warning.

Help:

```bash
dotnet run --project src/JobMatcher/JobMatcher.csproj -- --help
```

## Cron

Run every 6 hours (default cadence):

```cron
0 */6 * * * cd /path/to/automation-jobs && /usr/bin/dotnet run --project src/JobMatcher/JobMatcher.csproj -- schedule-run >> /path/to/automation-jobs/output/cron.log 2>&1
```

To change cadence, edit only the cron timing expression (the first 5 fields).

## Tests

Run full test suite:

```bash
dotnet test
```

Run a single test class:

```bash
dotnet test --filter "FullyQualifiedName~JobFilteringServiceTests"
```

## Contributing

Contributions are welcome.

1. Fork the repository and make a branch for your change.
2. Make your change. Run `dotnet test` and make sure that it passes.
3. Do not commit secrets, `.env` files or personal data.
4. Open a pull request. Describe what you changed and why.

For a large change, open an issue first so that we can discuss it.

## License

MIT. See [LICENSE](LICENSE).
