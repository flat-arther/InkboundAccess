# Keyboard input and remapping

NodeUI defines named widget actions. Inkbound maps them to Unity keys in
`src/UI/Keyboard/WidgetBindings.cs`. Multiple chords can invoke the same action.
The adapter owns key phases, repeat handling, shortcut help and capture. It checks
global gestures and active search first, then routes from focus through ancestors
and finally to manager bindings. Edit boxes receive committed text separately.
Keep game action remapping in ModInput. The upstream NodeUI repository documents
the suggested per-widget profile in `docs/actions.md` outside the source pin.

Inside a tab control, Ctrl+1 through Ctrl+9 select the first nine tabs and Ctrl+0
selects the tenth. Use the number row. Hidden and disabled tabs keep their positions
and cannot be selected. Direct selection follows Ctrl+Tab focus behavior. From the
strip it stays on the strip, and from a page it enters the destination's remembered
control. Ctrl+Tab and Ctrl+Shift+Tab continue to cycle through available tabs.

Press either Ctrl key anywhere in the game to stop current speech. Holding Ctrl
leaves new announcements audible. This shortcut is fixed and works alongside Ctrl combinations.

Global review shortcuts: Alt+1 selects Player, Alt+2 Scanner, Alt+3 Navigation cursor,
and Alt+4–9 the first six other active buffers. Alt+0 selects Run details, Alt+Minus Chat,
and Alt+Equals Events. Missing sources announce which buffer is inactive. These fixed
gestures also work in dialogs and text fields; see [Review buffers](buffers.md).

In combat, Space (`BindingReadPreview`) outside aiming first gives the distance and direction from the
character to the nearest reachable clear ground (the point the inside hazard pointer uses), then a
short list of the hazards covering the character, with their damage, followed by the names of
friendly auras covering it. Shift+Space
(`BindingReadDetailedPreview`) outside aiming first gives the nearest reachable point covered by
one fewer hazard ("Down to 2 hazards", or "Clear ground" when only one covers the character),
counting each layer of a banded circle. It then gives the full breakdown: source, shape, dimensions, compass bearing for directional shapes,
damage/effect and affected names, followed by beneficial effects. Either says "No clear ground in
reach" or "No spot with fewer hazards in reach" when no point is reachable within 15 meters and the
turn's movement, and adds "Out of reach after committing movement" when the point is reachable now
but not after a binding or pickup commits movement here. With nothing covering the position, the list says "No
active zones". Z (`CursorReadZones`) and Shift+Z (`CursorReadZonesDetailed`) give the same readouts
for the inspection cursor, in combat whether or not you are aiming: distance and direction are measured from the
cursor, but only to points your character can reach this turn, and the commit warning is judged
from the character's position. Outside combat, Space and Shift+Space read the zone (room or
passage) at the character and Z and Shift+Z the zone at the cursor, or "No zone". While aiming, Space repeats the short binding preview and Shift+Space the detailed binding
preview, including predicted remaining HP and shields. Ctrl+Space retains End turn/Resume turn. Rebinding Space's action changes both readout uses;
menus retain their own Space activation. See [Movement](movement.md).

## Dialog shortcuts

Alt shortcuts apply throughout the active dialog, including while reading text or editing
a field. Buttons activate once per press. Static text, titles and timers have no shortcuts.
Enter and Escape keep their dialog-specific behavior. Ctrl+H lists available shortcuts.

- Resume run uses Alt+R for Resume and Alt+A for Abandon.
- Character creation uses Alt+N for the name field and Alt+P for Play.
- Generic game prompts use Alt+A for Accept or Abandon, Alt+X for Cancel,
  Alt+Y for Yes, Alt+N for No and Alt+S for Submit. The native option ID determines
  the key on each opening. Unmapped actions remain accessible by normal navigation.

## Text fields

Shift+F2 reads the current focus path from the root to the focused control, using the usual
focus announcements. Shift+F3 sends the focused control's label, value and description to
Party chat. Shift+F4 sends the current review buffer entry to Party chat. These fixed global
shortcuts also work inside menus and text fields; sharing leaves focus and the chat draft intact.

