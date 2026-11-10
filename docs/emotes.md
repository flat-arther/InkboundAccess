# Emotes

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

`Screens/EmoteScreen.cs` adapts the native emote wheel as a directly mounted List widget,
shared by normal gameplay and run results. There is no enclosing panel or Tab navigation.
Each populated native slot is a button reading its equipped emote name and slot, with the
game's description where supplied. Unassigned slots are omitted. Native slot order is retained:
end-turn, victory, regular slots 1 through 8, then defeat. Manage equipped emotes and Close follow.

Equipped emote buttons include [audited static icon descriptions](cosmetic-artwork.md)
directly in their accessible tooltips. The standard Interface buffer can review the
tooltip. Reading the icon does not play the emote or describe its animation.

| Control | Action |
| --- | --- |
| F3 in gameplay, Equipment, Party or Menu | Open through the native HUD emote button (`OpenEmotes`) |
| F3 in run results | Open through the native results Emotes button, using the same remappable chord |
| F3 in Emotes | Close; follows the configured OpenEmotes chord |
| Up / Down | Browse equipped emotes, Manage equipped emotes and Close |
| Home / End, Page Up / Page Down | Jump within the list |
| Enter / Space on an emote | Play through its current native slot handler; the game closes the wheel |
| Enter / Space on Manage equipped emotes | Close the wheel, then open Cosmetics directly at its first emote-slot dropdown |
| Escape or Close | Close through the native callback and restore underlying focus |

F3 is remappable through `InputBindings.json`. Object sonar is configured through F12; its former
Ctrl+F3/Ctrl+F4 toggles are retired. Menu also exposes Emotes, and run results retain their native
Emotes button. Management is enabled only when the native Cosmetics HUD destination is visible
and unlocked; it waits for the emote wheel's close before submitting that destination. A hidden
or unavailable native Cosmetics destination, including contexts without its HUD, disables Manage.

Opening waits for native input readiness before mounting. Slot/GUID identities are reconciled
in place across repeated native Set calls; unchanged buttons and focus survive. Activation
rechecks current assignment, native slot availability and the active root. Focus invokes native
hover/tooltip callbacks and cues. Native Clear/destruction closes the accessible list.

See [Cosmetics](cosmetics.md) for assignments. The shared handler replaces the former
run-results-only tree adapter. `scripts/test-hud.ps1` checks declared patches, list root type,
the actual remappable F3 definition and emote slot naming without launching the game. Native
playback, close/open transitions and audible output remain live verification tasks.
