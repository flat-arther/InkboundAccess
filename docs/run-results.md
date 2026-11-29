# Run results

## First-use tutorial

The first ready results screen opens one dialog titled Run results. Its first row
introduces the ended run's outcome, rank/challenge, accolades, party builds and daily
score where applicable. Following rows explain the results tree, item details,
action buttons, Continue and the emote view. Continue in the tutorial
acknowledges it and restores the original results focus; the separate results
Continue button advances the native credits/progression/hub sequence.

The tutorial runs in native `GameState.EndRun`, independently of gameplay-world
availability, movement, living-character or turn eligibility. It waits for the
mounted, enabled results root and application focus. Completion uses the existing
per-profile explanation store; unrelated auxiliary roots have no results tutorial.

Focused item details use [custom review buffers](item-buffers.md) through the
existing Alt review controls. Artwork is included there; F2 retains its stats action.

Native opening and closing fades are disabled; scene loading and data initialization still complete normally.

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

`Screens/EndRunScreen.cs` adapts the native `EndRunScreenVisual`. It presents one tree,
followed by the native Continue and Emotes buttons. The native View party details button
is omitted: its builds are in the Party branch. Buttons retain native labels when available.

Summary is a single static text leaf, with no children or expansion. Initial focus reads
`Summary:` followed by newline-separated lines. Every other tree branch
starts collapsed; the player chooses which further results to expand.
The tree contains, in order:

- Summary: Outcome (victory/defeat when shown), the game's boss/stage subtitle without an added header,
  Rank (dive rank, easy mode or challenge rank), and Challenge (name when applicable).
  The native dive rank is a bare number beside an icon, so it reads `Rank: 2`; easy mode and
  challenge rank keep their native wording.
- Daily challenge, for daily runs: total score, the victory-only victory/Glyphs/Kwillings/HP
  score breakdown, and the native score explanation.
- Accolades: the branch label adds totals, `Personal bests: n` and `Most in run: n`, omitting
  zero totals. Each player represented in the native results is one leaf, grouped by entity
  handle so identical names stay separate: `Name:` followed by one line per accolade, reading
  the statistic/value and its personal-best or most-in-run explanation. Solo results show personal
  bests; multiplayer selects one team-best accolade per qualifying party member, rather than
  every statistic for every player. Preserve the native empty-state text when there are no records.
- Party, also in solo play: its tooltip lists each player as `Name, aspect`. One row per player
  supplied by the native character previews, local player first and identified as You. Each
  player has the game view party tree's tooltip and build details: aspect with passive, trinket,
  bindings and augments, consumables, vestiges and vestige sets, read live by entity handle.
  Rows read `Aspect: name` (tooltip: description, then `Passive: name` and its explanation) and
  `Trinket: name`. The results tree is unlabeled; the panel carries the Run results title.
  Preview rows arrive after the main screen population.

| Control | Action |
| --- | --- |
| Tab / Shift+Tab | Move between the tree and each following button |
| Up / Down | Browse visible tree rows |
| Right / Left | Expand/enter a branch, or collapse/return to its parent |
| Enter on a branch, including a binding with augments | Toggle expansion |
| Home / End | First/last row at the current tree depth |
| Ctrl+Home / Ctrl+End | First/last visible row in the whole tree |
| Enter / Space on a button | Activate the native action |
| F3 (OpenEmotes chord) | Open the shared emote list through the native results button |
| Escape in emotes | Close the emote list and restore results focus |

Escape does not dismiss the results. Summary has no action; continuing requires
the Continue button. Equipment rows use inline tooltips; Enter on equipment leaves does nothing.
Results inspection cannot cast bindings, consume, move or drop equipment.

The Continue button submits the game's handler, preserving credits, progression/logbook,
daily leaderboard and hub sequencing. Emotes opens the shared [direct emote list](emotes.md);
Enter/Space plays the selected emote through the native slot handler. The game's detail card
has no adapter: the tree already carries its information, and native input cannot open it.

Native population hooks copy text while localization contexts are valid. No pooled screen
Components or temporary accolade lists are retained. The ticker mounts roots once the
native view is both visible and interactable, so opening focus does not announce the
results as disabled during the native input lock. It
refreshes native visibility/interactability and removes finished views. Repopulation
preserves the results tree's focus and expansion. Activations validate the current
root and native readiness before invoking game handlers.

## Verification

Repeated result Set updates retain their mounted panels, trees and action
controls while refreshing content and restoring focus/expansion. See [UI refresh](ui-refresh.md).

`scripts/deploy.ps1 -NoRestore` builds and installs directly into the game.
`scripts/test-endrun.ps1` checks declared Harmony targets, overloads and injected parameter
names/types against installed game metadata, plus the adapter's localization keys, without
launching Unity. It does not test runtime focus, speech or native transactions.

Live verification remains pending for solo victory/defeat, daily victory/defeat, multiplayer
accolades and party builds, emotes, and credits/logbook continuation.
