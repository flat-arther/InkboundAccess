# Daily Challenge Details

Focused item details use [custom review buffers](buffers.md) with the existing
Alt controls. Artwork is included there; set breakdowns stay out of tooltips.

Interact with **Daily Challenge Details** in the hub to open this panel. It previews
the daily challenge; there is no Start or Apply action here.

The panel contains Player count, a Details list and Leaderboard, in that order. Escape closes it.
Player count offers Solo, two, three and four players, initially matching the party.
Selecting a count previews its daily setup without changing party membership or run
configuration. All players can use this preview selector.

Details contains the native description, any unscored or XP boost notice, aspects,
trinkets with their descriptions and keyword explanations, ordered books, villain and
modifiers. Aspect and trinket entries are read-only. Native data and localization are
authoritative; modifier and trinket parameters use the game's localization contexts.

Changing player count immediately replaces the old details with Loading. The selector
and Leaderboard are gated until the native deferred refresh completes. Missing daily
data produces a Details unavailable row rather than retaining the old setup. The panel,
dropdown and list remain mounted, and equivalent detail rows retain their identities.
Updates restore focus only within the Details list and cannot take focus from another
panel. Native destruction removes the accessible panel and clears its retained data.

## Controls

- Tab / Shift+Tab: move between Player count, Details and Leaderboard.
- Enter / Space on Player count: open its dropdown; Up / Down browse options and
  Enter selects one. Browsing alone does not change the preview.
- Up / Down in Details: read the text rows.
- Enter / Space on Leaderboard: use the native action to close this panel and open
  the Logbook leaderboard for the selected player count. The Logbook primes its filters
  before its initial request, so non-Solo responses pass the same stale-response guards.
- Escape: use the native close action. Escape closes an open dropdown first.

The handler primes the dropdown and details before mounting, with initial focus on
Player count. It uses native callbacks and buttons, without synthetic desktop input.

## Verification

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
