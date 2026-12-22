# Party HUD

Press **Alt+P** anywhere in Game View to enter the Party tree at the last focused
row, or the first available row on first entry. Escape returns to the view.

See [Player visibility](player-visibility.md) for the native distinction between
nearby Atheneum players, loaded party members and roster-only identities, including aspects.

Focused item details use [custom review buffers](buffers.md) through the
existing Alt review controls. Artwork is included there; F2 retains its stats action.

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

`Screens/PartyHud.cs` adds a Party tree immediately after Equipment in Game View. It combines
the native party panel's current information with teammate build inspection. Run details appears
first, followed by the local player and other members alphabetically, then Invite players and Cancel
matchmaking when their native controls are visible. The combined tree needs no separate Party
Details button. Native run-results Party Details remains a separate end-run view.

Each member's label contains their character name and applicable You, Party leader, Dead,
Taking turn or Turn ended indicators. Dead is distinct from the native turn-ended marker,
which also covers dead players. Turn indicators appear during the player's combat phase.
The tooltip starts with aspect, level and rank together (`Mosscloak`, `Level 14`,
`Rank 10`), then one combined Kwillings/Glyphs entry (`75 Kwillings`, `2 Glyphs`),
one combined HP and shield entry, Will (`4 of 4 Will`) and combat
movement, followed by active effects. Components within an entry use newlines.
Your HP uses current/max numbers. Every other player's HP reads a whole percentage, such
as `55% HP left`, in the Party tree, scanner/cursor inspection, buffers and previews.
The native Party panel uses visual bars without numeric HP/shield labels; native Party
Details does not add a numeric current-health readout. Shield readouts retain their existing format.
Effects use Player-buffer count-first formatting (`3 Heat`) and descriptions.
Missing world characters expose their
name and an unavailable-information tooltip rather than retained run stats.

Your own entry expands into [Tracked quests](objectives.md), then Vestige sets. Tracked quests
contains individual quest leaves. Run details is the first shared top-level branch, before members
and invitation controls, with one read-only row per entry in the
[Run details buffer](buffers.md), in the same order and with the same complete readout. Both
views use the same live data, including location/room, encounters, difficulty/challenge information,
modifiers and keys when applicable. Personal Kwillings/Glyphs belong to the Player buffer
and member summaries. Modifiers shared between challenge rules and active stage
modifiers appear once per native helper GUID in both views. During a run, Run details
also includes Shared lives remaining,
read live from the same native pool as the review buffer, including zero. It keeps
the stable `lives` row as the value changes. Rows refresh in place and retain focus as values
change. Use the existing Right/Left and Up/Down Party controls to expand and browse the category.
Vestige sets contains one leaf for every set with a positive
total count, including sets below their first bonus threshold and sets contributed entirely by
extraction. Each set leaf has a dedicated buffer with the same breakdown as equipment buffers:
current total count followed by every bonus threshold, its description and whether it is earned.
These read-only leaves refresh from current player stats and retain focus as counts change;
sets whose total reaches zero are removed. Right/Left expand or collapse the branches, and
Up/Down browse the leaves, using the existing Party controls.
Other members expand into this build structure:

1. `Aspect: name`, with aspect description followed by a Passive heading/name and description.
2. `Trinket: name`, with description and the native referenced counter where applicable.
3. Bindings: five slot rows, expandable into augments. Tooltips include adjusted Will cost,
   cooldowns, effect description and ascension; augments include rarity and effect descriptions.
4. Consumables: two slots, with rarity and formatted descriptions.
5. Vestiges: seven slots, with rarity, combined primary/dynamic attributes and descriptions.
6. Vestige sets: contributed sets, including counts and earned/unearned thresholds.

Build inspection is read-only. Labels and tooltips resolve the current member, equipment slot,
binding, augment or set on every read. Only roster/build structure is reconciled periodically;
widgets retain stable member/slot/data identities, not stat/effect snapshots or pooled Components.
Vanished members and removed augments/sets are removed, with focus restored by widget identity.

