# Emotes

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

`Screens/EmoteScreen.cs` adapts the native emote wheel as a directly mounted List widget,
shared by normal gameplay and run results. There is no enclosing panel or Tab navigation.
Each populated native slot is a button reading its equipped emote name and slot, with the
game's description where supplied. Unassigned slots are omitted. Native slot order is retained:
end-turn, victory, regular slots 1 through 8, then defeat. Manage equipped emotes follows.

Equipped emote buttons include [audited static icon descriptions](cosmetic-artwork.md)
directly in their accessible tooltips. The standard Interface buffer can review the
tooltip. Reading the icon does not play the emote or describe its animation.

| Control | Action |
| --- | --- |
| F3 in gameplay, Equipment, Party or Menu | Open through the native HUD emote button (`OpenEmotes`) |
| F3 in run results | Open through the native results Emotes button, using the same remappable chord |
| F3 in Emotes | Close; follows the configured OpenEmotes chord |
| Up / Down | Browse equipped emotes and Manage equipped emotes |
| Home / End, Page Up / Page Down | Jump within the list |
| Enter / Space on an emote | Play through its current native slot handler; the game closes the wheel |
| Enter / Space on Manage equipped emotes | Close the wheel, then open Cosmetics directly at its first emote-slot dropdown |
| Escape | Close through the native callback and restore underlying focus |

F3 is remappable through `InputBindings.json`. Object sonar is configured through Ctrl+M > Settings; its former
Ctrl+F3/Ctrl+F4 toggles are retired. Menu also exposes Emotes, and run results retain their native
Emotes button. Management is enabled only when the native Cosmetics HUD destination is visible
and unlocked; it waits for the emote wheel's close before submitting that destination. A hidden
or unavailable native Cosmetics destination, including contexts without its HUD, disables Manage.

Opening waits for native input readiness before mounting. Slot/GUID identities are reconciled
in place across repeated native Set calls; unchanged buttons and focus survive. Activation
rechecks current assignment, native slot availability and the active root. Focus invokes native
hover/tooltip callbacks and cues. Native Clear/destruction closes the accessible list.

See [Cosmetics](cosmetics.md) for assignments. The shared handler replaces the former
run-results-only tree adapter. `script/test-hud.ps1` checks declared patches, list root type,
the actual remappable F3 definition and emote slot naming without launching the game. Native
playback, close/open transitions and audible output remain live verification tasks.

## Deferred work — emote descriptions

This is a design note for a future session. Animation capture and playback descriptions
are still unimplemented.

### What players hear

- Write one full, localized description per distinct animation. Share its visual detail
  across speech, Chat history, scanner descriptions and emote tooltips. Adjust grammar
  for the context and use "You" for the local player or the other player's name.
  Avoid abbreviated activity labels. Describe animated emojis as fully as gestures,
  including how the image changes. Reuse verified artwork details where applicable.
- Announce a one-shot gesture once as it happens. For a dance or sustained pose,
  announce the start once and describe the ongoing movement or pose in the player's
  scanner **description**. Leave the name and cursor label unchanged. Clear the
  description silently when playback ends, including on movement. A replacement
  gets its own announcement. Never repeat speech on loop boundaries.
- Add local entries to Chat history and its review buffer under a filterable Emotes
  category. Use the existing Disabled, History only and History and speech settings,
  defaulting to History and speech. Skip the incoming chat sound. Never send these
  entries over chat or announce cosmetic previews as gameplay.
- Include the full animation description and whether it repeats or holds a pose in
  the emote picker and Cosmetics tooltips. Keep static icon descriptions distinct.

### How to inspect the animations

1. Inventory emotes and check for aspect-specific clips. Verify normal playback from
   the clip settings, wrap overrides and native behavior. Cosmetics can replay a
   one-shot automatically, so preview repetition alone is inconclusive.
2. Build a debug-server capture tool using `CharacterPreviewUI.PlayEmote` and the
   preview render texture. Adapt the camera and image capture techniques in
   `script/capture-models.ps1`, keeping native animation and effects active.
   Use an unobstructed outfit and capture the entrance, full action, loop or held
   pose and exit. Check effects in gameplay if preview scaling or positioning differs.
3. Inspect chronological contact sheets directly. Use closer frame spacing, full-size
   frames and additional angles for unclear motion. Check animated emoji sprites
   too. Describe observed gestures, footwork, timing, props and effects without
   guessing from names or icons.
4. Track capture references, duration, playback type, aspect variants and description
   coverage for every emote. Keep any CSV evidence in `docs/data/`. Verify local and
   remote playback, interruption, replacement, Chat filtering and scanner cleanup.
