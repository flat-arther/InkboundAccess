# Help and input bindings

| Key | Action |
| --- | --- |
| Ctrl+M | Open the accessibility menu, then choose Help for topics and tutorials |
| Ctrl+H | Open Key bindings for the current screen or close it if already active |
| Shift+F1 | Read the focused control's input bindings |

These keys work everywhere, including dialogs and text fields, except while Settings > Controls is capturing a new
key. They are fixed and can't be assigned to actions.

Opening and browsing Help or the input binding list doesn't move the character or cancel aiming. Unfinished text, open
dropdowns and searches are kept. Opening either one stops held walking and cursor keys and automatic
travel. It also clears a harm warning, so the player must confirm again.

Choose **Key bindings** in the Ctrl+M menu to open the same input help as Ctrl+H.
The menu closes first so the list reflects the original screen and focused control.
To change a shortcut, use Ctrl+M > Settings > Controls.

## Quick Nav

In Game View, Alt+E jumps to Equipment, Alt+P to Party and Alt+M to Menu.
Escape returns to the view. These fixed shortcuts work across the HUD and appear
in Ctrl+H. A dialog above Game View has its own scope.

Call `target.QuickNav(Key.E, scope)` after adding the target to its parent.
The scope defaults to that parent and must be an ancestor. The closest matching
scope handles the key first. Within a scope the first registration wins and
duplicates log a warning. Use `ClearQuickNav()` to remove the shortcut.
Bindings follow the target's mount lifetime. Global gestures retain priority.

Buttons run their normal activation once per press without moving focus and announce
the button label followed by "pressed" when accepted. Dropdowns open directly on the
selected option. Selection or cancellation returns to the originating row, including
an equivalent row after refresh. Disabled buttons and dropdowns cannot run.
Other widgets use remembered focus, including disabled rows for inspection.
Pass `exact: true` to focus the widget itself. Hidden targets and disabled buttons
are omitted from Ctrl+H. Shortcut speech follows the value and can be turned off
under Mod Settings > UI.

Widget types override `PerformQuickNav`, `CanQuickNav` and `QuickNavHelp`.
Individual widgets can subscribe to `OnQuickNav` and call `Prevent()` in the
Before phase to replace the default. A successful default schedules After.
Tab numbers belong to [tab navigation](input.md) and use Ctrl instead of Alt.

