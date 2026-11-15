# Run results

## First-use tutorial

The first ready results screen opens one dialog titled Run results. Its first row
introduces the ended run's outcome, rank/challenge, accolades, final build and daily
score where applicable. Following rows explain the results tree, item details,
action buttons, Continue and available party/emote views. Continue in the tutorial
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
followed by the native Continue, View party details and Emotes buttons. Party details is
hidden in solo play, matching the game. Buttons retain native labels when available.

Summary is a single static text leaf, with no children or expansion. Initial focus reads
`Summary:` followed by newline-separated lines. Every other tree branch
starts collapsed; the player chooses which further results to expand.
The tree contains, in order:

- Summary: Outcome (victory/defeat when shown), the game's boss/stage subtitle without an added header,
  Rank (dive rank, easy mode or challenge rank), and Challenge (name when applicable).
  Native wording is preserved, including zero ranks, which now read `Rank: 0`.
- Daily challenge, for daily runs: total score, the victory-only victory/Glyphs/Kwillings/HP
  score breakdown, and the native score explanation.
- Accolades: one expandable name per player represented in the native results, grouped by
  entity handle so identical names stay separate. Each accolade is a statistic/value leaf,
  with the personal-best or most-in-run explanation in its tooltip. Solo results show personal
  bests; multiplayer selects one team-best accolade per qualifying party member, rather than
  every statistic for every player. Preserve the native empty-state text when there are no records.
- Your final build: an aspect leaf with its description followed by `Passive name: explanation`
  in the tooltip, trinket, bindings and their augments,
  consumables, vestiges, and vestige sets with counts and earned/unearned thresholds.
  Equipment descriptions use the existing parameter, rarity, stat and icon formatting.
- Party, in multiplayer: the names supplied by the native character previews, with the
  local player identified as You. Preview labels arrive after the main screen population.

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
| Escape in party details, emotes or a detail card | Close that view and restore underlying focus |

Escape does not dismiss the results. Summary has no action; continuing requires
the Continue button. Equipment rows use inline tooltips; Enter on equipment leaves does nothing.
Results inspection cannot cast bindings, consume, move or drop equipment.

The Continue button submits the game's handler, preserving credits, progression/logbook,
daily leaderboard and hub sequencing. Party details opens a separate tree of native player
builds, closed with Escape. Emotes opens the shared [direct emote list](emotes.md);
Enter/Space plays the selected emote through the native slot handler. Explicit detail cards have
an accessible details tree, closed with Escape; incidental hover cards do not take focus.
Party/detail-card auxiliary adapters are scoped to the run-results flow; emotes use their own handler.

Native population hooks copy text while localization contexts are valid. No pooled screen
Components or temporary accolade lists are retained. The ticker mounts roots once the
native view is both visible and interactable, so opening focus does not announce the
results as disabled during the native input lock. It
refreshes native visibility/interactability and removes finished views. Opening an auxiliary
view preserves the results tree's focus and expansion. Activations validate the current
root and native readiness before invoking game handlers. Closing results also
cleans up its auxiliary roots.

## Verification

Repeated result, emote and explicit-card Set updates retain their mounted panels, trees and action
controls while refreshing content and restoring focus/expansion. Party-details updates retain
member rows, and native Clear starts repopulation of the existing view. See [UI refresh](ui-refresh.md).

`scripts/deploy.ps1 -NoRestore` builds and installs directly into the game.
`scripts/test-endrun.ps1` checks declared Harmony targets, overloads and injected parameter
names/types against installed game metadata, plus the adapter's localization keys, without
launching Unity. It does not test runtime focus, speech or native transactions.

Live verification remains pending for solo victory/defeat, daily victory/defeat, multiplayer
accolades and party details, emotes, detail-card return focus, and credits/logbook continuation.