| Control | Action |
| --- | --- |
| Left / Right, Ctrl+Left / Right | Move by character or word, including across tabs and line breaks |
| Up / Down, Ctrl+Up / Down | Move by line or, in multiline fields, by paragraph |
| Home / End, Ctrl+Home / End | Move to either end of the line or of the full text |
| Shift with navigation, Ctrl+A | Extend a selection or select all |
| Ctrl+C | Copy the selection, including in read-only text |
| Ctrl+X or Shift+Delete | Cut the selection in an editable field |
| Ctrl+V or Shift+Insert | Paste at the caret or replace the selection in an editable field |
| Backspace / Delete, Ctrl+Backspace / Delete | Delete a character, a word or the current selection |
| Ctrl+Z, Ctrl+Y | Undo or redo an edit |
| Shift+Enter | Insert a newline while editing a writable multiline field |
| Tab / Shift+Tab | Move to the next or previous control |

The read-only Help reader groups complete sentences using the [review section length](mod-settings.md).
Selections and copied text preserve the article's authored line breaks. Editable fields use
authored lines. Single-line fields remove line breaks from pasted text. Pasting only line
breaks preserves the selection. Up/Down stay editing commands while the field is active.
Setup naming, display-name changes, redemption, chat, feedback and appearance hex editors
read their character limits from their corresponding native input field. Zero means unlimited.
The limit applies to typing, Shift+Enter and paste, including when replacing a selection.
Feedback also accepts plain Enter for a newline. Single-line chat keeps Enter for sending.
Fields can opt into suggestions. While suggestions are open, Up and Down browse matches,
Tab accepts the current match and Escape dismisses the suggestions. Fields that explicitly
enable indentation use Tab to insert indentation when no suggestions are open.

## Dropdowns and collection selection

Enter, Space or Alt+Down opens a dropdown. Printable characters do nothing while it is
closed. Once open, type to search and use Up and Down to browse. Enter confirms the
choice. Space also confirms in a single-choice dropdown. Escape clears an active search
first, then cancels. Alt+Up closes the dropdown. In a panel, Tab or Shift+Tab closes
the dropdown and moves to the next or previous control.

Collections can opt into multiple selection. Space toggles an option in a multiple-choice
dropdown and Enter confirms the pending choices. Ctrl+Space toggles a row, Ctrl+A
selects eligible rows and Shift+Up or Shift+Down extends a range in extended mode.
In ordinary collections, Space keeps a focused control's own action when present.
Existing game settings remain single-choice.

## Gameplay and menus

During the prologue's first fight, End turn is blocked on the first turn until a binding is
used. Selecting or aiming one doesn't count. Nothing else is blocked. See [Tutorials](tutorials.md).

Objectives are added to Events and spoken according to the Progression/Self output settings.
Each starts with "Tutorial objective". O (`ReadTrackedQuests`) repeats the current one.

Ctrl+M opens the [accessibility menu](mod-settings.md) with Settings, Help, Audio glossary,
Key bindings and Discord. Key bindings and Ctrl+H both list commands available on the original screen. Shift+F1 reads
the focused control’s bindings. All three shortcuts are fixed. See [Help and input bindings](help.md).

In Settings, Tab and Shift+Tab move between the tree and Reset settings. Escape clears an active
search before cancelling the current dropdown or closing the panel. The Controls branch supports immediate rebinding, unbinding and
restoring defaults for both binding slots of gameplay actions. Press the new chord during capture;
Escape cancels. The last row in Controls resets both slots of all known actions after confirmation.

[Typeahead search](typeahead.md) works in lists, trees, grids and tables. Type letters or non-ASCII
characters to begin; arrows browse matches, Backspace edits the query and Escape clears it before
ordinary cancel/close handling. Queries have no timeout. Repeated single ASCII letters cycle matches.

