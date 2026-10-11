## Why

The frontend `typecheck` CI step runs `vue-tsc --noEmit` against a solution-style `tsconfig.json` (`"files": []` + references), so it checks zero files and always passes. Running it correctly (`nuxt typecheck`) reports 69 errors, several of which are live crashes (admin crawler page, admin review/user actions, watch-page fullscreen toggle, movie-detail cast and not-found states), and others are UI fed by fields the API has never returned. Frontend unit tests never run in CI, and the backend's clean build is held by discipline only — no analyzer level, no warnings-as-errors.

## What Changes

- Fix the frontend type errors, starting with the confirmed runtime crashes.
- Remove frontend reads of fields the catalog API has never returned (`rating`, `totalEpisodes`, `description` on `TitleSummary`; `episodes`, `totalEpisodes` on `TitleDetail`) along with their fabricated fallbacks ("Tập 12", a synthesized 12-episode list).
- The detail page's episode tab and episode-count chip load real episodes from the existing anonymous playback endpoint instead of the synthesized list.
- **BREAKING** (UI): the "Tập N" badge on title cards disappears (list data carries no episode count); the never-shown rating badge on cards is deleted.
- Delete dead code surfaced by the check (`useVipCheckout.ts`, which imports a module that does not exist and has no importers).
- Make the frontend `typecheck` script actually check the app (`nuxt typecheck`), and add `bun run test` to the frontend CI job.
- Raise backend analysis to `latest-recommended`, fix or explicitly suppress each resulting rule, and make warnings build-breaking in CI.

## Capabilities

### New Capabilities
- `operations/ci-quality-gates`: merge-request pipeline gates — frontend lint, type check, and unit tests; backend analyzer level and warnings-as-errors — that block merges into `main` when violated.

### Modified Capabilities
- `catalog/enriched-discovery`: title cards and detail metadata SHALL show only values the catalog API provides; season/episode progress and episode lists SHALL NOT be fabricated when the data is absent.

## Impact

- **Frontend**: `package.json` scripts; `app/components/{DanmakuCanvas,MovieCard,AppFooter,WeeklyLeaderboard}.vue`; `app/pages/{index,schedule}.vue`, `app/pages/{movies,watch,actors}/[slug].vue`, `app/pages/party/index.vue`, `app/pages/admin/{crawler,genres,reviews,users}.vue`; `app/composables/{useDualSub,useWatchPlayer,useMovieDetail}.ts`; `app/utils/{playback,playbackMetrics}.ts`; `app/types/{admin,catalog}.ts`; delete `app/composables/useVipCheckout.ts`.
- **Backend**: `Directory.Build.props`, new analyzer config file(s), code fixes across `ZMovie.Api`, `ZMovie.Application`, `ZMovie.Infrastructure`, test project severity overrides.
- **CI**: `.gitlab/ci/frontend.gitlab-ci.yml` (add tests; typecheck now real), backend verify job fails on analyzer warnings.
- **No API or schema changes.** Regenerating the stale `app/types/api.d.ts` is out of scope.
