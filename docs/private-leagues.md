# Private leagues

## Features

Registered, confirmed, non-deleted accounts can create private leagues and belong to multiple leagues. Each league has a unique ID, an owner, immediate daily scoring, one to seven selected game modes and its own paginated standings. Player Grid always keeps all four difficulties and the existing weighted maximum of 100 points per day. The global leaderboard keeps its existing scoring and tie rules.

Use **My leagues** in the header or home-page invitation. Create a league and select its games. Scoring starts immediately. The owner is added automatically. The creation screen displays the invitation link and a new 6-character access code. Copy these before leaving that screen.

Friends open `/leagues/join/{leagueId}`, sign in if necessary, and enter the code. They can also use My leagues → Join with an invitation and paste the link/ID and code. Opening a link never creates membership. Repeating a successful join is idempotent. Accounts can join any number of different leagues; the membership primary key is `(LeagueId, UserId)`.

## Access code

New codes contain six uppercase letters/digits and are generated with a cryptographic random generator. Existing twelve-character codes remain accepted until rotated. The code is stored using ASP.NET Identity's salted password hashing and never included in URLs, list/detail DTOs, audit metadata or frontend storage. The plaintext code is returned only at creation and owner-requested rotation. The owner can generate another in Members; the old code immediately stops working while existing members keep access. Share the code separately from the link. Anyone with both and an active account can join; this is shared-code access, not an owner approval workflow.

Join is limited to 8 requests per account per minute; creation/owner mutations to 10 per account per minute, configurable under `RateLimiting:LeagueJoin` and `RateLimiting:LeagueWrite`. Reads require membership. Only owners can change games, rotate codes or remove members. Deleted-owner leagues are hidden. Member lists use display names, not emails or phone numbers. League pages stay out of the public sitemap and analytics page allowlist.

Concurrent joins, rotations and lineup changes lock the same league row in a short transaction. A join rechecks the verified code hash under that lock, so a rotation racing with verification cannot admit an obsolete code. Composite membership uniqueness prevents duplicates.

## Scores and changing games

The league does not generate extra questions or attempts. Game links use `mode=ranked` and a non-secret `league` context parameter. The existing game APIs continue to save the same Ranked attempts; league tables read these results. Practice, guests and unranked claimed guest attempts do not count.

A member participates from the UTC calendar day they join, with no waiting period. Today’s already-saved Ranked results count immediately, even if played before joining that day. Results from earlier dates are excluded. A new league starts on its creation day. Legacy scheduled start/eligibility fields no longer delay existing leagues or memberships; the effective dates are derived from creation/join timestamps. Tables support Today, This week, This month and All time, with an optional selected-game filter. Members with zero scores are included, equal points share a rank, and every page has 20 rows.

**Owners can change league games at any time.** The current game selection applies immediately to all reporting periods, including already-earned eligible Ranked scores. Removing a game removes its contribution from this league's totals; adding it includes existing eligible scores. This never changes the stored attempts, other leagues or the global table. The UI explains this and asks for confirmation. This behavior follows the requested owner control, rather than freezing historical lineups.

The existing weighted Grid and legacy Grid calculation is reused by the shared leaderboard repository. Global-only requests additionally exclude users who have disabled global leaderboard visibility. League queries additionally require a matching membership, its UTC join day, and an enabled league game.

## API

All routes require authentication and return no-store responses.

- `GET /api/leagues?page=1`
- `POST /api/leagues` with `{ "name": "Hoop Club", "games": ["grid", "team-history"] }`
- `GET /api/leagues/{id}`
- `DELETE /api/leagues/{id}` (owner only)
- `POST /api/leagues/{id}/join` with `{ "code": "<6-character code>" }`
- `POST /api/leagues/{id}/leave` (members only; owners cannot leave)
- `POST /api/leagues/{id}/access-code` (owner only)
- `PUT /api/leagues/{id}/owner` with `{ "newOwnerId": "<member-user-id>" }` (owner only)
- `PUT /api/leagues/{id}/name` with `{ "name": "New league name" }` (owner only)
- `PUT /api/leagues/{id}/games` with `{ "games": ["grid", "five-player"] }` (owner only)
- `GET /api/leagues/{id}/members?page=1`
- `DELETE /api/leagues/{id}/members/{memberId}` (owner only; the owner cannot be removed)
- `GET /api/leagues/{id}/leaderboard?period=today&game=all&page=1`

