# Daily Challenge Details

Focused item details use [custom review buffers](buffers.md) with the existing
Alt controls. Artwork is included there; set breakdowns stay out of tooltips.

Interact with **Daily Challenge Details** in the hub to open this panel. It previews
the daily challenge; there is no Start or Apply action here.

The panel contains the Details tree, Player count and Leaderboard, in that order.
Initial focus lands on the tree's first information leaf. Escape closes it.
Player count offers Solo, two, three and four players, initially matching the party.
Selecting a count previews its daily setup without changing party membership or run
configuration. All players can use this preview selector.

Details starts with one leaf combining the native general description and any conditional
unscored or XP boost notice, separated by a newline, followed by Loadouts, Modifiers and Books. Loadouts and Modifiers start
collapsed. Each loadout reads “Aspect: [name], trinket: [name]”; its tooltip contains
the aspect description. Expanding it exposes the passive, starter bindings and paired
trinket, with the same native text and item review details as aspect selection.
Loadouts are available choices, not assignments to named party members. Authored slots
keep repeated aspects separate and preserve aspect/trinket pairing even if a trinket
cannot be resolved. All entries are for review: they cannot equip, cast or ping items.

The Modifiers tooltip lists modifier names. Expand it to inspect each modifier's name
and description separately. Books is one leaf whose tooltip lists the books in run
order, followed by the villain and its description. Native data and localization are
authoritative; passive, binding, modifier and trinket parameters use native contexts.

Changing player count shows Loading while retaining and hiding the previous rows. The selector
and Leaderboard are gated until the native deferred refresh completes. Missing daily
data produces a Details unavailable row rather than retaining the old setup. The panel,
dropdown and tree remain mounted, and equivalent rows retain their identities and
expansion paths. Updates restore focus only within Details and cannot take focus from another
panel. Native destruction removes the accessible panel and clears its retained data.

The panel participates in native world-screen cleanup, including lobby disconnects and
resume. The game omits Daily Challenge Details from its own-scene cleanup list; the mod
adds it before either cleanup path runs. Native close/destruction then removes the old
screen, so the next interaction loads a fresh visual instead of reusing an empty screen.
Scene unload waits for native screen destruction, as with other separately loaded menus.

## Controls

- Tab / Shift+Tab: move between Details, Player count and Leaderboard.
- Enter / Space on Player count: open its dropdown; Up / Down browse options and
  Enter selects one. Browsing alone does not change the preview.
- Up / Down in Details: read visible tree rows.
- Right / Left: expand or enter a branch, or collapse or return to its parent, following
  the shared tree navigation settings. Enter toggles a branch; leaves have no action.
- Enter / Space on Leaderboard: use the native action to close this panel and open
  the Logbook leaderboard for the selected player count. The Logbook primes its filters
  before its initial request, so non-Solo responses pass the same stale-response guards.
- Escape: use the native close action. Escape closes an open dropdown first.

The handler primes the dropdown and details before mounting, with initial focus on
the tree. It uses native callbacks and buttons, without synthetic desktop input.

The matching-layout update only changed the tree/dropdown order and initial focus;
the existing tree content, review behavior, loading and native actions are unchanged.
Built/installed with zero warnings/errors and passed all 12 installed Daily Challenge
checks. After hotloading generation 7, live inspection confirmed the order is tree,
Player count, Leaderboard and first focus lands on the general information leaf.

## Verification

The 2026-12-05 redesign passed a direct module build/install with zero warnings/errors
and 12 installed tree/loading/focus/lifecycle checks. In the authorized existing hub
session, all four player counts produced matching loadout counts. Four players retained
both Star Captain entries with their different trinkets. Native keyboard-event routing
expanded loadouts and their passive/binding children; Enter on review leaves left the
player's equipped aspect unchanged. The panel and equivalent expanded branches survived
four-to-three-to-two-to-one-to-four preview changes, with focus remaining on Player count.
Live inspection confirmed modifier names in the branch tooltip, individual modifier
descriptions, one Books leaf, and no item-ping bindings on loadout rows. These checks used
the loopback interface; physical keyboard and screen-reader listening checks remain separate.

On 2026-12-05, reproduced the disconnect failure in the existing hub session by sending
native own-scene world cleanup followed by unloading the Daily Challenge scene. Before
the fix, the visual disappeared but its native screen remained registered. After module
installation and hotload, the same sequence removed both screen and scene; interacting
again mounted a new accessible panel focused on Player count. The patched cleanup also
removed the already-orphaned screen. This exercised the cleanup/unload sequence without
forcing a lobby disconnect or interacting with other players; an actual subsequent
disconnect/resume remains a separate end-to-end check.

The module build/install passed with zero warnings/errors. All 54 screen-opening/scene
cleanup checks and nine installed Daily Challenge checks passed. Both native world cleanup
Harmony targets were present in the running module.

Direct build/install, declared Harmony target and parameter checks, localization checks,
installed production loading/focus/lifecycle checks and shared UI focus checks are run
without launching the game.

On 2026-12-05, background live testing in the existing hub session selected all four counts
through the Details dropdown and invoked its native leaderboard handler. Every real backend
request completed with matching requested/current filters and no error: Solo returned six rows,
two players one row, and three/four players empty results. The session returned to Game View.
The module build/install passed with zero warnings/errors, alongside nine Daily Challenge and
72 Logbook checks. This check used the local testing interface without desktop input; it does
not substitute for a physical keyboard or screen-reader listening check.