For [dialogs](input.md#dialog-shortcuts), call `SetActionShortcuts` with one key per
button in action-row order. Use `Key.None` for unassigned buttons. Reapply the mapping
when the native dialog changes actions. Bind fields individually with `QuickNav`.

## Help

Choose Help from the [accessibility menu](mod-settings.md). Its categories are
**Interface and settings**, **World navigation**, **Combat**, **Audio**, **Runs and equipment**,
**Multiplayer**, **Binding shape hints**, and **Tutorials**. The categories start collapsed the first time you open Help.
Reopening Help during the same game session focuses the last topic you visited and opens its branch.
The text field appears after you focus a topic.
Reference articles use paragraphs. **Audio** has separate Wall tones, Object sonar and Hazard audio
articles. Object sonar previews include the default sounds, the tracking cue and sounds assigned
in any sonar profile.
Tutorials lists **Welcome to Inkbound Access**, Prologue, Combat, Screens and items, and Multiplayer.
Reading a tutorial here leaves it available to appear during play. Find the current objective in
Events or repeat it with the tracked-quests binding (O by default).

| Where | Control | Action |
| --- | --- | --- |
| Topic tree | Up/Down | Browse categories and topics |
| Category | Right/Left | Expand, enter, collapse or return to the parent |
| Topic | Enter or Tab | Focus the read-only text field for the topic |
| Text field | Up/Down, Left/Right | Read by wrapped line or character |
| Text field | Ctrl+Left/Right, Ctrl+Up/Down | Move by word or paragraph |
| Text field | Home/End, Ctrl+Home/End | Move to the ends of the wrapped line or topic. At a soft wrap, End reads the first character of the next line. |
| Text field | Shift with text navigation, Ctrl+A, Ctrl+C | Select text or copy the selection |
| Text field | Shift+Tab | Return to the topic tree |
| Text field | Tab | Go to the sound previews when available, otherwise return to the topics |
| Sound previews | Up/Down, then Enter or Space | Choose and play a sound |
| Sound previews | Shift+Tab | Return to the text at the same reading position |
| Help | Escape | Close Help (Escape first clears a topic search) |

Typing in the topic tree searches category and topic titles. The text field and any sound previews follow the
last topic you focused. A different topic starts the text at the top and supplies its own sounds.
The [review section length](mod-settings.md) sets the target. The reader keeps complete sentences together,
including sentences longer than the target. Copy preserves the article's authored line breaks.
Moving focus to a preview leaves it silent until you activate it. Help also works from the main
menu. If the game's text isn't available yet, tutorial titles and names use fallbacks and native
paragraphs are left out. See [Tutorials](tutorials.md).

## Input binding list

The list is made just before it opens. Sections are in this order: the focused control, its parents
and screen, input bindings that work everywhere, text editing, then basic navigation. Keys that run
the same action share a row.

Only input bindings that would work now are listed. This follows real input order, so a key claimed
by a gesture or a closer control isn't listed again further out. A screen that traps input ends the
list there, apart from global gestures.

Enter or Space on a row closes the list, returns to the original control, checks the input binding
again and runs it once, with its usual confirmations. If the control or input binding has changed,
nothing runs and the mod says the input binding is no longer available. Gestures don't need the
original control.

In the game view, input bindings are grouped by movement, cursor, scanner, combat and interaction,
readouts, screens and chat, pings, and sounds. They run the same way. After scanning or moving the
cursor, focus can return to another control in the same game view, and they still run. Keys that
are normally held get one quick tap: walking lasts 0.1 seconds, and the cursor moves one step.

Opening the list clears a harm warning. If confirming from the list gives a warning, confirm with
the key itself, because opening the list again would clear that warning too.

## Shift+F1

This always reads all the focused control's own input bindings, including Enter. It then adds what
its parents do, leaving out basic navigation, other standard keys, and Escape unless it does something
unexpected. Global input bindings are only in the full list. If that leaves nothing, as on a plain
row, it reads the bindings of the nearest parent that has any. In the game view, it reads every
gameplay input binding in the same group order as Ctrl+H. It says "No input bindings available" only
when none of these has any.

## Implementation

- `UI/InputHelp.cs` collects input bindings in `UIManager.Dispatch` order without running them.
- `Screens/InputHelpScreen.cs` handles Ctrl+H and Shift+F1. `Screens/HelpScreen.cs` is Ctrl+M > Help and
  checks for key conflicts. `Screens/HelpOverlay.cs` has their shared layer and owner rules.
- `Screens/HelpGuide.cs` supplies the reference categories and topics. Help uses one read-only `EditBox`, with a
  separate list for topic sound previews. Changing topics updates the field and
  replaces the preview buttons in the existing Help panel.
- `PreservesPreviousFocus` marks a root that keeps unfinished text, dropdowns and searches underneath.
- If the screen help was opened from is removed, help closes on the next `ScreenLifecycle` update.

When adding an `InputBinding`:

- Use `When` if the key should reach other controls when it doesn't apply.
- Use `Available` for checks the handler makes after taking the key. It must have no side effects.
  Set `PassThrough` if the handler leaves the key for its parents when unavailable.
- Set `Group` for basic navigation, editing or other standard keys. Set `Unusual` when Escape does
  something players wouldn't expect. `HelpText` supplies a label that depends on current state.
- Use `DescribeActivation` to name a control's Enter action, and `Dialog.BlockCancel` when Escape
  does nothing in a dialog.
- If the key is held (`InputPhase.Change`), make sure a press followed at once by a release works.
  `IsTap` marks one run from the list, when the key isn't physically held.
- Use the same ID for every key of one action, adding a suffix after `:` for extra keys.

## Verification

`script/test-input-help.ps1` checks the installed DLL without the game. It covers collection order,
availability, running input bindings, returning focus and unfinished state, owners and key conflicts.
