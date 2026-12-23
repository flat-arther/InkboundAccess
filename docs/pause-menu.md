# Pause menu and code redemption

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

Escape opens Pause from the Game View panel, including its gameplay/navigation and equipment
children. The gameplay widget handles Escape first while aiming: it cancels the selected binding
and any pending cast confirmation. Otherwise the key bubbles to the panel and opens Pause.
Both actions run on key release, so one gesture cannot cancel aim and then open Pause.
Opening Pause cancels automatic travel through the existing focus-loss handling.
`WorldCancel` remains the remappable gameplay action for canceling aim; the panel's Escape
binding is fixed.

The pause root contains these Tab stops in order:

1. Action list: Resume, Settings, native Abandon run/Leave party, Redeem Code, Main Menu, Quit Game.
2. Native network region/latency text, when displayed (hidden offline).
3. Native build/version text.

Up/Down navigate the six actions; Home/End and Page Up/Page Down use the shared list navigation.
Enter or Space activates the selected button. Tab/Shift+Tab move between the list and information
texts. Each new opening starts on Resume. Resume activates the native X button; Escape closes
Pause from any of its controls. Labels, enabled states and hover/select sounds follow the native
buttons. Settings covers Pause and returning uses the UI manager's existing focus history.

The game sets Abandon run/Leave party only when Pause opens. Party changes now update that button's
label and availability in place, without resetting focus, and the update repeats when Pause becomes
usable again. The label is announced if it changes while focused. Activation checks the current rule
and that the label still matches; otherwise it updates the button instead of pressing it.

Abandoning during a run closes Pause before opening the game's shared confirmation. The existing
simple-dialog adapter reads that confirmation, defaults to Cancel and maps Escape to Cancel.
Cancel returns to gameplay. Leaving a party in the hub, Main Menu and Quit Game follow their
native direct actions. No extra confirmation or explicit focus restoration is added.

In the Redeem Code dialog, Alt+C focuses the code field, Alt+R redeems and Alt+X closes.

Redeem Code is available online in the hub. It hides the pause body and opens a separate shared
dialog with an always-editing Code field, then Redeem and Close. Type or paste into Code; Enter submits
from the field. Tab/Shift+Tab move between the field and action row; arrows navigate the row and
Enter/Space activate its buttons. Escape closes the screen even while editing. Submission sends
the current buffer through the native field normalization (uppercase, permitted characters and
17-character limit) and native Redeem button handler. Typing and paste enforce the native field's
length limit immediately; the single-line field strips pasted line breaks. An empty normalized code follows the
game's close behavior. Errors remain native simple dialogs; loading, rewards and requests stay
owned by the game. Closing redemption also closes Pause, matching the native event sequence.

The adapters retain visual/widget references, never pooled screen Components. Native lifecycle
events handle root changes; focus and activation read live predicates. Native destruction and
ticker shutdown clean up roots.
