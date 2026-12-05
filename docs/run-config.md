# Run configuration

Interact with **Inkwell Dive Rank** in the Atheneum to open the native Run Details
screen. Scanner placement and travel use the existing controls; Enter interacts
once the character is in range. This screen configures the party's next run, rather
than starting it.

The accessible UI is one panel containing a read-only Current configuration tree first,
followed by Rank and Challenge dropdowns. There are no tabs; Escape closes it.
The Challenge dropdown follows native challenge availability. Non-leaders can read
both dropdowns, but cannot open or change them; their tooltips explain that only the
party leader may change the rank or challenge. The panel is prepared before mounting,
and initial focus lands in Current configuration.

Ranked options follow the native order and include its easier mode. Challenge options follow the native catalogue;
unavailable entries remain readable with Enabled predicates preventing selection.
Their tooltips contain required rank, modifier descriptions and reward-claimed status.
Named modifiers include their native names immediately before their descriptions;
regular rank helpers without authored names continue to read just their descriptions.
The Challenge dropdown's own tooltip explains the shared one-time completion reward
once, rather than repeating its amount in each option. Non-leaders receive this
explanation alongside the party-leader restriction. Rank options also expose modifier
descriptions under a Modifiers heading in tooltips (as do challenge options).
Empty descriptions omit that heading. The Rank dropdown's own tooltip includes the highest
available rank, using its native name rather than a bare rank numeral.

Current configuration shows the applied party configuration: Selected Rank with the
native rank name, or Selected challenge with its name, required rank, completion reward
and (when claimed) reward-claimed status together in one row, in that order.
An initially collapsed Modifiers branch follows the summary when modifiers exist;
its tooltip lists native modifier names in order, matching the Daily Challenge tree.
Expand it to read the individual modifier rows: each combines its native name and
description, separated by a newline, without a redundant Modifier prefix.
Completion rewards name the native
Vault Dust currency and use each challenge's authored amount. Max Rank appears only
in the Rank dropdown's tooltip. All ten authored challenges in the installed
game data currently award 300 Vault Dust each; Casual Rank has no challenge reward.
The game tracks each reward's claimed status and prevents repeat claims.
Browsing a dropdown option
does not change the party configuration or preview it in Details. Selecting an option
invokes the native rank/challenge handler; the native party response updates Details.
There is no Apply or Start button.

Submitting a changed option immediately shows one Loading tree leaf while hiding
the retained summary and modifier branch. Equivalent rows and the branch's expansion
state survive completion. The panel, dropdowns and tree remain mounted.
Further submissions are blocked while awaiting the native transaction and party data.
The option list stays open with focus on the chosen option until the request resolves;
it then closes and focus returns once to the enabled dropdown, read with the applied
rank or challenge (the previous one if the game rejected the change). Escape still
closes the list at any time without cancelling the request.
Confirmed data repopulates the list; immediate native rejection/no-op or a failed
party refresh restores the last authoritative details. Closing/destruction invalidates
pending response callbacks. Browsing options alone does not show Loading.

The current selection is one labelled row using the native rank/challenge name
(including Casual Rank and No Rank). The native visual's current-rank field uses
`-` for Casual Rank and a bare number, including `0`, for normal ranks. The accessible
row instead uses the same native names as the rank dropdown, avoiding these ambiguous
symbols and numerals.

| Control | Action |
| --- | --- |
| Tab / Shift+Tab | Move between Current configuration, Rank and Challenge in that order (reverse with Shift+Tab) |
| Enter / Space on dropdown | Open its options |
| Up/Down in options or Current configuration | Browse rows |
| Right / Left in Current configuration | Expand / collapse the Modifiers branch; enter / leave its children |
| Enter on an option | Select an eligible rank or challenge; the list closes once the game applies it |
| Escape | Close an open dropdown first; otherwise close the panel |

Selection and Escape use initial key-down without repeats; navigation retains repeats.
Native party leadership, hub eligibility, transaction locks and challenge unlocks
are rechecked before selection. Browsing either dropdown leaves the applied party
configuration unchanged; selecting a normal rank clears an applied challenge, while
selecting a challenge applies that preset's rank and rules.

`RunConfigScreen` observes native prepared data and uses its callbacks without retaining
pooled Components. Ticker refreshes changed text/state in place. Dropdown option rows
are retained unless their IDs/order change; Details rows retain stable keys, with
CaptureFocus/RestoreFocus only for structural changes. Updates never restore unchanged
focus every frame or move focus out of another root. Native destruction removes the UI.

## Verification

The installed checks cover loading, retained tree/branch/child identities and
expansion state, scoped focus restoration, completion refresh and callback invalidation
(`script/test-run-config.ps1`), plus native lifecycle targets and scene teardown.
Direct Debug module builds/installations passed without warnings/errors. The final
layout passed 13 rank-screen checks, 12 Daily Challenge checks and 59 scene-opening/
cleanup checks. UTF-8 documentation and locale JSON checks passed.

Live checks after hotloads verified both root orders, Current configuration's native
No Rank naming, Max Rank in the Rank tooltip, the shared 300 Vault Dust
explanation, the challenge summary, native modifier-name tooltips and child rows, and
branch/child identities and expansion surviving an in-place refresh. Native scene/
localization data confirms the visual itself uses a bare number (including zero) and
a Casual Rank dash; all ten authored challenge reward definitions specify amount 300
and currency code 2005, whose native label is Vault Dust. Initial tree construction
seeds rank/challenge/max rank from authoritative party state and native options so
reattaching a visual does not depend on a replay of its data-ready callback.

Logical/native checks did not change the player's configuration or use desktop input.
Physical keyboard/listening, multiplayer leadership changes and online rejection
responses remain separate verification cases.

## Disconnect cleanup

The native world cleanup list omits Dive Rank, as it does Daily Challenge Details.
An AFK/lobby disconnect can unload RunDetails while leaving its native screen
registered; subsequent attempts to open it reuse an empty screen. The mod includes
RunDetails in both world teardown and explicit own-scene cleanup, and defers its scene
unload until native screen destruction completes. Native lifecycle callbacks remove
the accessible root; no stale selection or visual is retained across the next opening.

On 2026-12-05, live inspection after the user's AFK disconnect confirmed a registered
RunDetails screen with no visual and no loaded scene. Built/installed the cleanup fix
with zero warnings/errors and hotloaded generation 4 with matching loaded/disk module
timestamps. Native own-scene cleanup removed the orphan; reopening loaded a fresh
screen showing Selected Rank / No Rank. A subsequent native cleanup plus RunDetails
scene-unload sequence removed both screen and scene and returned focus to Game view;
reopening again mounted Current configuration with the correct selection. Left the
user's session and reopened Dive Rank running without changing the selected rank.
This verifies the teardown/unload/reopening sequence; an actual later AFK timeout and
login cycle remains a separate end-to-end check.

The screen-opening suite covers both cleanup hooks independently and idempotently,
native-owner preservation, and RunDetails scene-unload ordering. All 59 checks and
the installed rank-screen checks passed.
