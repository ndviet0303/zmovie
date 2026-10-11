## 1. Baseline

- [x] 1.1 Land or rebase the in-progress work, then re-run `cd frontend && bunx nuxt typecheck` and `cd backend && dotnet build ZMovie.slnx --no-incremental -p:AnalysisLevel=10.0-recommended` and note any errors not covered below

## 2. Frontend runtime bugs

- [x] 2.1 `pages/watch/[slug].vue`: pass `seekDelta` and `adjustVolume` to `usePlayerHotkeys` instead of `seekBackward`/`seekForward`; verify ArrowLeft/Right and J/L seek 10 s
- [x] 2.2 `pages/watch/[slug].vue`: move the fullscreen toggle out of the template into a script function (reuse the hotkey `toggleFullscreen`), and bind `ref="playerFrame"` to the composable ref so fullscreen actually works
- [x] 2.3 `pages/movies/[slug].vue`: destructure `copy` from `useMovieDetail()` and bring `messages` into scope; verify the Actors tab and an unknown slug both render
- [x] 2.4 `pages/movies/[slug].vue`: show the review count from `reviews.ratingCount`
- [x] 2.5 `composables/useAdminGenres.ts`: return `deleteTarget` again; verify genre delete works
- [x] 2.6 `pages/admin/{reviews,users}.vue`: bind pagination to the composables' `changePage`
- [x] 2.7 `pages/admin/crawler.vue`: call a new `triggerCrawlerSync` in `services/admin.service.ts` instead of the nonexistent `useApi()`, and show sync errors instead of the fake "demo" success

## 3. Remove invented fields (catalog/enriched-discovery delta)

- [x] 3.1 `composables/useMovieDetail.ts`: fetch `fetchCatalogPlayback(slug)` client-only and lazy, and expose `episodeList` built from the real episodes; delete the `episodes`/`totalEpisodes`/12 fallback in `pages/movies/[slug].vue`
- [x] 3.2 `components/TitleSidePanel.vue`: episode count from the real list, no `totalEpisodes` read; hide it when the list is empty; drop the "IMDb 10.0" fallback chip
- [x] 3.3 `components/MovieCard.vue`: delete the rating badge and the "Tập N" count
- [x] 3.4 `pages/index.vue` hero: remove the "IMDb 8.5" chip, the "Tập 12" chip, and the `description` read

## 4. Type drift and null-safety

- [x] 4.1 `types/catalog.ts`: narrow `year` and `PlaybackEpisode.number` to `number`
- [x] 4.2 `composables/useWatchPlayer.ts`: add the optional `fetchPlayback` and `fetchTitle` to `WatchPlayerDependencies`
- [x] 4.3 `types/admin.ts`: `import type { UserRole }`
- [x] 4.4 `pages/actors/[slug].vue`, `pages/schedule.vue`: `@click="refresh()"`; `pages/party/index.vue`: type the lobby tabs as `LobbyTab`; `TitleReviewSection` prop `comment?: string | null`
- [x] 4.5 Indexed-access guards (`??` or early `continue`) in `DanmakuCanvas.vue`, `pages/index.vue`, `MovieCard.vue`, `WeeklyLeaderboard.vue`, `utils/playback.ts`, `utils/playbackMetrics.ts`

## 5. Frontend dead code

- [x] 5.1 Delete `composables/useVipCheckout.ts`, plus `VipCheckoutModal.vue` if it still has no references
- [x] 5.2 Delete `parseWebVtt` from `composables/useDualSub.ts` and the unreachable `external` branch in `AppFooter.vue`

## 6. Frontend gates

- [x] 6.1 `package.json`: `"typecheck": "nuxt typecheck"`; confirm it exits 0
- [x] 6.2 `.gitlab/ci/frontend.gitlab-ci.yml`: add `bun run test` to the `frontend:lint` job
- [x] 6.3 Run `bun run lint && bun run typecheck && bun run test && bun run generate` locally, all green

## 7. Backend fixes

- [x] 7.1 Add a PostgreSQL test for the admin title search with a query (`tests/ZMovie.Api.Tests/PostgreSql/`) and watch it fail; fix the `x.Slug.Value.ToLower()` predicate in `EfAdminDashboardQueries.cs` so it translates
- [x] 7.2 Wrap the four EF search predicates (`EfAdminDashboardQueries` titles/users/reviews, `EfUserQueries.ListUsersAsync`) in `#pragma warning disable CA1304, CA1311, CA1862` with the reason comment
- [x] 7.3 CA1305: `CultureInfo.InvariantCulture` at all src and test sites; CA1310: ordinal extension check in `NguonCCatalogImporter`
- [x] 7.4 CA1873 `IsEnabled` guards (incl. `LoggingBehavior`); CA1869 static `JsonSerializerOptions` in `SearchCatalogStore`; CA2208 in `CliCommands`; CA1001 `IDisposable` on `CloudflareR2Storage`; CA1826 in `AnalyticsPersistenceTests`

## 8. Backend gates

- [x] 8.1 `backend/.editorconfig` with the scoped rule table from design §5, each entry with its reason
- [x] 8.2 `backend/Directory.Build.props`: `AnalysisLevel` `10.0-recommended` and CI-conditional `TreatWarningsAsErrors`
- [x] 8.3 `src/ZMovie.AppHost/ZMovie.AppHost.csproj`: `NoWarn` ASPIRE010
- [x] 8.4 `dotnet build ZMovie.slnx --no-incremental -p:CI=true` shows 0 warnings and `bash scripts/verify.sh` passes with PostgreSQL

## 9. Wrap-up

- [x] 9.1 Test each gate by deliberately breaking it once: a type error, a failing unit test, a CA1305 violation. Each must fail its CI job; then revert
- [x] 9.2 `openspec validate harden-static-checks --strict`
