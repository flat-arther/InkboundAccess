# Daily Challenge Details

Focused item details use [custom review buffers](item-buffers.md) with the existing
Alt controls. Artwork is included there; set breakdowns stay out of tooltips.

Interact with **Daily Challenge Details** in the hub to open this panel. It previews
the daily challenge; there is no Start or Apply action here.

The panel contains Player count, a Details list, Leaderboard and Close, in that order.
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

- Tab / Shift+Tab: move between Player count, Details, Leaderboard and Close.
- Enter / Space on Player count: open its dropdown; Up / Down browse options and
  Enter selects one. Browsing alone does not change the preview.
- Up / Down in Details: read the text rows.
- Enter / Space on Leaderboard: use the native action to close this panel and open
  the Logbook leaderboard for the selected player count.
- Close or Escape: use the native close action. Escape closes an open dropdown first.

The handler primes the dropdown and details before mounting, with initial focus on
Player count. It uses native callbacks and buttons, without synthetic desktop input.

## Verification

Direct build/install, declared Harmony target and parameter checks, localization checks,
installed production loading/focus/lifecycle checks and shared UI focus checks are run
without launching the game. Actual hub opening, daily variants, speech and the native
leaderboard transition still require live verification.