| Control | Action |
| --- | --- |
| Tab / Shift+Tab | Move between gameplay, Equipment, Party and Menu |
| Up / Down | Browse visible Party rows |
| Right / Left | Expand/enter a build branch or collapse/return to its parent |
| Enter on another member or any of their build rows | Open that member's native actions as a list; input bubbles from build rows |
| Enter on one of your tracked quests | Open that quest in Logbook |
| Enter on Invite players / Cancel matchmaking | Activate the corresponding native panel button |
| Escape in Party | Return to gameplay |
| Up / Down in the actions list | Browse player actions directly; no Tab/Shift+Tab step |
| Enter / Space in the actions list | Activate the selected native action |
| Escape in the actions list | Close through the native handler |

The member actions menu mounts a List widget as its root, with action buttons as direct children.
It uses Up/Down navigation without an enclosing panel or Tab/Shift+Tab navigation.
The member actions list mirrors the native menu: Kick (subject to current party leadership)
and Report; Escape closes the list. Native Block/Unblock is available only for openings from chat. Targets are
rechecked before activation; a departed party member closes the actions menu. Opening a menu
does not submit any social action.
Invite/Kick follows current membership: Invite needs the Atheneum, Kick needs party leadership.
Party changes update the native label and availability in place, and a changed label is announced
while focused. The native handler chooses Invite or Kick from membership when pressed, so the
button only accepts a press while its shown action matches current membership.

Invite players opens the native invitation/matchmaking screen through its panel button.
The accessible window has a Parties/Friends tab strip. Both pages are prepared before
mounting, and the initial announcement lands on the native selected tab (normally Parties).
Parties contains the native restriction message when applicable, Run types and Party sizes
checkbox lists and Search. Friends contains one friend list and Refresh. Escape closes either page.
Loading and empty states appear inside the friend list. Native labels and eligibility remain
authoritative; unavailable friends remain readable with an Enabled predicate preventing activation.
Friend rows include online state and, when available, whether they are playing Inkbound in
the Atheneum or in a run. Enter/Space invites an eligible friend through the native button.
Actions resolve the current native entry by player ID before submitting.

Friends retain native ordering and stable player IDs. Refreshes reconcile only changed rows,
preserve the selected friend silently with CaptureFocus/RestoreFocus when rows are added,
removed or reordered, and never move focus
out of another root or control. Unchanged frames and text/state-only updates leave focus
untouched so queued focus speech can complete. Local party membership changes request fresh native friend
activity and immediately prevent invitations to current members or from a full party.
The root remains mounted through refreshes and is detached only for actual native closure
or destruction. Escape returns to the previous gameplay focus, including the originating
Invite players row. Sending an invitation keeps the native invitation window open; starting
matchmaking closes it. Incoming invites and join errors continue through SimpleDialogScreen;
native chat handles invitation responses, without a second set of announcements.

| Control in the invitation screen | Action |
| --- | --- |
| Left / Right on the tab strip | Select Parties / Friends |
| Ctrl+Tab / Ctrl+Shift+Tab | Switch pages from anywhere in the window |
| Ctrl+1 / Ctrl+2 | Select Parties or Friends directly in the invite window |
| Tab / Shift+Tab | Move between the tab strip and page controls; Parties groups Run types and Party sizes separately, Friends groups its friend list |
| Up / Down | Browse the current checkbox or friend list |
| Enter / Space | Activate a button, toggle a checkbox, or invite an eligible friend |
| Escape | Close through the native handler |

`PartyMenus` owns both popup adapters. Native submits preserve native permission checks,
callbacks and sounds. Shared input dispatch owns initial-press silencing; background updates
do not speak or interrupt. Lifecycle work runs through Ticker and leaves startup order intact.

## Verification

`script/test-party.ps1` checks declared Harmony targets, injected parameters, localization
and the directly installed DLL without launching the game. It does not verify runtime focus,
native menu transitions, multiplayer refresh or actual invitations/matchmaking. See the devlog
for the verification performed in this change.