Audit events: `League.Created`, `League.OwnershipTransferred`, `League.Renamed`, `League.Deleted`, `League.Joined`, `League.Left`, `League.AccessCodeRotated`, `League.GamesUpdated`, `League.MemberRemoved`. Removal success includes the target member ID in audit metadata. Mutation denials record a status code, never the supplied invitation code or its hash.

## Database and deployment

Migration **20261214172655_PrivateLeagues** creates only `Leagues`, `LeagueGames`, `LeagueMembers` and their foreign keys/indexes. Existing users, game attempts and points are unchanged. The migration and updated model snapshot are prepared; **no database migration was applied during implementation**.

After confirming the intended connection string and taking your backup, run this yourself from the solution directory:

```powershell
dotnet ef database update --project EuroleagueQuiz.Infrastructure --startup-project EuroleagueQuiz.Api
```

Deploy the API and Angular build together after applying the schema change. The existing production deployment script also applies pending migrations when you explicitly execute it; that script was not run for this work. No new secrets or environment variables are required for league codes.

Backend tests cover access/ownership, multi-league joins, retry and rotation rejection, creation dates, editable game lineups after start, zero-score standings, shared ranks, privacy and PostgreSQL score query translation. Browser verification uses mocked API responses to check the UI without modifying local or production data. A live database flow should be checked after you apply the migration.

## Immediate scoring and shorter codes update