In gameplay, R reads remaining/max movement, E reads current/max Will, G reads
Kwillings and Glyphs, H reads health and shield, and Y reads active buff/debuff names
with counts (for example `3 Heat`). Shift+Y (`ReadEffectsDetailed`) includes their
descriptions and native progress/helper text. These initial-press actions are
`ReadMovement`, `ReadWill`, `ReadCurrencies`, `ReadHealth` and `ReadEffects`.
Shift+R (`ReadMovementAnchor`) reads distance and direction to the saved combat movement
anchor. Alt+R (`ReturnMovementAnchor`) uses the native return action during your
active turn, preserving movement and modal locks. Outside active combat Shift+R/Alt+R
report that no anchor is available. R reports unlimited movement outside combat.
Scanner item review uses M/Shift+M; the old R scanner-repeat action is removed.
All of these gameplay actions use the existing GameActions remapping mechanism.

End or apostrophe (`'`) reads the scanner selection's distance and direction
(`ScannerTargetPosition`). Shift+End or Shift+apostrophe uses the other distance origin
(`ScannerAlternateTargetPosition`): character when scanner distances use the cursor,
cursor when they use the character. Both binding slots are remappable. See [Scanner](scanner.md).

F8 opens or closes the online [Feedback form](feedback.md). The editor uses Enter
for newlines and Tab/Shift+Tab to reach replay, Submit and Cancel; Escape cancels.
F8 follows the native default and is a fixed global mod gesture, outside GameActions.

Actions execute on key-down, including screen open/close shortcuts, Enter/Space activation,
Escape/cancel, text editing/commit, cinematic skipping and gameplay confirmation. Single actions
consume held repeats without running again, including when the initial press opens a different
screen or exposes another control. Remapping preserves this behavior. Navigation, text editing
keys such as Backspace, and continuous movement retain repeat/hold behavior. Key-up is retained
for movement and cursor holds so releasing a key stops them; explicit release bindings remain
supported when an action requires them.

F3 opens [Emotes](emotes.md) (`OpenEmotes`); the configured chord or Escape closes its direct
list. Up/Down browses and Enter/Space plays an equipped emote. Manage equipped emotes opens
[Cosmetics](cosmetics.md) at the Emotes category. Object sonar is configured through Ctrl+M > Settings.
Game View's Tab order is gameplay, Equipment, Party, then the [Menu list](hud-menu.md), which
includes Chat, Events and an always-present End turn button/status as its last row.

F4 opens the [cosmetic store](store.md) (`OpenStore`); its configured chord or Escape closes it.
The panel has a catalogue tree and type/aspect/ownership filters. Focus previews visually;
Enter on an available item opens purchase confirmation. Object sonar is configured through Ctrl+M > Settings.

F2 opens [Player Stats](player-stats.md) from gameplay or equipment focus
(`OpenPlayerStats`). The configured chord or Escape closes it. Up/Down browse its
stat tree and Right/Left expand or collapse categories.

Focused bindings, ascensions, augments, vestiges, consumables and trinkets use
[custom item buffers](buffers.md) through the existing Alt review controls.
They replace Interface for that item. F2 does not read artwork.

F1 opens the [Logbook](logbook.md) from gameplay or equipment focus (`OpenLogbook`). F1/Escape closes
it. Its tabs use Ctrl+Tab / Ctrl+Shift+Tab; tree quest rows toggle tracking on Enter, and claimable
reward rows claim on Enter/Space. Tables and trees contain all entries, with focus selecting native
visual pages. See the topic for filters, editing and detailed navigation.
Collection exposes four filters and the item tree directly; the former Search edit box has been removed.
Count-only daily quests are leaves with comma-separated progress in their labels. Other quest children
are objectives only; rewards are read in the quest tooltip. The leaderboard tab is skipped offline.

Ctrl+L globally opens/closes the [Events log](events-log.md) panel. Escape closes it and restores
previous focus. Inside it, Up/Down and Home/End/Page keys review each list, Tab/Shift+Tab move
between events and filters, and Space/Enter open delivery dropdowns. Enter selects Disabled,
Log only or Log and speech; Escape first clears a search or cancels browsing before closing the
panel. This is a fixed manager gesture.

