# Live Grid Duel

Grid Duel is a separate, authenticated 1v1 mode at `/duels`. It uses the existing accounts and basketball data. It does not write daily attempts, ranked scores, global leaderboards or private-league points.

## Rules

- The host chooses Easy, Normal, Hard or Legend. Every intersection starts with at least two **distinct** valid players. The generator rejects unsuitable boards, including on Legend.
- Invitations expire after ten minutes, before the first match starts. The host must approve a candidate. Both participants must be connected and ready; a three-second countdown precedes play.
- X starts. Signs are random in the first match and alternate on every rematch.
- On your turn, select an empty cell, then choose a basketball player from the ordinary name autocomplete. That selection submits the answer for **one** cell. The same basketball player can be used again on another cell by either participant.
- A correct answer claims the cell. A wrong answer passes the turn without revealing an answer. Three in a row wins; a full board without a line draws.
- Each turn lasts 30 seconds, including cell selection and searching. Three consecutive timeouts on your own turns forfeit the match. A valid submitted answer, even a wrong one, resets that player's timeout streak. Invalid/stale requests do not.
- Surrender requires confirmation. Rematches require both participants, keep the difficulty, swap signs and generate a new board.
- Disconnects pause the turn. Each account has a cumulative 30-second recovery budget per match. Closing one tab does not disconnect an account that has another subscribed connection. On return, the remaining turn time resumes.
- A single absent player whose budget expires loses. If both players are absent at the applicable deadline, the match is interrupted without a winner. Server restart, detected processing/database outage or confirmed public-route failure interrupts affected active matches without awarding a win/loss.

## Architecture and guarantees

Controller → application service → repository. SignalR is a notification/presence transport at `/api/duels/live`; both clients submit commands through HTTP. Direct WebSockets use SignalR JSON v1 with no negotiation or transport fallback. This first version requires **one API process/container**. Do not add replicas without a shared presence/lease design.

`DuelRooms.StateJson` contains the private aggregate: selected clubs, frozen valid-player names/IDs, cells, move history, deadlines and recovery budgets. Public snapshots explicitly omit candidate answers and move history. Importing new basketball data does not change an already generated match's answers.

`DuelCommandReceipts` saves the request fingerprint and original public response in the same transaction. Retrying the same UUID returns that outcome; reusing it for another payload is rejected. Match ID and turn sequence prevent late commands from affecting another turn/rematch. PostgreSQL transaction advisory locks serialize room transitions. `DuelMatchResults` holds separate duel history, ten rows per page, including interruptions which are not wins/losses.

The invitation token is random and its hash is stored on the room. The creator's private create-command receipt retains the original invitation response to recover a lost HTTP response. Do not expose command receipts or server-state JSON through public endpoints. Share URLs use a fragment (`#token=...`) so tokens are not part of ordinary HTTP access logs. Authentication tokens for browser WebSockets are restricted to the exact hub route; access logging is disabled for that route at both checked-in Nginx layers. Native WebSockets use an Authorization header.

Clients re-fetch authoritative snapshots after notifications/reconnect and periodically every five seconds to recover from a missed broadcast. Older revisions are ignored. Pending command UUIDs survive a lost response within the active screen and can be retried. The server runs deadline transitions even with no incoming client requests. All deadlines use UTC server time; visual countdowns are estimates corrected by snapshot time.

SignalR keepalive is five seconds and the server's client timeout is twelve seconds. Recovery time starts when the server detects loss of the final connection, not when a phone physically loses radio coverage. Detection has a heartbeat delay. Public basketball lookup endpoints remain available for the solo portal; this is not a cheat-proof competitive environment.

## Manual database step — not applied automatically

Prepared migration: `20261215213254_GridDuels`. It only adds DuelRooms, DuelCommandReceipts, DuelMatchResults and their indexes/foreign keys. Existing data/scoring tables are not modified.

Review [the SQL](docs/grid-duels-migration.sql), then **run this yourself** against the intended local/test database:

```powershell
dotnet ef database update 20261215213254_GridDuels --project EuroleagueQuiz.Infrastructure --startup-project EuroleagueQuiz.Api
```

The SQL script is idempotent for this migration and assumes previous migrations, including `UniqueLeagueNames`, are already applied. It is not a full bootstrap script. The development and production databases were not migrated during implementation. Do not run tests against production by changing the development connection string.

