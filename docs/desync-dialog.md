# Desync dialog

Alt+X presses Cancel while waiting, or Close when shown after reporting.
Alt+Q presses Quit. Alt+C applies only if the game shows Continue.

The accessible dialog contains one native waiting/error text row followed by the
action buttons. Empty native text is omitted. Cancel, Continue, Quit and Close
follow native visibility and availability; the current game hides Continue in
all its modes. Close presses the native close button; Escape also handles closure. Cancel stops waiting for a
report and exposes the native Quit action; it does not dismiss the dialog.

- Up/Down or Tab/Shift+Tab move between the text and action buttons.
- Left/Right move through the action buttons.
- Enter/Space activate the focused button. Enter from the text uses the first
  available native action, matching the game's initial button selection.
- Escape follows the native Escape path, invoking Continue and close callbacks.

Actions run once on initial key-down. Native handlers own cancellation, reporting,
closure and quitting. Submission is gated until a native mode change or closure.
The root and its controls stay mounted while text, availability and mode update;
scoped silent focus restoration preserves equivalent controls without taking focus
from another root. Native clearing/destruction and ticker shutdown release the UI.

`script/test-pause.ps1` includes declared Harmony target/injection, localization
and directly installed DLL checks for this adapter. Real desync reporting, native
button dispatch, audible navigation and recovery require live verification.
