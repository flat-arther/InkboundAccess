# Run-start summary

The native summary opens after world initialization for a new Ranked Run or Daily
Challenge outside the hub. Resumed runs suppress it. The native visual shows only
when it has modifier entries.

The accessible dialog contains individual text rows for the native run type (when
shown), rank or challenge name, and each visible modifier description, followed by
Close. There is no nested list. Text uses the native localization contexts and shared
icon formatting.

- Up/Down and Tab/Shift+Tab move through the dialog rows and Close.
- Enter invokes Close from any row, following the shared dialog default action.
- Enter/Space on Close activates the native button; Escape also closes.
- Actions use initial key-down without held-key repetition.

The dialog mounts after the native modifier data is prepared, without waiting for
the visual intro. Native intro-completion input-layer bookkeeping is dispatched once
at that point; the fade continues independently. Closing retires the animation before
calling the original native close callback. Native visibility, modal interaction and
button availability remain authoritative. Text/state refreshes retain the dialog and
its rows without restoring focus every frame. Native destruction removes the root.
