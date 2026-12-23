# HUD menu

Press **Alt+M** anywhere in Game View to enter the Menu list at the last focused
row, or the first available row on first entry. Escape returns to the view.

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

`Screens/HudMenu.cs` adds a Menu list as the sibling immediately after the Party tree in
Game View. Its native buttons are Stat Details, Logbook, Cosmetics, Cosmetic Vault, Emotes and Menu, followed by
Chat, Events log, then End turn. The six native buttons follow native visibility and readiness;
Chat opens the mod's chat panel and Events log opens its existing panel. Ctrl+M > Help opens
[Help](help.md). Native buttons retain
their game handlers and sounds. End turn always remains the final row, even when unavailable.

| Control | Action |
| --- | --- |
| Tab / Shift+Tab in Game View | Cycle gameplay, Equipment, Party and Menu |
| Up / Down in Menu | Browse buttons |
| Home / End, Page Up / Page Down | Jump within Menu; End reaches End turn |
| Enter / Space | Activate the focused button |
| F4 | Open the cosmetic store directly (`OpenStore`) |
| Escape in Menu | Return to gameplay |

The final row changes between End turn and Resume turn, and reads Taking turn, Turn ended,
Request pending or Unavailable from the native end-turn state. It is
disabled when the native control cannot accept input, but stays readable. Activation submits
the native toggle: it ends the active turn, including the native remaining-Will warning, or
requests resuming an ended turn when permitted. The game's pending-request and targeting checks
remain authoritative. In gameplay, Ctrl+Space activates the same native toggle; Space reads the
binding preview. Confirmed end/resume feedback and Events turn announcements are documented in [turns](turns.md).

The list and buttons remain mounted across native updates. Only changed visibility, enabled
state or status is refreshed, without announcing background changes or taking focus.
Native visual replacement/destruction invalidates the corresponding button references.

`script/test-hud.ps1` audits native patch declarations, compiled list types/button order and
initialization after Party, localization and the installed DLL/locale. Live menu transactions
and status timing require gameplay verification.
