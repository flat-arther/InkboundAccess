# Mod settings

Alt+R opens the Reset to defaults confirmation for all mod settings. In a reset
confirmation, press Alt+R again to apply the reset, or Alt+X or Escape to cancel.

Press **Ctrl+M** in menus or gameplay to open the accessibility menu. Its list announces the
mod name and installed version. Up and Down browse the following buttons. Enter or Space activates
one. Escape closes the menu or returns from Settings, Help or Audio glossary to its button.

- **Settings** opens Mod Settings on Audio cues.
- **[Help](help.md)** opens the topic reader and tutorials.
- **Audio glossary** lists sounds to preview.
- **Key bindings** closes the menu and opens [input help](help.md) for the original screen, just like Ctrl+H. To rebind keys, use Settings > Controls.
- **Discord** opens [the community invite](https://discord.gg/3wrEKr75xA) in your browser.
- **Visit Patreon** opens [the Patreon page](https://patreon.com/flatarther) in your browser.

Ctrl+M acts on initial key-down and never duplicates the menu.

Discord, Patreon and game verification links announce “Opening in browser” when
they hand the link to the browser. The main menu DLC button announces “Opening in Steam
overlay” when Steam handles the link and “Opening in browser” otherwise.

Audio cues > Cursor has separate Step volume and Hazard volume sliders. Each adjustment
previews that sound. Both default to 100%. Set either to zero to mute it independently.
The hazard sound still plays on dangerous ground when the step is muted.

Audio cues > Chat provides independent Local and Party player-message volumes, including
your own messages. Adjusting a slider previews its paper-and-ink cue; zero mutes it. Reset
settings restores both volumes to 100%. Master mod volume also applies. These volumes are
independent of Announcements > Chat speech/history choices.

Binding and sonar category subtrees are assembled before attachment to avoid repeatedly validating
the entire settings tree for each child control. `script/probes/MeasureModSettings.cs` measures the Settings action
through panel readiness in a muted dev session, with separate unprofiled and instrumented samples;
it does not measure physical keyboard or screen-reader audio latency.
Escape first clears an active search, then cancels an open dropdown or closes the panel and
restores the previous focus. Settings do not dismiss native dialogs or bypass gameplay locks.

The panel contains one unlabeled tree and a Reset settings button. Tab and Shift+Tab move
between them. Categories begin collapsed when entering through Settings. Up/Down browse visible rows;
Right expands or enters a category, Left collapses or goes to its parent, and Enter toggles a
category. Home/End move within the current level; Ctrl+Home/End move to the tree's endpoints.

Tree leaves are real shared widgets. Enter/Space toggle checkboxes or open dropdowns; Enter
commits a dropdown choice and Escape cancels browsing. Sliders consume Left/Right, Page Up/Down
and Home/End before tree navigation. Volumes use 1-percent steps and 10-percent page steps;
distance and interval sliders use 0.1-unit steps and 1-unit page steps. Distances are meters,
intervals seconds. Changes apply and persist immediately. Closing is not cancellation.
Wall tones and each Object sonar category have Off, While moving and Always playback modes.
Enabled loops default to While moving. Hold a movement key, or hold a cursor key while
the camera follows the cursor. Sonar profiles can also inherit the Global category mode.

Fresh installs and resets use 100% master volume and 40% wall tones with a 6.072 m range.
Overall hazard volume starts at 100%. Relative to that level, transitions use 75%, inside
guidance 100%, outside guidance 35% and the inside bed 35%. Hazard range is 15 m
and near pulses are 0.2 s apart. Sonar defaults are described in [Object sonar](sonar.md).

Dropdown choices keep short labels. Each mode's tooltip explains its behavior while browsing
the open dropdown, including hazard guidance, direction formats, sonar profiles and overrides,
event/chat output and Automatic speech selection. Named speech outputs use labels alone.
Setting and category tooltips give only context or consequences. These descriptions follow
the UI > Tooltips preference.

## Categories

- Audio cues: mod master volume, wall tones, hazard audio and Object sonar, including their volume, detection
  range and hazard inclusion/pulse settings. Hazard audio offers Nearest clear point (default), Four-area sweep or Off inside danger, with Four tones also available
  outside danger, an independent inside bed and relative bed, outside guidance and inside guidance volumes.
  The bed rises in pitch with estimated area damage at the listening position, keeping a steady
  volume at its configured level. Areas without direct damage use the base pitch.
  Defaults use outside sizzles, inside nearest-clear-point pulses, the bed and stacked entry/leave sounds.
  Stacked hazard sounds can be disabled to restore combined danger cues; Entry and leave volume
  controls either mode independently. See [Hazard audio](hazard-audio.md).
  Master volume affects mod cues, independently
  of native game volume and speech. Volume adjustments play a short representative cue.
- Object sonar, inside Audio cues: a Profile dropdown selects Global, In the Atheneum, In run or
  Inside combat, followed by only that profile's controls. Volume, loop range and
  fastest/slowest tracking intervals and Tracking response distance precede category settings for
  scanner focus cues, looping,
  automatic tracking on focus (off by default), volume and loop range. Global offers one Loop interval slider
  for all profiles, defaulting to 0.59 seconds. Quest objectives keeps each marked object's
  usual sound and staggers it with its ordinary category.
  Services combines service and environment interactions under one control group.
  Context values can inherit Global preferences;
  Delete on inheritable numeric sliders restores the current default. Switching profiles preserves the root and dropdown focus. Reset settings
  includes all profiles. The loop interval uses 0.01-second steps and tracking intervals use
  0.05-second steps. Both use 0.25-second page steps. Distances
  use 0.5-meter steps and 5-meter page steps. See [Object sonar](sonar.md).
- Navigation includes independent switches for primary and secondary cursor movement.
  Primary glide speeds default to 6 m/s outside combat and 4 m/s in combat. Both secondary speeds default to 1 m/s.
  P and Shift+P toggle them respectively. Each shows either exploration and combat speeds or step size
  and repeat rate. See [movement](movement.md) for defaults. Camera follows cursor is off by default.
  Check it to move the camera and positional audio with the navigation cursor. Shift+C toggles the
  same setting. The choice persists across maps and restarts.
  Binding shape hints is on by default. It adds one line explaining the shape each time
  you start aiming. Turning it off keeps the normal description and the Binding preview and shapes article in Help.
  Binding range lock is off by default. Enabling it keeps manual cursor adjustments within
  the active binding's range. Area-edge cues while aiming ("Past reach", "Outside aura" and their
  sounds) play independently of this setting.
  Use casting point for cursor distance is also on by default. K and automatic cursor readouts
  measure from the current casting point (including the Shardglobe) while aiming; disabling it
  measures from the character. Use cursor for scanner distance is on by default. Scanner distances,
  directions, nearest-first ordering, "here" checks and zone boundary destinations use the cursor.
  Disabling it uses the character instead, independently of the cursor-distance setting.
  Navigation cursor follows scanner is off by default. Enabling it places the navigation cursor
  on each scanner selection, including category/subcategory browsing and quick review, as with Home.
  While aiming, selected units receive the same aim tracking as Home; the character does not move.
  Relative coordinates defaults to Always. The
  cursor, scanner targets, hazard step guidance, movement anchors and location pings read signed
  X, Y coordinates in meters. East and north are positive. For example, 3 meters west and 2
  meters north reads “-3, 2”. Grid aiming only limits coordinates to grid aiming. Off uses
  straight-line distance and compass direction. Shorten directions is on by default and uses
  abbreviations such as N, W and NW in compass readouts. Turn it off for full direction names.
- Announcements > Events has separate checkboxes for including details in the Ctrl+L panel
  and the Events review buffer. Both default to on. Automatic announcements read only the label.
  Each event type and participant has a dropdown with Disabled, Log only and
  Log and speech. Disabled excludes it from the Events review buffer and automatic speech;
  Log only keeps it in the buffer; Log and speech also reads new matching events. Category
  and participant preferences both apply. The Events panel uses the same type labels with separate
  visibility checkboxes; those do not edit these settings and can show retained disabled entries.
  See [Events log](events-log.md) for the catalog and mixed-participant rules.
- Announcements > Chat: Local, Party, Voiced NPC conversation, Unvoiced NPC conversation, Pings
  and System messages each have Disabled, History only and History and speech choices.
  The chat panel has independent session history checkboxes. Disabled hides matching messages and suppresses incoming
  speech; History only keeps them for review; History and speech also announces new messages.
  Voiced NPC conversation defaults to History only; other categories default to History and speech.
  Saved choices take precedence. All are included in Reset settings. See [Chat](chat.md).
- UI: Tooltips, Positions and Quick Nav shortcuts are global toggles. Roles expands to Enabled and per-role switches.
  Tab entry, tree behavior and Interface review-section length appear alongside them without
  further Announcements or Navigation subcategories. Search is
  always manually cleared and uses arrows for results; it has no settings. See [UI settings](mod-settings.md).
- Controls: each gameplay action appends its current primary and secondary bindings to its label.
  It expands to Primary binding and Secondary binding, each with its current chord
  and Change binding, Unbind and Reset to defaults actions. During capture, press the desired chord; Escape cancels. Occupied
  chords are rejected with the conflicting action's name. Fixed global gestures are reserved.
  Change binding and Reset to defaults say "Bound to" the resulting chord, or "Unbound" when
  the default slot is empty; Unbind says "Unbound".
  Changes apply immediately and survive restart. Unknown JSON properties/actions are retained;
  malformed documents are not overwritten. Writes use a temporary file and retain a `.bak`.
- Speech: Automatic or an available Prism output; the dropdown identifies the current output only when Automatic is selected.
  Speak while the game is not focused is enabled by default. Turning it off suppresses new speech
  while the game is unfocused, without replaying it on return. Only the active backend's supported
  controls appear. SAPI and OneCore default to full volume and Microsoft David if available,
  otherwise the current system voice. Speed defaults to 70% for SAPI and 50% for OneCore. Screen readers
  keep their own voice settings. Selection applies immediately; there is no retry or test button.

## Logging level

Open Mod Settings and select **Logging level** at the end of the settings tree. Changes take
effect immediately and persist in the Diagnostics section of `BepInEx/config/inkbound.access.cfg`
under `LoggingLevel`. Reset to defaults restores **Trace** during beta.

| Level | What it adds to the levels above |
| --- | --- |
| Error | Failures and exceptions |
| Warning | Unexpected conditions and recovery warnings |
| Info | Module startup, shutdown, scene and game state changes |
| Debug | UI and focus changes, combat and movement actions, settings changes and slow UI or event processing |
| Trace | Focus recovery, activation decisions, speech delivery metadata, targeting, event filtering and localization fallback |

For a bug report, include the time of the issue and the relevant part of
`BepInEx/logs/InkboundAccess/current.log`. Times are UTC. The file continues across game launches and
module reloads. At 5 MiB it rolls over to `previous-1.log`, keeping three previous files.
Review logs before sharing them. Exceptions can include local paths. Logging excludes key and audio
playback traces. Speech diagnostics record lengths and delivery state without announcement text.
The separate Debug speech history is described in [Debugging](debugging.md).

## Speech detection

Prism 0.18.3 availability polling runs at a one-second base interval with two-sample debounce.
Native availability callbacks only set an atomic flag. Ticker processes changes on the game
thread, refreshes available outputs and selects the preferred backend. Automatic prefers a running
screen reader and falls back to TTS. An explicitly selected output remains preferred; while it is
unavailable, the best available output is used, then the preferred output is restored when detected.
Output errors still trigger immediate reselection/retry.

An unchanged backend retains its live handle and widgets. Changed backend parameters replace only
the affected speech subtree, preserving focus without stealing it from another root. Speech volume,
normalized speed and voice name are saved separately for each backend. Voice indices are resolved
from current enumeration rather than persisted. Unsupported controls are omitted.

## Panel actions and persistence

Audio glossary groups sounds under Navigation, Hazards, Object sonar and UI.
Category and subcategory tooltips explain shared behavior. Sounds in the tree and History
have a tooltip only when it adds information beyond the label and group explanation.
Right expands a category and Left collapses it. Focusing a sound plays it.
Enter or Space replays it. Moving away stops playback. Escape returns to the glossary button.

Tab moves from the tree to History. Shift+Tab returns to the tree. History shows the last
10 distinct mod sounds, newest first, as of the moment you opened the glossary.
Up from the newest sound wraps to the oldest. Down from the oldest wraps to the newest.
Reopen the glossary to refresh the list. Previews and muted cues do not count. History clears on restart or
module reload.

Navigation > Wall tones and Hazards > Hazard tones each have four entries in clockwise
order from the front. History tracks each direction separately. To filter out quiet
fades, a tone enters History at 2% of its original gain after mixing. It can register
again once it drops to 1% or stops. This affects only History.

Both clear-ground pointers play front, right, back, then left. The inside danger thrum
plays in both ears together.
Previews stop when the game loses focus and leave live cue volumes and sonar emitters unchanged.
`SoundPreview` plays these and the [tutorial](tutorials.md) previews.

Category rows have short descriptions of the settings they contain. Object sonar remains a
subtree under Audio cues, while UI settings remain flat apart from Roles.

Every category and subcategory ends with **Reset to defaults**. Confirm to restore the
settings in that branch, including its subcategories. Escape cancels. Focus returns to the
same button. For example, Announcements restores Events and Chat together. Resetting Chat
under Announcements leaves chat audio volumes alone.

Object sonar resets the selected profile. Its subcategories reset only that object type in
the selected profile. Audio cues resets all sonar profiles and the other audio settings.
In Controls, resetting an action restores both bindings. The reset inside a single slot
still restores only that slot immediately.

Reset settings opens a confirmation with explanation text and Reset to defaults as the default action. It restores exposed preferences
and speech preferences, preserving keyboard bindings, diagnostics and unrelated configuration.
The dialog title is Reset mod settings, with a separate explanation that controls are kept and
can be reset from Controls. The final Controls row, Reset to defaults, confirms before restoring
both binding slots for every known action. Individual slots also have default-restoration buttons.
After confirming, Reset settings says "Mod settings reset to defaults" and the Controls reset says
"Keyboard bindings reset to defaults" before focus returns to the reset button.
Close preserves changes. Simple settings omit redundant tooltips; shared explanations live on
their category rather than being repeated on each switch.

Preferences remain in `BepInEx/config/inkbound.access.cfg`; gameplay bindings remain in
`BepInEx/config/InkboundAccess/InputBindings.json`. Current-format values take precedence over defaults. Only the current two-slot binding format
(`Binding1` and `Binding2`) is supported; obsolete flat chords and renamed action aliases are ignored.
Settings widgets read the feature-owned config entries directly; there is no parallel preferences
store. The mounted root, tree, unaffected widgets and category expansion state survive updates.

## Verification

Run `script/invoke-http.ps1 -Command eval -Source script/probes/VerifyModSettings.cs` in a hidden,
muted dev session. It checks panel/navigation/focus behavior, reset cancellation, glossary closure,
native SAPI parameter round trips, automatic NVDA selection, unchanged-backend retention and
binding persistence, then restores changed preferences/bindings. The probe expects NVDA and SAPI
to be available. It does not start or stop the user's screen reader.

`script/test-mod-settings.ps1` checks settings gates, Civ-style navigation, sentence-preserving
review sections, current dual-binding persistence and dynamic shortcut dispatch without Unity. The fixture runs on .NET 10 so native fixed-point helpers can use their Span-based
implementation; native audio remains muted.

## UI settings

The Mod Settings panel’s UI category ports the applicable announcement and navigation preferences
from the Civ accessibility template. All controls use the existing shared widget system and take
effect immediately, including in already-mounted interfaces. All settings appear directly under UI;
there are no separate Announcements or Navigation subcategories. Only Roles expands to further
controls. Native game tutorials are unchanged.

### Announcements

Tooltips, Positions and **Quick Nav shortcuts** are global checkboxes.
Quick Nav shortcuts are spoken after the value by default. Turning off shortcut speech
keeps the keys active and listed in Ctrl+H.
Only Roles expands to an Enabled checkbox followed
by one checkbox per control role: buttons, checkboxes, dropdowns, sliders, editable/read-only text,
trees/items, lists, menus/submenus, panels/dialogs, tabs/pages, grids, tables/cells and plain text.
All gates default on. Each role's switch controls whether that role name is announced. Labels, values and
state remain readable. Screen/widget-specific speech defaults still decide which metadata is
meaningful; preferences provide additional filtering. Review buffers retain the full content.

### Navigation

Shared navigation follows the Civ widget model. Tab/Shift+Tab move between panel controls;
lists, trees, grids and tables remain single Tab stops with their own arrow navigation.
Horizontal lists use Left/Right and let Up/Down reach their parent. Lists restore their remembered
selection on re-entry; panels and tab pages enter at the first/last control in the travel direction.
Tab strips use Left/Right, Tab enters the page, and Shift+Tab at the page start returns to its tab.

Dialogs traverse content followed by every visible action button with Tab/Shift+Tab or Up/Down.
Hidden buttons are skipped; disabled buttons remain readable. The action row does not wrap:
crossing its edge continues through the dialog. Left/Right move within the row, while Home/End
reach the first content control/last action. Transparent layout rows enter at the corresponding
first/last button and keep their shared announcement defaults.

- Focus tabs on first entry: off by default. A newly opened tabbed UI starts in its prepared page.
  Enabling it starts on the tab strip. Direct links still land on their requested control.
- Home and End stay at current tree level: on by default. Turning it off spans the visible tree.
  Ctrl+Home/End always span the visible tree, except when a focused value control consumes Home/End.
- Simplify tree navigation: off by default. When enabled, Right expands and enters in one step;
  Left returns to a parent and collapses it. Enter follows the same expansion behavior.
- Announce expanded tree child counts: on by default.
- Review section length: 120 characters by default, adjustable from 20 to 1000. The Interface
  review buffer and read-only text fields such as Help group complete sentences up to that target,
  preserving authored paragraphs. A single longer sentence remains whole.

[Typeahead search](typeahead.md) ports the template's complete widget search pipeline for lists,
trees, grids and data tables. It has fixed behavior with no settings or timeout. Arrows browse
matches, Backspace edits the query and Escape clears it before normal close/cancel handling.
Matching includes the reference's word-prefix abbreviations, accent folding, focus-relative ranking
and widget-specific candidate rules. See the topic for controls, ordering and scope lifecycle.