The background worker logs that duels are unavailable if the migration is missing; it does not create schema. Existing solo routes remain independently available. After manually preparing the schema, restart the API so the initial worker health is clean.

## Run and verify locally

1. Apply the reviewed migration yourself to your development/test database containing the imported basketball data.
2. Start the existing API launch profile (port 5248) and Angular (`cd client; npm start`).
3. Use two confirmed accounts in separate browser profiles. Open `/duels`, select difficulty and create a room. Copy its invitation to the second profile. Check that the second user waits for the host's approval, and that a third account cannot take the approved seat.
4. Confirm readiness in both profiles. Select a cell and player; check the same X/O and name on both screens. Exercise wrong answer, each winning line, surrender and rematch. The signs must swap and the board must be new.
5. Check a timeout and three consecutive own-turn timeouts. Check that a real wrong answer resets the streak. Confirm the daily/global/league totals have not changed.
6. Close one of two tabs for one account; the match should continue. Close the last subscribed tab, return within the budget, then disconnect again and verify that the budget does not refill. Test both absent, one returning, and API restart. Interrupted results must not award wins/losses.
7. For web–Android, run `adb reverse tcp:5248 tcp:5248`. To open local Angular in the phone browser, also run `adb reverse tcp:4200 tcp:4200`. Start Flutter with:

```powershell
& 'C:\Users\Nemanja\Documents\flutte\bin\flutter.bat' run --dart-define=API_BASE_URL=http://127.0.0.1:5248/api/ --dart-define=PORTAL_BASE_URL=http://localhost:4200
```

Paste the web invitation into the app's Grid Duel screen. Test both web–Android and Android–Android with two accounts. Keep existing Google client ID flags if used. Use the production API and portal URL defines only for the release build, after your manual deployment steps.

## Production and Nginx

Both `docker/nginx.conf` and `docker/pickandroll.io.nginx.conf` include a dedicated WebSocket upgrade route. Angular direct `/duels` and `/duels/<id>` requests have an SPA fallback. No Dockerfile change is required because the existing build copies the Nginx config and Angular output.

Set this on the production server's `.env`, then recreate the API container as part of your deployment:

```dotenv
DUELS_PUBLIC_HEALTH_URL=https://pickandroll.io/api/duels/health
```

The worker probes the public path every five seconds with a two-second timeout. Two consecutive failures or a response from another API instance mark the service unavailable and interrupt affected active matches. A successful public probe and database sweep restore availability for new matches. This checks your reverse-proxy route as well as the API process. Leave it blank for local Docker when the public domain reaches another server. Exempt this small, anonymous, no-store endpoint from interactive Cloudflare challenges and caching. No production request was made to validate this monitor during implementation.

Use your existing deployment workflow, validate both Nginx layers with `nginx -t` before reload, and run the database step only when you deliberately choose to do so. A deploy/restart interrupts active duels by design; it does not resume their old deadlines. Do not run two API replicas concurrently.

## Open the same HTTPS invitation in the app

Android has an HTTPS intent filter for `/duels/` and the `pickandroll://duels/<id>` fallback scheme. iOS has the fallback scheme and an associated-domains entitlement. The web duel page also offers “Open in the Pick & Roll app”. QR codes are generated on-device; an external QR service never receives the invitation. No camera permission is needed: a system camera scans the same HTTPS URL.

Verified automatic opening requires your signing identities, which are not present in the repository:

- Publish `https://pickandroll.io/.well-known/assetlinks.json` with package `io.pickandroll.quiz` and your **SHA-256 app-signing certificate fingerprint**. This differs from Google's SHA-1 login setup. For Play distribution, use the Play app-signing certificate, not just the upload key.
- Publish `https://pickandroll.io/.well-known/apple-app-site-association` with `<APPLE_TEAM_ID>.io.pickandroll.quiz` and `/duels/*`. Enable Associated Domains for the Apple app identifier and provisioning profile in Xcode.
- Use the templates in `docs/duel-links/`. Replace placeholders before publishing; templates are not served automatically. The host Nginx serves `/.well-known/` from `/var/www/pickandroll-links`. Put the actual files in `/var/www/pickandroll-links/.well-known/`. Preserve JSON MIME type and avoid redirects or Cloudflare challenges on these files.
- Until those association files are configured, HTTPS invitations work in the browser, and the explicit app button/custom scheme or pasting the URL opens the native app. iOS build/signing and real system-camera handoff require macOS/devices and remain manual validation.

