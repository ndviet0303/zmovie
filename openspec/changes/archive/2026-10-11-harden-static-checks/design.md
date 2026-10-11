## Context

See proposal.md for motivation. The facts below come from running the checks on 2026-10-11 against the working tree, which then had about 90 uncommitted files of in-progress work.

- **Frontend**: `nuxt typecheck` and `vue-tsc -b --noEmit` both report 69 errors, all in app code; the server, shared and node tsconfigs are clean. By root cause:
  - **Runtime bugs (confirmed by a second reader):** watch-page hotkeys pass `seekBackward`/`seekForward`, but `usePlayerHotkeys` calls `seekDelta`/`adjustVolume`, so the arrow keys and J/L throw; the watch-page fullscreen button uses `document` inside a template; the movie-detail page uses `copy` and `messages` without declaring them; the review count reads `reviews.length` on an object; admin genres lost `deleteTarget` from its composable's return (a regression in the uncommitted work); admin reviews and users call an undeclared `load()`; admin crawler calls `useApi()`, which doesn't exist.
  - **Invented fields:** `rating`, `totalEpisodes`, `description` and `episodes` are read but never sent by the API. This produces "Tập 12" on every series, a hardcoded "IMDb 8.5" on the home hero, a fabricated 12-episode grid, and a rating badge that never renders.
  - **Type drift:** stale `api.d.ts` types `year` and `PlaybackEpisode.number` as `number | string`, though the backend sends ints; `WatchPlayerDependencies` is missing two fields the tests already inject; `UserRole` is only re-exported, never imported; `@click="refresh"` passes the event to `refresh`; the lobby tabs are typed `string` instead of `LobbyTab`.
  - **Null-safety:** about 25 errors from `noUncheckedIndexedAccess` (on by default in Nuxt). All are safe at runtime: modulo indexing, bounded loops, `split()[0]`.
  - **Dead code:** `useVipCheckout.ts` (broken import, no callers), `parseWebVtt` in `useDualSub.ts`, the `external` branch in `AppFooter`.
- **Backend**: with `AnalysisLevel=latest-recommended` there are 409 warnings: 231 in tests, mostly CA1707, and the rest spread over about 20 rules (full triage in Decisions §5). The admin title search predicate `x.Slug.Value.ToLower()` reads into a value-converted property, which EF Core cannot translate on PostgreSQL. This is inferred, not yet reproduced, because the admin tests run on the in-memory provider.

## Goals / Non-Goals

**Goals:**
- Fail CI when application type errors, frontend unit test failures, or unsuppressed backend analyzer warnings exist, as specified in `specs/operations/ci-quality-gates`.
- Leave `main` green: each gate turns on in the same merge request that brings its count to zero.

**Non-Goals:**
- Regenerating `app/types/api.d.ts` from OpenAPI (needs a running backend and would ripple into every type). This change narrows types in `app/types/catalog.ts` instead.
- Adding rating or episode-count fields to the catalog list API.
- Replacing the crawler admin page's mock status and logs, or the made-up admin analytics series (`AdminQueries.cs` around line 150).
- Enforcing IDE code-style rules (`EnforceCodeStyleInBuild`). With no IDE severities configured it changes nothing.
- The PayOS webhook signature bypass and the logged password-reset URL. These were found during triage and are tracked as separate tasks.

## Decisions

### 1. `nuxt typecheck` as the frontend type check
`"typecheck": "nuxt typecheck"`. It runs `nuxt prepare` itself and follows Nuxt's tsconfig layout if that changes.
- *Alternative:* `vue-tsc -b --noEmit` finds the same 69 errors, but it hard-codes knowledge of the reference layout. Dropped.

### 2. Keep `noUncheckedIndexedAccess`; fix with fallbacks, not `!`
Use `?? fallback` or an early `continue`/`return` guard at each site. Use non-null assertions (`!`) only where a fallback value would be meaningless, such as a constant array that is never empty.
- *Alternative:* turning the flag off removes about 25 errors in one line, but it also removes protection for every future indexed read. Dropped.

### 3. Narrow drifted types locally
In `app/types/catalog.ts`, override `year` and `PlaybackEpisode.number` as `number` with `Omit<…> & { … }`, the same way the file already patches other fields. Add the two optional dependency fields to `WatchPlayerDependencies`.

### 4. Detail-page episodes come from the playback endpoint, client-side
`useMovieDetail` adds a `useAsyncData` call to `fetchCatalogPlayback(slug)` with `server: false` and `lazy: true`. `episodeList` maps the playback response's episodes to `{ episodeNumber, title }`. The episode-count chip and `TitleSidePanel` both use `episodeList.length`. If the call fails or returns no episodes, the list stays empty and `▶ Xem Ngay` remains available.
- *Why client-only:* the playback response can carry short-lived signed stream URLs. Fetching it during server rendering or `nuxt generate` would bake those URLs into the page payload.
- *Alternative:* add `episodes` to the title-detail API. Rejected: it's a backend change and outside this change's scope.

