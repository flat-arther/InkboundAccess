# Settings

Within the game settings tabs, Ctrl+1 through Ctrl+3 select the corresponding page in tab order.

This topic covers native game settings. Ctrl+M > Settings opens the separate [Mod Settings panel](mod-settings.md),
with one settings tree followed by a Reset settings button. Escape closes it.

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

Settings uses a tab control with the native Display, Audio and Other pages. Use Left/Right on the tab strip or
Ctrl+Tab/Ctrl+Shift+Tab to change pages, Tab to enter a page, and Up/Down to move through its settings.
Initial entry follows Ctrl+M > Settings, UI, Navigation, Focus tabs on first entry; its default opens the prepared page.
Enter/Space toggles checkboxes and opens dropdowns; Enter selects a dropdown option and Escape cancels.
Volume sliders use Left/Right for 1 percent, Page Up/Down for 10 percent, and Home/End for minimum/maximum.
Each adjustment plays the game's slider sound.
Escape closes Settings. Native key rebinding and separate mute buttons are not exposed.

Setting names, values and contextual descriptions come from native localized UI, including
Global Volume, BGM Volume, SFX Volume and Voice Volume. Checkbox captions remain distinct from
On/Off values. Disabled language selection includes the native lock explanation. Close uses the
shared native dialog caption; connection-mode grouping is accessibility-only. See [native UI text](native-ui-text.md).

Other includes End Turn Remaining Will Warning. When enabled, ending a turn with any positive
Will opens the native Accept/Cancel dialog; Escape cancels. It does not check whether a binding
can use that Will. Zero Will or a disabled preference skips the warning. Ctrl+Space and the HUD
End turn button both honor this preference. See [turns](turns.md).

The online/offline modal mounts a list directly with two dropdowns: Mode (online/offline),
then Server region. Up/Down moves between them; Enter/Space opens a dropdown and Enter selects.
Escape cancels an open dropdown, or closes the modal when neither dropdown is open.
Mode changes use the game's existing confirmation dialog. Region remains visible but disabled
in offline mode, and uses the game's available regions and selection handler when online.
The modal refreshes changed widget state and text in place, following Settings: ordinary state
updates leave focus to the dropdown. Enter announces the selected option; Escape cancels browsing
and returns to the collapsed dropdown without reopening it or closing the modal. Structural
option changes use the dropdown's shared focus restoration.
