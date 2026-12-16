# EuroLeague Player Grid

Initial data-foundation implementation for a EuroLeague player grid application.

## Current stack

- ASP.NET Core Web API / .NET 8
- Angular 17
- Entity Framework Core
- PostgreSQL
- Repository pattern: Controller → Service → Repository

## Solution structure

```text
EuroleagueQuiz.Api             HTTP controllers and application startup
EuroleagueQuiz.Application     DTOs, services, and application interfaces
EuroleagueQuiz.Domain          Entities and repository interfaces
EuroleagueQuiz.Infrastructure  EF Core, PostgreSQL, and repository implementations
EuroleagueQuiz.Tests            Automated tests
client                         Angular application
```

## Review and load testing

See [the local-first testing guide](docs/testing-and-load-testing.md) for correctness checks, portable k6 setup, isolated-database gameplay tests, monitoring and a bounded production smoke test. Test scripts never apply database migrations.

## Database setup

The application uses PostgreSQL. Create the database in PostgreSQL or let the EF Core migration create it, then configure `ConnectionStrings:Postgres` in `EuroleagueQuiz.Api/appsettings.json` or through user-secrets/environment configuration.

Example connection string:

```text
Host=localhost;Port=5432;Database=EuroleagueQuiz;Username=postgres;Password=postgres;
```

After NuGet restore succeeds, create the first migration:

```powershell
dotnet tool install --global dotnet-ef
dotnet ef migrations add InitialCreate --project EuroleagueQuiz.Infrastructure --startup-project EuroleagueQuiz.Api --output-dir Persistence/Migrations
dotnet ef database update --project EuroleagueQuiz.Infrastructure --startup-project EuroleagueQuiz.Api
```

## Run the API

```powershell
dotnet restore
dotnet run --project EuroleagueQuiz.Api
```

The API exposes the initial data endpoints:

```text
GET /api/players
GET /api/players/{id}
GET /api/players/common?firstTeamId=1&secondTeamId=2
GET /api/teams
GET /api/teams/{id}
GET /api/seasons
GET /api/seasons/{id}
POST /api/import/seasons/E2013
POST /api/import/seasons
```

The importer uses the InCrowd EuroLeague v2 feed:

```text
https://feeds.incrowdsports.com/provider/euroleague-feeds/v2/
```

`POST /api/import/seasons/E2013` imports one season. `POST /api/import/seasons` imports all provider seasons from 2013 onward. Imports are idempotent and use the unique player/team/season relationship constraint to prevent duplicates.

## Run the Angular client

```powershell
cd client
npm install
npm start
```

The external basketball data provider is intentionally represented by an abstraction and has not been hard-coded. A licensed provider must be selected before implementing the historical and future-season importer.

## Inspect the InCrowd response structure

Before changing the database model, inspect real provider responses without writing to the database:

```powershell
.\scripts\inspect-incrowd-api.ps1 -SeasonCode E2013 -TeamCode red
```

The script saves raw responses and a shape summary under `api-samples`. It calls only the read-only season, clubs, and club-people endpoints.

## Public nicknames

Registration and Profile support an optional nickname in the Angular and Flutter
apps. A nickname becomes the public display name, including on leaderboards.
Without a nickname, existing users keep their first and last name. Clearing it
restores that full name. Account IDs, scores, email and sign-in methods stay the
same. Nicknames use 3–20 letters, numbers or underscores and are unique regardless
of capitalization. Logically deleted accounts retain their nickname.

Apply the `20261121141817_UserNicknames` migration manually to the intended
PostgreSQL database before starting the updated API. It adds two nullable columns
and a unique index; existing user and score rows are preserved.

```powershell
dotnet ef database update --project EuroleagueQuiz.Infrastructure --startup-project EuroleagueQuiz.Api
```

The existing registration/profile endpoints accept `nickname`. Profile requests
that omit it (or send null) preserve the saved nickname for older clients; sending
an empty string clears it. Auth responses include the optional nickname alongside
the derived `displayName`. The database unique index also protects simultaneous
claims, returning a readable error if another user wins the nickname.

## Live Grid Duel

Registered players can challenge friends in a separate live X/O Grid mode. See [setup, rules, manual migration and cross-app checks](DUELS.md).


### Courtside portal header

The Angular header uses a separate brand/account row and 17px navigation rail, with a rounded NEW badge on Live duels. Secondary destinations live under the desktop More disclosure and appear directly in the mobile burger menu (900px and below). Outside click, navigation and Escape close disclosures; Escape restores trigger focus. Profile/admin links and footer destinations are retained. Header UI regression checks are part of `client/scripts/test-duel-ui.cjs`. No API or schema changes.
