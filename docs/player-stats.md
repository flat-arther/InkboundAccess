# Player stats

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

F2 opens the native Stat Details panel from gameplay or Equipment focus. The
`OpenPlayerStats` action is remappable in `InputBindings.json`; the same configured
chord closes the panel. Opening submits the native menu button, preserving its
locks, tutorial restrictions, sound and screen toggle behavior.

The accessible panel contains a category tree followed by Close. Core (five rows),
Attack (five), Defense (two) and Effect Power (six) follow native asset order and
start expanded. Category and stat names use game localization. Each stat reads
the native formatted functional value; its description supplies the native
tooltip explanation using the current local player's localization context.
The separate HUD-only group is excluded. Native row/category visibility is preserved.

The Movement description uses only the native tooltip explanation. The mod does
not append a converted meter total or a calculated per-turn allowance. Native
stat values remain in their existing Player Stats rows.

| Control | Action |
| --- | --- |
| F2 (default) | Open or close Player Stats (`OpenPlayerStats`) |
| Up / Down | Browse visible tree rows |
| Right / Left | Expand/enter a category or return/collapse |
| Home / End | First/last row at the current tree level |
| Ctrl+Home / Ctrl+End | First/last visible tree row |
| Tab / Shift+Tab | Move between the tree and Close |
| Enter / Space on Close | Close through the native button |
| Escape | Close through the native button |

Stat leaves are read-only. Focus invokes native stat hover/unhover callbacks and
hover audio. Values are read from current native rows without rebuilding the
tree, preserving focus and expansion and avoiding automatic speech on stat changes.
The panel follows native visibility and input readiness; gameplay View input is
disabled while native Stat Details is visible. Closing restores underlying focus.

Implementation: `src/Screens/StatDetailsScreen.cs`, with tick/shutdown in
`src/Core/Ticker.cs`. The adapter never retains pooled native Components.

## Verification

`scripts/test-pause.ps1` includes this adapter in declared Harmony target/injection,
localization and installed DLL checks. Build/install results are recorded in the
development log. Live
opening speech, focus restoration and stat changes still require in-game verification.
