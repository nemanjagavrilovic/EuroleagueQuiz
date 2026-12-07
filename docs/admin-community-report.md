# Admin community reports

Open Admin → Audit logs → Your project, in numbers. Select the last 7, 30 or 90 UTC days. The report period is independent of audit-log filters and includes a partial current day. Audit collection began on 18 November 2026, so all windows are clamped to that date. On 7 December 2026, selecting 30 or 90 days covers 18 November–7 December (20 inclusive days); selecting 7 days covers 1–7 December. Windows automatically resume their full rolling length as time passes. All metrics, chart dates, post text and export filenames use the effective period.

Download report produces one ZIP containing linkedin-post.txt (the editable English draft), linkedin-graphic.png (1080px-wide branded image; height adapts to the reporting period), metrics.csv (aggregate chart values), and report-notes.txt (period, generation time and exact definitions). Upload the PNG and paste the text yourself; nothing is posted automatically. The report includes no emails, user names, account IDs, guest IDs or tokens.

GET /api/admin/audit-logs/community-report?days=30 is Admin-only, no-store, rate limited, and read-only. No migrations or data imports are needed. Deploy both API and frontend.

Daily runs are counted from persisted DailyGridAttempts and DailyGameAttempts, not from adding audit starts and completions. This prevents a guest attempt later claimed by an account from counting twice. Each Grid difficulty counts as one run. Registered practice is counted from first recorded PracticeStarted per account/game/session, deduplicated before the report date filter. Historical practice before tracking cannot be backfilled.

Registered gameplay excludes currently deleted accounts and admin accounts. New verified accounts are currently confirmed/non-deleted/non-admin accounts created during the report period. These account statuses reflect generation time, not a historical status snapshot. Guest identities are distinct browser/app IDs from audited activity and are never added to accounts to claim unique people. Reports disclose missing guest/practice tracking coverage. Bots and test traffic are not automatically detectable.

Charts fill missing days with zero, include all game modes, and derive totals and game shares from the same grouped records. Ties and empty periods are handled explicitly. Completion success, countries and returning-player rates are not inferred from incomplete data.

Run npm run test:community-report in client for ZIP, chart and CSV checks. Backend tests cover reconciliation, ties, empty periods, coverage gaps, retry deduplication, PostgreSQL query translation and invalid date windows.

## Registered versus guest gameplay

The audience chart, English post, PNG and CSV include audited registered game starts and guest game starts, with counts and percentage shares. Registered combines daily, ranked and practice starts; guests includes daily play. First starts are deduplicated before the date filter (registered by account/action/entity type/challenge or session; guests by action/attempt key). Completion events are not added and completion-only historical activity is not guessed. Currently deleted/admin account starts are excluded, consistent with the report.

This is explicitly a separate start-event metric from saved game runs. When a guest registers during an attempt, both a guest start and an account start may be recorded. Both are attributed to the actor type at that event, so their sum must not be described as unique attempts or people. Audit coverage or retention gaps affect this chart; historical starts are not backfilled. Zero audited starts produces zero shares.

The daily gameplay chart labels every date as day/month (UTC), with integer game-count ticks and horizontal gridlines. In the admin panel it scrolls horizontally on narrow screens. Downloaded images split longer periods into consecutive panels of up to 30 days with the same vertical scale, so all dates remain legible.
