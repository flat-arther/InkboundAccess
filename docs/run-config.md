# Run configuration

Interact with **Inkwell Dive Rank** in the Atheneum to open the native Run Details
screen. Scanner placement and travel use the existing controls; Enter interacts
once the character is in range. This screen configures the party's next run, rather
than starting it.

The accessible UI is one panel containing Rank and Challenge dropdowns, one shared
read-only Details list, then Close. There are no tabs. The Challenge dropdown follows
native challenge availability; both dropdowns are hidden for non-leaders. The panel
is prepared before mounting. Initial focus lands on the dropdown for the applied
configuration, or directly in Details when no dropdown is visible.

Ranked options follow the native order and include its easier mode. Challenge options follow the native catalogue;
unavailable entries remain readable with Enabled predicates preventing selection.
Their tooltips contain required rank, modifier descriptions, native currency reward
and reward-claimed status. Rank options also expose modifier descriptions in tooltips.

The Details list shows the applied party configuration: current rank/challenge,
highest available rank, and individual modifier descriptions. Applied challenges
also include their rank/reward information. Browsing a dropdown option
does not change the party configuration or preview it in Details. Selecting an option
invokes the native rank/challenge handler; the native party response updates Details.
There is no Apply or Start button.

Submitting a changed option immediately replaces the Details list's contents with
one Loading text row. The panel, dropdowns and list container remain mounted.
Further submissions are blocked while awaiting the native transaction and party data.
Confirmed data repopulates the list; immediate native rejection/no-op or a failed
party refresh restores the last authoritative details. Closing/destruction invalidates
pending response callbacks. Browsing options alone does not show Loading.

The current selection is one labelled row using the native rank/challenge name
(including Casual Rank and No Rank). Highest available rank is another labelled
row using its native name. Standalone emblem symbols and rank numerals are omitted;
they otherwise produce misleading rows such as `-` or `0` without context.

| Control | Action |
| --- | --- |
| Tab / Shift+Tab | Move between visible dropdowns, Details and Close |
| Enter / Space on dropdown | Open its options |
| Up/Down in options or Details | Browse rows |
| Enter on an option | Select an eligible rank or challenge |
| Enter / Space on Close | Close through the native button |
| Escape | Close an open dropdown first; otherwise close the panel |

Selection and Close use initial key-down without repeats; navigation retains repeats.
Native party leadership, hub eligibility, transaction locks and challenge unlocks
are rechecked before selection. Browsing either dropdown leaves the applied party
configuration unchanged; selecting a normal rank clears an applied challenge, while
selecting a challenge applies that preset's rank and rules.

`RunConfigScreen` observes native prepared data and uses its callbacks without retaining
pooled Components. Ticker refreshes changed text/state in place. Dropdown option rows
are retained unless their IDs/order change; Details rows retain stable keys, with
CaptureFocus/RestoreFocus only for structural changes. Updates never restore unchanged
focus every frame or move focus out of another root. Native destruction removes the UI.

Verification so far covers compilation/direct installation, declared Harmony targets
and injected parameters, localization, and shared focus restoration. Actual hub opening,
online selection responses, leadership changes, locked challenges and audible navigation
still require live testing.

`scripts/test-run-config.ps1` exercises the installed production loading transition,
stale-row removal, retained panel/list containers, focus preservation under a modal,
completion refresh and shutdown invalidation without launching the game.