## Checks performed versus still required

Automated tests cover deterministic rules/time, room authorization, duplicate/concurrent retries using a memory repository, all four generator levels, multiple tabs, rematches/restarts, real local .NET SignalR authentication/reconnection, browser JSON transport, native JSON transport and Flutter layouts above a simulated keyboard. See the tests beside each implementation.

PostgreSQL integration with the new schema, actual-phone cross-app matches, verified domain association, Nginx runtime validation and production capacity tests require the manual database/platform setup above. They have not been claimed as completed by unit tests. No migrations, production deployment or production load test were run.

Latest backend/web validation: 355 .NET tests, 25 browser-script tests, 11 real-Angular browser scenarios and production Angular build. The earlier Flutter validation (46 tests and clean analysis), Compose validation and model/migration consistency checks are recorded above; Flutter was not changed in this web responsiveness update. Angular still reports its initial-bundle budget warning and the QR package CommonJS warning. Native package builds and Nginx runtime validation were not run.

## Duel responsiveness update

The web duel now explicitly marks its OnPush view after HTTP/WebSocket/clipboard updates. A monotonic countdown is calibrated only from fresh snapshots, so replayed command receipts cannot restart the visible timer. Loader overlays cover initial opening and board preparation; retry controls are reserved for real failures and clear when a snapshot confirms the action. Copying an invite shows an inline confirmation. Incoming rematches open the shared confirmation modal; declining clears the request without creating a match or score. Mobile headers and board dimensions are compact, with the selected club pair displayed beside search.

Generation uses a shared ten-minute catalog built from three narrow queries (clubs, player names, membership/season IDs). The layout and its frozen answers come from the same catalog; match/rematch creation no longer executes nine intersection queries. Fresh snapshots avoid the room transaction/advisory lock; overdue snapshots and all commands still use authoritative serialized transitions. No database indexes or schema changes were needed.

Browser regression: build Angular, then run `npm run test:duel-ui` with Playwright and ws available (Node 20+). Optional `PLAYWRIGHT_CHANNEL=msedge` uses installed Edge; `PLAYWRIGHT_MODULE` and `WS_MODULE` may point to existing installations. The test runs a local fixture server and the actual production Angular bundle. It does not access a real API, database or account. It covers delayed creation/board loading, clipboard feedback, live countdown, lost and genuinely failed responses, rematch accept/decline, compact layout and keyboard positioning.

## Autocomplete and club badges

Duel autocomplete waits 250 ms in Angular and Flutter. Public player search sends no bearer token, avoiding the otherwise redundant account lookup performed by JWT validation. The repository caches an accent-insensitive name index for two minutes; names/IDs remain public and game submissions retain their normal authentication and validation. Imports/name edits become visible after cache expiry or API restart. The first request performs a bounded warm-up; cancelling that request does not discard a successfully loaded catalog. Club badges have inner padding on both clients. No schema changes or migrations are needed.

The `RegisterClientLocalizationsError` observed with `chrome-extension://gomekmidlodglbbmalcneegieacbdmki/` is generated by the Avast browser extension, not the portal's localization code. The portal does not suppress unrelated console errors. Rematch diversity is implemented as described below, preserving the selected difficulty and at least two valid answers per cell.


## Rematch club diversity

First matches and rematches use the same shared generator, club familiarity pools and difficulty scoring as ranked/practice, with a stricter minimum of two distinct players in every cell. Difficulty/familiarity take priority; the number of clubs replaced from the immediately previous board breaks equal-score ties. Reusing clubs is allowed when it gives a better difficulty match. The previous eligible six-club pool provides a scored baseline, so six new clubs cannot override a better matching board. Recent layouts (axis swaps included) are excluded; if history prevents a valid familiar board, older exclusions can be relaxed before expanding to less familiar clubs. Generation uses the existing immutable catalog and no per-cell database queries.


## Duel search verification and layout

Desktop/tablet duel panels use equal columns with the same gap as the two player cards; the phone search dock is unchanged. Autocomplete retains 250 ms debounce, cancels superseded subscriptions, and guards success, error and loading updates by input revision, match, turn and selected cell. Delayed responses/errors cannot overwrite newer results or repopulate a cleared search. Browser fixture coverage includes reordered/delayed replies and panel alignment at 1280, 1014 and 768 px.

