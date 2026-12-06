# Higher or Lower setup

No migrations or data imports were automatically applied during implementation.

1. Back up the target database.
2. Review the AddPlayerSeasonStatistics migration, then apply it yourself from the repository root:

```powershell
dotnet ef database update --project EuroleagueQuiz.Infrastructure --startup-project EuroleagueQuiz.Api
```

3. Start the API. Sign in as an Admin and use your API access token in the Authorization header. POST a multipart/form-data request to `/api/admin/statistics/seasons/2025`, with the file field named `file`, selecting `euroleague_players.csv` from the archive. The endpoint imports only E2025 and atomically replaces that season's statistics. Reimporting does not duplicate records. All rows are validated before saving; game-level box scores are not accepted.
4. Alternatively, PowerShell 7 supports this upload (keep the token in your terminal, never commit it):

```powershell
Invoke-RestMethod -Method Post -Uri 'http://localhost:5248/api/admin/statistics/seasons/2025' -Headers @{ Authorization = "Bearer $adminAccessToken" } -Form @{ file = Get-Item 'C:\Users\Nemanja\Downloads\archive\euroleague_players.csv' }
```

5. Open `/game/higher-lower` for guest daily play, or `/play/higher-lower` for signed-in mode selection. Guest attempts already viewed today are claimed as unranked on registration, following the existing policy. Practice has unlimited fresh runs and is excluded from the leaderboard; practice sessions expire after 24 hours or API restart. Daily attempts survive API restarts.

## Rules

Ten questions, ten different players. Correct: +10 unbanked points. Wrong: reset unbanked points to zero and continue with remaining questions. Keep my points ends the run and banks the current amount. Question ten banks automatically, including zero after a wrong final answer. Only banked ranked points count. Abandoned runs do not bank automatically. Refresh restores state. Resets at 00:00 UTC; no streak carries across days.

Season selection changes on July 1: December 2026 and January 2027 use E2025; July 2027 uses E2026. The required season must be imported explicitly; the game does not silently use older or partial seasons. Import completed seasons only.

Minimum sample: 10 appearances; free throws 30 attempts, two-pointers 50, three-pointers 30. Aggregate transferred players across clubs using totals, not averages of averages. Values round to one decimal before comparisons; thresholds never tie the displayed actual value. Each set contains five higher and five lower answers in random order. Answers/future questions never appear in start responses. Questions freeze in the daily challenge JSON so reimports cannot change an ongoing run.

Higher or Lower adds up to 100 points to the overall daily maximum (700 across seven games). Historical totals before December 4, 2026 retain the 600-point maximum. Existing scores are untouched. Guest daily starts/completions use the existing database audit interceptor; practice uses the existing practice auditor. Browser analytics use the existing consent-controlled quiz start/answer/complete events.

Use the same reviewed migration and authenticated statistics upload in production after taking its backup. Never upload the database backup to source control. Mobile app integration is a separate follow-up; this change provides API endpoints and the Angular game.
