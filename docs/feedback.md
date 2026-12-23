# Feedback

Alt+F focuses the feedback field. Alt+R focuses Include replay without changing it.
Alt+S submits when available. Alt+X cancels.

F8 opens the native feedback form while online, and closes it while it owns focus.
The game can also open it from the desync reporting flow. Opening preserves the
native screenshot capture before the accessible dialog mounts. Delayed native
text-field activation is retired because the mod owns editing.

The dialog contains a multiline Feedback editor, Include replay checkbox, Submit
and Cancel. It initially focuses the editor. Native button/checkbox wording and
text-field limits are retained. The editor description explains that submission
includes a screenshot and diagnostic data. The game also attaches available player
state, save and log data; the checkbox controls the additional replay upload.

- Tab/Shift+Tab move between controls. Up/Down navigate lines inside the editor.
- The editor supports the shared [text editing shortcuts](input.md#text-fields).
- Enter in the editor inserts a newline; it never submits. Held Enter does not repeat.
- Enter/Space on the checkbox toggle it through the native handler.
- Enter/Space on Submit submit through the native button after synchronizing text.
  Submit is unavailable for empty/whitespace-only text and while a request is pending.
- Enter/Space on Cancel, Escape, or F8 use native cancellation. F8 follows the native
  online-only restriction. Cancel/Escape remain available for the offline notice.
- Left/Right move between action buttons. Enter on the offline notice invokes Submit
  when submission is available. Enter in the editor still inserts a newline.

In the desync flow, replay is shown checked and unavailable for toggling, with a
required-replay explanation. The game forces replay inclusion and returns to the
main menu on submission or cancellation. Normal replay defaults follow the native
checkbox. Submission/cancellation is gated against duplicate actions until closure.
The offline presentation exposes the native notice and cancellation.

Mounted dialogs refresh in place with stable IDs and scoped silent focus restoration.
The root is removed only on native closure/destruction or replacement. Native lifecycle,
Clear and editor events schedule updates; shutdown releases the UI. No pooled callback Components are retained. The mod does not
announce successful delivery merely because the native form closes: sending is
asynchronous and the native service owns the result.

`script/test-pause.ps1` audits declared Harmony targets/injections, localization and
the installed DLL. `script/test-feedback.ps1` exercises installed editing, Enter
repeat/release handling, character limits, whitespace rejection and focus/lifecycle
behavior without Unity, speech, desktop input or feedback submission. Live screenshot
timing, F8/native transitions, replay toggling, desync cancellation, delivery and
audible navigation require live verification.