No additional migration is required for this update. The existing StartsOn/EligibleFrom columns are retained for schema and client compatibility; new rows store today and query eligibility uses creation/join timestamps instead of old scheduled dates. The optional legacy create-request `start` property is ignored. UTC join-day extraction is explicit in PostgreSQL (`AT TIME ZONE 'UTC'`) so database session time zones cannot shift scoring days; see [Npgsql date/time translations](https://www.npgsql.org/efcore/mapping/translations.html).

New/rotated codes have six characters; legacy twelve-character codes are accepted until rotation. The existing eight-join-attempts-per-account-per-minute rate limit remains in place, and codes are still hashed and shared separately from links. Deploy both API and frontend for the new behavior. No database update or migration was executed for this change.

## Global visibility and removing members

Profile → **Show me on the global leaderboard** lets an authenticated player hide all their global results, including historical periods. Points and Ranked attempts are still saved; turning visibility back on restores their results. Private league tables continue to include them. Existing and new users remain visible by default.

`PUT /api/auth/profile` accepts optional `showOnGlobalLeaderboard: true|false`; omission or null preserves the preference for older/mobile clients. Auth responses and `/api/auth/me` return the saved preference. Global standings filter hidden users before ranking, pagination, totals and the current-user position are calculated. The global API uses no-store responses.

Migration **GlobalLeaderboardVisibility** adds only `AspNetUsers.HideFromGlobalLeaderboard` with a false default, preserving current visibility. It has been prepared but **not applied**. Apply pending migrations yourself before running this API version. No new configuration is needed.

In Members, owners can remove another member using the shared confirmation modal. This removes only that membership and its league-table contribution, leaving the account, global results and other league memberships intact. Removed users lose access to league details, members and standings. The backend checks ownership again inside the same league-row transaction used by joining/rotation. Owners cannot remove themselves.

Removal is not a ban: anyone holding a valid current invitation code may join again. The confirmation explains that the owner should rotate the access code to invalidate the previous invitation. A new membership uses its new join day; no extra Ranked attempts are created. Removal requires no schema changes.

## Leaving a league

Non-owner members have a **Leave league** button on the league page. The shared confirmation modal explains that leaving removes their league membership and standings entry, while retaining their account, global points and other leagues. Cancel sends no request. Success redirects to My leagues; failure leaves the user on the current league page.

`POST /api/leagues/{id}/leave` uses the authenticated user ID only; no target member ID is accepted. The service requires active membership and refuses owners. The repository repeats the owner check inside the league row lock, removes only the caller's membership and leaves game attempts untouched. Subsequent private league reads are denied. Successful and denied leave actions are audited as `League.Left`. Existing league-write rate limits apply. Rejoining requires the current invitation code and creates a new membership with the current join day. No migration is needed or applied for this feature.

## Deleting a league

The owner can open **Rules → Delete this league** and confirm using the shared danger confirmation modal. The confirmation names the league, explains that deletion is permanent for all members and explicitly preserves accounts, saved game results, global points and other leagues. Cancel sends no request; failure keeps the league page intact; success redirects to My leagues and refreshes the list.

`DELETE /api/leagues/{id}` requires an active owner account. Ownership is checked both in the service and again under the existing league-row lock in the repository. Only the league row is deleted; existing database cascades remove its game selection and memberships. There is no cascade into user accounts or daily attempts. Its invitation link/code no longer grants access. The action is audited as `League.Deleted` and uses the existing league-write rate limit. No migration is needed or applied for this feature.

## Renaming a league

The owner can use **Rules → Edit league name → Save name**. Names are trimmed and validated with the same rule as creation: 3–60 characters, without control characters. Cancel restores the saved name; failures keep the entered value so it can be corrected or retried. Success updates the league heading immediately. The league ID, invitation link/code, game selection, memberships and saved scores are unchanged.

`PUT /api/leagues/{id}/name` accepts `{ "name": "New league name" }`, requires active ownership and rechecks ownership inside the league row lock. The existing league-write rate limit applies and the action is audited as `League.Renamed`. No migration is needed or applied.

## Transferring league ownership

In **Members**, the current owner can choose **Make owner** next to another member and confirm in the shared danger modal. It explains that the new owner receives full league control, including deletion and member management; the previous owner remains a regular member and can leave. Only the new owner can transfer ownership back.

`PUT /api/leagues/{id}/owner` accepts `newOwnerId`. The service requires current active ownership and a different active, confirmed member of this same league. The repository checks current ownership, target membership and active account status again while holding the existing league row lock. This serializes transfer with leaving, removal and deletion. Only `League.OwnerId` changes: memberships, join dates, game selections, invitation code/link and results are preserved. The previous owner loses management rights immediately, while the new owner cannot leave until transferring ownership again.

The UI refreshes roles/member actions, clears any locally displayed invitation code and enables Leave league for the previous owner. Failed or canceled transfers preserve the current ownership. The action is audited as `League.OwnershipTransferred` with previous/new owner IDs and uses the league-write rate limit. No migration is needed or applied.

## New-owner email notification

After an ownership transfer is committed, the new owner receives an English email through the existing Resend integration. It uses the same Courtside layout as account confirmation emails, names the league, explains the new management rights and links to `/leagues/{id}`. The recipient is loaded from the new owner's confirmed, active account; the client cannot supply an email destination. Invitation codes, tokens and other members' contact details are never included.

The link uses `Client:BaseUrl`; sending reuses existing `Resend` settings. No additional secrets, configuration keys or migrations are required. Failed or canceled delivery is logged using league/user IDs and failure type, and does not undo ownership or make the transfer fail. Delivery is attempted once after the successful transfer; there is no automatic retry/outbox.

## Unique league names

League names are globally unique, including leagues whose owner accounts were deleted. Creation and rename return HTTP 409 with a friendly message for conflicts. Surrounding spaces and capitalization do not distinguish names; accents and internal spaces remain significant. An owner can keep the current name or change capitalization. Physical deletion frees the name.

The database generates `NormalizedName = upper(btrim("Name"))` and enforces `IX_Leagues_NormalizedName`. The availability query uses that same PostgreSQL expression. A precheck improves feedback; the database constraint prevents concurrent create/rename races, which are mapped to HTTP 409. The frontend preserves input; on create it returns to the name step for correction.

Migration **UniqueLeagueNames** is prepared, never applied by the assistant. It checks for existing case/space duplicates and stops with an explanatory error rather than renaming or deleting leagues. Resolve duplicates yourself before applying it. This read-only query lists collisions:

```sql
SELECT upper(btrim("Name")) AS normalized_name,
       array_agg("Id") AS league_ids, array_agg("Name") AS names
FROM "Leagues"
GROUP BY upper(btrim("Name"))
HAVING COUNT(*) > 1;
```

## Admin league management

Admins can open the profile menu → **Manage leagues** (`/admin/leagues`). The dashboard shows current league count, distinct non-deleted member accounts, non-deleted memberships and the number of leagues whose owner account was deleted. These are existing-data counts, not lifetime-created counts; physically deleted leagues are excluded. Search by league/owner, view game selection and UTC creation dates, and paginate 20 rows at a time. Access codes/hashes and scores are not exposed by this admin list.

`GET /api/admin/leagues?search=&page=1` and `DELETE /api/admin/leagues/{id}` require the Admin role plus an active, confirmed administrator verified in the database. Admin deletion also works for leagues with deleted owners. It uses the league-row lock, removes only league data through existing cascades, and preserves accounts, daily attempts/global scores and other leagues. The UI requires the shared danger confirmation. Every successful or denied deletion is recorded as `League.AdminDeleted`, with actor and league ID; the admin-action rate limit applies. No admin feature migration is needed beyond the unique-name migration described above. No migration or live deletion was executed during implementation.