The mod owns keyboard input: all keys are blocked from the game's native bindings.
Keyboard actions and text entry are handled by the mod; no changes to the game's key bindings are needed.
Held-key repeat deadlines start after the key handler returns. Slow synchronous actions
therefore do not immediately repeat before queued release events can be processed.

Escape cancels aim in the gameplay widget (`WorldCancel`); otherwise it bubbles to the Game View
panel and opens [Pause](pause-menu.md), including from equipment children. In Pause, Up/Down
navigate Resume and the five native actions; Tab moves to network info, then build/version.
Enter/Space activate buttons and Escape closes the screen. The code-redemption dialog supports
typing/paste, Enter to redeem, Tab between controls and Escape to close while editing.

[Review buffers](buffers.md) use global Alt+Left/Right to cycle buffers, Alt+Up/Down to review
entries, and Alt+Home/End for the first/last entry. They work through trapped dialogs without
moving focus. Sources are Interface, Player, Scanner, Navigation cursor,
individual hazards/auras and Run details. Movement appears only in Player, remaining before total.

Speech readouts always queue without requesting interruption. Shared input dispatch silences the screen
reader once when an initial key-down matches an enabled, available bound action. Explicitly
release-bound actions also silence on their initial key-down, before any later action readouts.
Repeats, key-up events, unbound keys and background updates never silence speech. A key event passing
through multiple scopes still silences only once.

Game action keys can be remapped in `<game>\BepInEx\config\InkboundAccess\InputBindings.json`:
`{"GameActions": {"ActionId": {"Key": "F1", "Shift": true}, "OtherAction": false}}`. `false` unbinds that
legacy slot. Key names are Input System `Key` values.

The two-slot format is `{"GameActions":{"ActionId":{"Binding1":{"Key":"F1"},"Binding2":{"Key":"F2"}}}}`.
Either slot can be `false` to unbind it; omitting a slot keeps its default. Legacy single-chord entries
remain the primary binding. Mod Settings calls the slots Primary binding and Secondary binding
and includes both current chords in each action's label. Symbol keys use localized words such as
Backslash and Left bracket in shortcut readouts; numpad keys retain their Numpad prefix.
Mod Settings edits apply immediately, including shortcuts copied to other UI scopes;
manual file edits still require reload/restart. Reset controls removes only known action overrides,
preserving unknown actions and unrelated JSON properties.

In Game View, WASD keeps compass movement while aiming. Arrows explore with the cursor both inside
and outside combat. Home or `/` (primary / secondary binding of `ScannerMoveToTarget`) places it on the
scanner selection; while aiming at a unit, it attaches aim until arrows release it for ground aiming.
Backspace travels toward the cursor without interaction; C returns it to the character and resumes following.
In combat, Ctrl+Page Up/Down reaches Targets. N reviews Single targets and V reviews Groups.
Shift reverses either shortcut. Without a binding selected, N reviews enemies and Groups is empty.
Page Up/Down continues browsing and Home or `/` places the cursor. Period and Shift+period remain enemy review.
Enter is the only mod interaction key; F's former `InteractHere` action is removed. Outside aiming,
Enter prefers an eligible in-range object under the cursor, then the scanner review selection, then the
native nearest eligible object. Automatic speech names that interaction target when it changes.
Enter confirms casts while aiming. K reads cursor position/direction and the hovered object. Z reads hazards or zones at the cursor, Space reads binding results, and Ctrl+Space ends the turn. Scanner browsing includes the entry description. X (`ScannerDescribeTarget`) describes the selected scanner object, and Shift+X (`ReadZoneDescription`) the zone at the cursor or character, whichever the camera follows. Alt+X is unassigned. See [World descriptions](world-descriptions.md). Shift+K is unbound,
and Shift+C switches character/cursor camera and audio follow in exploration as well as combat.