A small public GET check against production returned HTTP 200 in 540, 213, 209 and 174 ms (rounded wall time, including network/TLS). These are not database-only measurements or a load test, and the deployed version may differ from this checkout. Localhost:5248 refused connections during this check; local database/cache timings could not be verified.


## Startup search cache warm-up

The API warms the shared player-name search index through a scoped repository in IHostedService.StartAsync before accepting HTTP traffic. Warm-up has a ten-second cancellation budget, logs elapsed time on success and a warning on failure/timeout, and never applies migrations. A temporary database outage does not prevent startup; the next search retries the normal bounded load. Host shutdown cancellation is propagated. The background refresh behavior below supersedes the former two-minute expiry. Both startup and normal requests use the same index-building method and IMemoryCache instance.


## Background player search refresh

After startup warm-up, a single hosted loop refreshes the player index every 90 seconds with a ten-second cancellation budget per load and a new DI scope/DbContext. Readers continue using the last published immutable index without taking the load lock. Successful loads atomically replace the memory-cache entry; failures/timeouts retain it and retry on the next tick. The entry no longer expires at two minutes and is protected from capacity compaction; it is replaced rather than accumulated. Shutdown cancels the timer/load. If no index has ever loaded, normal first-search warm-up is still available. Import/name changes appear after the next successful refresh. Startup success logs at Information; periodic success at Debug; failures at Warning. No database schema changes or migrations.


## Duel lobby and paged history

The web duel landing page places compact setup and match history side by side on desktop and stacks them on phones. History uses GET /api/duels/history/page?page=1: ten matches, accurate total count and page bounds, opponent nickname/display name, date, level and outcome. Deleted/missing accounts receive a neutral label. Names are projected in the paged database query rather than fetched per row. The original /history array endpoint is retained for native-client compatibility. Incoming candidates appear above the QR invitation in a highlighted approval panel; once approved, a lobby confirmation replaces the QR block. No schema changes or migrations.


## Admin duel start statistics

Admin Audit logs includes Live Grid Duel cards for match starts, rematch starts, invitations and current UTC-day starts. The admin-only `/api/admin/audit-logs/duel-activity` endpoint accepts the existing date filters; other audit filters do not change its totals. A match starts only when the countdown changes to Playing, not when its invitation or board is created. `Duel.Started` is saved as a `DuelMatch` event in the same transaction as room state, independently of simultaneous presence/answer events. Its entity ID is the unique match ID; rematches have new IDs and also emit `Duel.RematchStarted`. Details include room/match IDs, both account IDs, difficulty and rematch flag; no invite token or IP is stored. `Duel.Created` is now transactional and emitted once per new room. The report deduplicates IDs using the first event before applying dates. Legacy room-only Started events cannot identify every match/rematch and are excluded from reliable start totals; earlier invitation events can still contribute once per room. No historical starts are guessed or backfilled. Uses the existing AuditLogs table: no migrations required or applied.


## Agreed draws

Either connected participant can offer a draw during Playing, at most once per player per turn and with one pending offer per match. The opponent immediately sees the shared confirmation popup with Accept draw / Decline in Angular and Flutter. The popup opens once per offer and closes without sending a response when the offer, match, connection or phase becomes stale; the inline notice can reopen it. The timer keeps running, answers remain available, and neither offering nor declining resets the deadline or turn. A paused match must reconnect before responding. Acceptance records the existing Draw outcome with no winner in duel history; solo, league and global points are unchanged. Finishing/interruption clears pending offers, and rematches start clean. Commands require the current match ID; responses also require the exact offer ID. Durable command receipts and last-offer IDs prevent duplicate effects and stale retries. DrawOffered, DrawAccepted and DrawDeclined are transactional audit events available in admin filters. Uses room JSON and existing results/audit tables; no migration required.

Validation for difficulty alignment and agreed draws: 409 Release .NET tests passed; Angular production build and all 22 real-Angular fixture browser scenarios passed (including mobile board/dock fit and draw accept/decline). Flutter: 70 full-suite tests passed, followed by 17 focused duel tests after final text/message cleanup; analyzer reports no issues. The browser fixture uses no real API/database; no production deployment or migration was performed. Existing Angular initial-bundle and qrcode CommonJS warnings remain.

Draw popup update: production Angular build and all 23 real-Angular browser scenarios passed, including countdown progress while the popup remains open, accept/decline and stale-request cleanup. Flutter analyzer is clean; all 18 focused duel popup/responsiveness tests passed. Backend rules and schema were unchanged; no migration was needed or run.
