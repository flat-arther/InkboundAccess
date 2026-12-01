# Help and input bindings

| Key | Action |
| --- | --- |
| F11 | Open Help, or close it when it's the active screen |
| Ctrl+H | List the input bindings you can use now, or close the list when it's the active screen |
| Shift+F1 | Read the focused control's input bindings |

These keys work everywhere, including dialogs and text fields, except while F12 is capturing a new
key. They are fixed, like F12, and can't be assigned to actions. If an older setting already uses
one, the mod says so once per launch. It names the key, what the key does now and the action that
lost it, until the player chooses another key in Mod Settings under Controls.

Opening and browsing Help or the input binding list doesn't move the character or cancel aiming. Unfinished text, open
dropdowns and searches are kept. Opening either one stops held walking and cursor keys and automatic
travel. It also clears a harm warning, so the player must confirm again.

## Help

Help is also available from the Help button in [Mod Settings](mod-settings.md). Its tree contains
Tutorials, grouped into Prologue, Combat, Screens and items, and Multiplayer. Every tutorial is
listed from the start, and reading one here doesn't mark it as read. Documentation can be added
beside Tutorials later. Help doesn't show the current objective, which is in Events and on O.

Use Up/Down to browse, Right/Left to expand and collapse, and Escape or F11 to close. Help also
works from the main menu. If the game's text isn't available yet, native titles and names use
fallbacks and native paragraphs are left out. See [Tutorials](tutorials.md).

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
- `Screens/InputHelpScreen.cs` handles Ctrl+H and Shift+F1. `Screens/HelpScreen.cs` is F11 Help and
  checks for key conflicts. `Screens/HelpOverlay.cs` has their shared layer and owner rules.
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

`scripts/test-input-help.ps1` checks the installed DLL without the game. It covers collection order,
availability, running input bindings, returning focus and unfinished state, owners and key conflicts.
