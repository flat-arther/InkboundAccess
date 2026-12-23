# Tracked quests and quest markers

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

Your entry in Party expands into **Tracked quests**, labelled with the tracked count and native
limit like the Logbook list (`Tracked quests, 2 of 5`), then one leaf per tracked quest in native
HUD order. Other members retain their build branches. No separate Objectives list or Game View
focus stop is added.

Quest labels read the native quest name, the current objective (or turn-in/pre-objective text),
then its current/required progress when permitted, e.g. `The Menagerie, Defeat every Villain once
more, 2 of 3`. Quests whose display-name rules hide the name read only the objective, once.
A status replaces the count only when it adds information: Blocked, Complete (including a
finished count, as the native HUD shows), Ready to turn in or Not started. An objective simply
under way has no status. There is no tooltip. Composite objectives use native aggregate progress and party-scaled
requirements; other objectives select the current unfinished subobjective. Hidden objectives
and suppressed counts remain hidden. Previous and future steps are not added to this branch.
Pending native quest item-selection rewards follow quest entries as reward reminders. With no
entries the branch contains No tracked quests. Existing quest notifications remain in Events;
refreshing the branch adds no automatic speech.

| Control | Action |
| --- | --- |
| Right / Left on your Party entry and Tracked quests | Expand/enter or collapse/return |
| Up / Down | Browse quest rows |
| Enter on a quest or reward reminder | Open the corresponding quest in Logbook |
| O in gameplay (`ReadTrackedQuests`) | Speak the [tutorial objective](tutorials.md) during the guided prologue, then tracked quest names, statuses/progress and pending reward reminders without moving focus |

O is a remappable game action in InputBindings.json. It acts only on the initial press, not
held repeats. Shared dispatch handles initial-press silencing; readouts do not request interruption.
The action and Party tooltips query native tracked IDs and collect current quest information
on every read. Widgets retain stable quest/reward identities, not progress snapshots. Structural
refresh follows native Party data updates and restores focus by widget identity.

Enter opens the native Logbook direct link; it does not toggle tracking, accept/turn in a quest
or claim a reward. Those actions remain in their existing native screens and conversations.
The Quests page and the requested quest's ancestor branches are prepared before mounting.
The quest's focus key is passed to `UIManager.Add`, so initial focus lands on the quest
itself rather than the tab strip. If the quest is no longer available, normal tab entry applies.

## Sonar for quest destinations

Ctrl+M > Settings > Audio cues > Object sonar includes **Quest objectives**, matching the existing quest and
available-dialogue marker filter below. It uses the object's ordinary sound and category loop interval rather than a new
quest cue. It loops by default in the Atheneum, all categories except Allies and Characters loop by default in a run, and no
categories loop by default inside combat. Generic Interaction available prompts are excluded.
Each marked object sounds once per cycle; marker clearing restores its ordinary sonar category.
Loops default to 25 m. Loop range does not restrict scanner tracking or focus cues.
See [Object sonar](sonar.md) for overrides and migration of existing preferences.

## World markers

Scanner browsing and navigation-cursor object readouts place the current marker directly after
the object's label, before ordinary spatial or combat information. Shared descriptions also
include the associated quest's visible name when supplied. Marker text distinguishes:

- Quest ready to turn in.
- Quest available.
- Quest objective interaction.
- Special dialogue available.
- Dialogue available.
- Interaction available (the native state's generic interaction prompt).

The first applicable marker wins in that order, matching the native overhead quest/dialogue
display. These are per-player native quest/dialogue event facts, not inferred targets.
Hidden interaction indicators are excluded. Native summon-point and decoration redirects are
preserved. Only marker-bearing decorations are added to scanner collection; they remain navigation
destinations, with interaction still owned by the native nearby-interaction system.

**Quest interactions** follows Environment in scanner category order. It contains acceptance,
turn-in, objective and dialogue destinations. Generic interaction prompts are announced with their
objects but do not enter this quest filter. The same entity may remain in its ordinary category;
it is not duplicated within Everything. Empty quest filters are skipped like other ordinary
categories. Aiming's Valid targets category follows Quest interactions.

| Control | Action |
| --- | --- |
| Ctrl+Page Down / Ctrl+Page Up | Cycle scanner categories, including Quest interactions |
| Page Down / Page Up | Browse matching objects |
| R | Repeat the selected object and current marker |
| Home or / | Place the cursor at the selected marker destination |
| K | Repeat cursor position/object, including its current marker |
| Scanner browsing / object-review buffers | Review the object's description and associated quest name |

Existing Backspace travel, Enter interaction and sonar controls apply. Marker state follows native
`EventUpdateQuestAndDialogueVisibility` production, including clears, before visual presentation.
Scanner collection and cursor readouts use copied marker kinds and localization keys rather than
re-evaluating every quest. A synchronous producer scope preserves the source name for redirected
or summoned destinations; no pooled event or Components reference survives the callback.
World entry/exit and local-player changes retire obsolete markers, and collection discards
despawned destinations. Scanner selection resets preserve events already received for the same
world. Localization keys resolve in the current language when read. No background marker speech
or desktop input is introduced. Quest destinations without a native marker are not manufactured. The separate native
unlock-availability icon is outside this quest/dialogue adapter.

## Verification

`dotnet run --project tests/Scanner/ScannerChecks.csproj --no-restore` checks category navigation,
localization, all 64 marker-priority combinations, progress capping, completion blockers, hidden
objective/count handling and existing scanner/navigation helpers. `script/test-party.ps1` audits
party Harmony targets, quest localization and the installed DLL. Runtime focus, quest transitions,
redirected marker navigation and O speech require in-game verification; see the devlog for actual work.

`script/probes/VerifyQuestMarkerEvents.cs` checks initial marker parity against native refreshes,
copied pooled-event lifetime, clears, redirected destinations, despawn removal, foreign-player
isolation and world-context invalidation in a loaded world. Synthetic events are not queued and
the original marker projection is restored. See [performance](performance.md) for measurements.
