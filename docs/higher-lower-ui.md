# Higher or Lower presentation

This update changes Angular presentation only. API contracts, database, scoring and banking rules are unchanged. No migrations or imports are required for this UI update.

The game uses the existing theme tokens and displays no new images. During active play, a scoped layout lease hides the site footer; completion, loading failure and route destruction restore it. Instructions and keyboard help use a shared native-dialog wrapper, with background inertness, Escape/backdrop close and restored invoker focus. Guest registration prompts remain after completion without automatically scrolling away from the result.

## Reveal sequence

Server response supplies correctness, actual value and score. The UI never predicts them. The reusable requestAnimationFrame numeric utility animates the target to the actual value for 1,000 ms with cubic ease-out. Color and feedback follow at 1,000 ms. At 1,150 ms continuation actions appear and the points counter animates for 150 ms. Gameplay shortcuts unlock after the entire sequence. Both increasing and decreasing numbers use the same animation; correctness determines the color. Percentage tracks use 0–100 with the original target retained; averages have no arbitrary percentage scale. Numbers use tabular digits. Reduced motion skips directly to the final presentation. Navigation, restart and question replacement cancel animations and pending timers.

## Input and recovery

H/Up and L/Down answer; Enter continues; B banks; ? opens help. State guards apply to both keyboard and mouse. Repeats, modifier combinations, editable controls and open dialogs suppress gameplay shortcuts. Enter on a focused button retains native activation and never also invokes the global shortcut. Requests are unsubscribed on destruction. A failed command restores saved server state before allowing another action.

## Progress history limitation

The unchanged API returns only the latest answer result. This browser saves correct/incorrect segment outcomes under the server attempt/session ID, independently of points, so mistakes do not erase earlier results. On another browser, after clearing local storage, or for attempts predating this update, older results cannot be reconstructed. Such segments are marked answered with an unknown result rather than inventing correctness. The server remains authoritative for scoring; local history is decorative.

## Verification

Run `npm run test:higher-lower` for the reusable animation, cancellation, reduced-motion, keyboard policy and history tests. Browser regression checks use mock responses to exercise server-result presentation, request lockouts, dialog focus, banking, continuation after mistakes, refresh history, final-question completion, and desktop/mobile sizing. No test requires a database migration.
