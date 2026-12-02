# Appearance

The first visit opens a tutorial on presets, colors, face paint layers and saving your changes.
Read it again in F11 Help under Tutorials, Screens and items.

Native opening and closing fades are disabled; scene loading and data initialization still complete normally.

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

Appearance has Skin, Hair and Face Paint tabs, with a shared character preset dropdown outside the tabs.
Each page contains an options tree. Hair colors and paint color expand as tree items with RGB sliders and a hex
field. Sliders use Left/Right for one step, Page Up/Down for ten, and Home/End for their limits. Hex fields
accept six digits with an optional `#`; Enter starts editing and commits, and Escape cancels the edit.
Color names describe the approximate base color. Face paint has six layers: layer 1 is backmost and layer 6
is frontmost. Bring Forward and Send Backward change overlap order while keeping the same design selected.
For paired eye designs, horizontal placement controls the distance between the eyes. Current Appearance
reads the settings together. Confirm saves; closing in the hub offers to save or discard pending changes.
Change Display Name opens a separate accessible editor in the hub. Its name field is always
editable while focused, matching setup naming: type immediately, then Tab to the confirmation
button to submit, or press Enter to invoke the dialog's confirmation action. Close, after the
confirmation button, and Escape close the dialog.
The name and hex editors enforce the matching native field's character limit during typing and
paste. They reject newlines and retain normal cursor/selection commands; Tab leaves the editor.

During the guided prologue, the exits lesson waits for successful native appearance
confirmation. Closing the opening conversation or choosing an aspect does not show
it early. The completion event is persisted for tutorial progress; the lesson opens
once gameplay is available after confirmation.