T (`ReadTurn`) reads the native turn number followed by active party names, or Enemies' turn.
J (`PingCharacter`), Shift+J (`PingCursor`) and Alt+J (`PingScanner`) send party pings from the
character, navigation cursor and scanner selection. Ctrl+Enter (`PingEquipment`) pings the focused
binding, consumable or vestige from any screen exposing its shared item context and a valid
native instance. The action is absent from data-only previews, new-binding drafts and augment
drafts, and remains on valid consumable/vestige drafts. Trinket Ctrl+Enter Favorite is unchanged.
P toggles continuous movement for primary cursor controls and Shift+P for secondary controls.
Ctrl+Left/Right rotates the cursor by 30 degrees, or 5 degrees with Ctrl+Shift+Left/Right.
These controls are remappable; see [Multiplayer pings](pings.md) for chat history and review buffers.

Ctrl+Space uses the native End turn / Resume turn flow, including the remaining-Will warning.
Confirmed actions announce Turn ended / Turn resumed; co-op end feedback hints at resuming while
it remains available. Turn starts and enemy phases are Events entries; forecasts omit turn numbers.
See [turns](turns.md) for state, synchronization and announcement behavior.

See [scanner.md](scanner.md), [movement.md](movement.md), [wall-tones.md](wall-tones.md) and
[hazard-audio.md](hazard-audio.md) for action IDs and default controls. Ctrl+Shift+B toggles hazard
audio (`HazardAudioToggle`); Ctrl+Shift+X toggles wall tones (`WallTonesToggle`).
The former Ctrl+F3 (`SonarToggle`) and Ctrl+F4 (`SonarSelectedOnlyToggle`) actions are retired.
Configure sonar profiles and independent focus, loop and tracking preferences through Ctrl+M > Settings.
Semicolon plays the tracking sound once at the selected object and Shift+semicolon toggles tracking. Automatic tracking is off by default.
Ctrl+Shift+. toggles enemy loops, Ctrl+Shift+, players, Ctrl+Shift+M all items and services reviewed with M, Ctrl+Shift+N characters, Ctrl+Shift+V exits and Ctrl+Shift+C quest interactions in the active profile.
See [sonar.md](sonar.md) for selection pings, tracking and configuration.

The [Equipment HUD](equipment-hud.md) is reachable with Tab from gameplay. It owns the existing
1–5 binding actions (`AimAbility1` through `AimAbility5`) and adds 6/7 for consumable slots
(`UseConsumable1` / `UseConsumable2`). Shift+1 through Shift+7 read the corresponding slot
without changing focus or selection. Tree rows activate on Enter/Space; consumable slots use
Shift+Up/Down to exchange adjacent occupied slots. Delete drops the focused consumable or vestige
when the game allows it.

The [Party tree](party-hud.md) follows Equipment in Tab order. Right/Left expand teammate builds;
your own entry expands into [Tracked quests](objectives.md). Enter on a tracked quest opens it in
Logbook. O in gameplay (`ReadTrackedQuests`) reads the tutorial objective during the guided prologue, then tracked quest names, objectives and progress/statuses
without moving focus; held repeats do not read again. Enter on a teammate or their build descendants opens their native
actions list. Escape returns to gameplay, or closes an actions/invitation popup. Invite players
and Cancel matchmaking follow the members when native controls are available. Invitation lists
use Up/Down, Enter/Space for native buttons and checkboxes, and Tab to enter/leave the friend list.

Scanner category cycling (Ctrl+Page Up/Down) includes Quest interactions after Environment.
Scanner and cursor object readouts announce the current native quest/dialogue marker after the
object label. Existing Page keys, R, Home or / and K retain their usual review/placement roles.

In [Trinkets](trinkets.md), Tab/Shift+Tab move between the main tree and Favorites.
Up/Down browse; Right/Left expand/collapse tree categories and navigate parents.
Home/End move within a tree level, Ctrl+Home/End to the first/last visible tree row;
Favorites uses Home/End for its endpoints. Shared Page Up/Down navigation remains available.
Enter on a trinket performs its native Unlock/Equip/Unequip action. Ctrl+Enter toggles
favorite in either control and never performs the default action. Delete in Favorites
removes the focused trinket from favorites. Enter on a category
toggles expansion only. Escape closes through the game handler. Initial focus prefers
nonempty Favorites, otherwise the main tree. Equipping keeps focus at the same position
in the group being browsed; other moves (unequip, unlock) follow the trinket. Removing
the last favorite returns focus to the tree.