### 5. Backend: pinned analysis level, CI-only warnings-as-errors, scoped suppressions
- In `backend/Directory.Build.props`:
  - `<AnalysisLevel>10.0-recommended</AnalysisLevel>`. Today this is identical to `latest-recommended` on SDK 10.0.401. Pinning means a Renovate SDK bump can't add new rules and turn CI red without any code change; moving to the next level becomes a deliberate step.
  - `<TreatWarningsAsErrors Condition="'$(CI)' == 'true'">true</TreatWarningsAsErrors>`. GitLab sets `CI=true` in every job, so `backend:verify` fails on any CS or CA warning, while local and IDE builds still show warnings without breaking. Run `dotnet build -p:CI=true` locally to reproduce CI.
  - *Alternative:* the `-warnaserror` switch in `verify.sh`. It also promotes MSBuild-task warnings such as ASPIRE010, and it doesn't apply to IDE builds. Dropped.
- New `backend/.editorconfig` (`root = true`). Each suppression lists rule IDs (not categories) and carries a one-line reason. Rule IDs are needed because the SDK's analysis-level config sets rules by ID, and an ID setting outranks a category setting.

  | Rule | Setting | Scope | Reason |
  |---|---|---|---|
  | CA1707 | none | `tests/**.cs` | xUnit `Method_Scenario_Result` naming |
  | CA1725 | none | `src/ZMovie.Application/**.cs` | MediatR `Handle(…, ct)` is house style |
  | CA1036 | none | `src/ZMovie.Domain/**.cs` | opaque ID structs keep `IComparable` for EF keys; `<`/`>` is meaningless |
  | CA1861 | none | `src/ZMovie.Infrastructure/**/Migrations/*.cs` | generated migrations |
  | CA1848, CA1859 | suggestion | all `*.cs` | perf-only; low value on cold paths |
  | CA1711 | `allowed_suffixes = EventHandler\|Collection` | all `*.cs` | MediatR and xUnit naming conventions |

- **CA1304, CA1311 and CA1862 inside EF Core query lambdas:** a `#pragma warning disable … // translated to SQL lower(); StringComparison overloads don't translate` around each of the four `Where` blocks. A path rule in `.editorconfig` would also hide future hits in the non-query code that shares those files. Do **not** apply the analyzer's code fix there; it breaks SQL translation.
- **Rules fixed in code:**
  - CA1305: add `CultureInfo.InvariantCulture` at 17 sites; all of them produce machine text.
  - CA1310: the NguonC image-extension check uses ordinal comparison or `Path.GetExtension`.
  - CA1873: guard 3 log calls with `IsEnabled`; one of them is in the per-request `LoggingBehavior`.
  - CA1869: reuse a static `JsonSerializerOptions` in `SearchCatalogStore`.
  - CA2208: fix the parameter name in 2 `CliCommands` throws.
  - CA1001: `CloudflareR2Storage` implements `IDisposable`.
  - CA1826: 1 test site.
- **ASPIRE010:** `<NoWarn>$(NoWarn);ASPIRE010</NoWarn>` in `ZMovie.AppHost.csproj` only. This is the documented suppression while the app host runs without the Aspire CLI bundle.

### 6. Admin crawler errors become visible
`useApi()` is replaced by a `triggerCrawlerSync(api?)` function in `app/services/admin.service.ts`, using the existing `resolveApi` pattern. `frontend/AGENTS.md` forbids calling `$api` from pages. The `catch` block that turns every error into a "demo" success message now shows the error instead. That catch block is why the broken sync was never noticed.

## Risks / Trade-offs

- [The baseline includes uncommitted work in progress; counts will move] → Land or rebase the in-progress work first, then re-run both checks and treat the new counts as the task list (tasks §1).
- [The admin title-search translation bug is inferred, not reproduced] → Write the PostgreSQL test first and watch it fail before changing the predicate.
- [Scoped suppressions could hide real bugs later] → Pragmas cover only the four query lambdas; path rules cover only the folders listed above, each with its reason.
- [The detail page makes one more request] → It's lazy and client-only, so it doesn't block render or SEO payloads.
- [UI loses the "Tập N" badge on cards] → Accepted in the spec delta; real counts can return when the list API carries them.
- [A CI-only gate means local builds can pass while CI fails] → Document `dotnet build -p:CI=true` and `bun run typecheck && bun run test` as the pre-push check.

## Migration Plan

1. Frontend merge request: fixes, the typecheck script change, and `bun run test` in CI, landed together so the first run is green.
2. Backend merge request: code fixes, `.editorconfig`, and the props change together. Before merging, confirm `dotnet build ZMovie.slnx -p:CI=true` shows 0 warnings.
3. Rollback: revert the script line or the two props lines; the code fixes can stay.
