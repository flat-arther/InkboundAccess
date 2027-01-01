# Emotes

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

`Screens/EmoteScreen.cs` adapts the native emote wheel as a directly mounted List widget,
shared by normal gameplay and run results. There is no enclosing panel or Tab navigation.
Each populated native slot is a button reading its equipped emote name and slot, with the
game's description where supplied. Unassigned slots are omitted. Native slot order is retained:
end-turn, victory, regular slots 1 through 8, then defeat. Manage equipped emotes follows.

Wheel tooltips give the native description when available, say whether the emote
plays once, repeats or holds a pose, and describe the
[large icon](cosmetic-artwork.md) shown in the slot. The Interface buffer can review
the tooltip. Browsing the wheel neither previews nor describes the animation.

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
the actual remappable F3 definition and emote slot naming without launching the game.

## Playback descriptions

Each emote has a localized description shared by Cosmetics, Chat and the
scanner. Cosmetics tooltips say whether the action plays once, repeats or holds a pose. Animated
emojis describe the raised hand and changing image, except Scribbles, whose
kitten circles the player's boots. All five locales cover all 98 emotes.

The postfix on `FxStateCosmeticEmote.Play` in `Screens/EmoteMotion.cs` announces a
gameplay start once. Chat and the scanner use the player's display name, including
for the local player. One-shots describe the action directly. A loop begins with
"Alex starts checking one wrist..." and reads back as "Alex is checking one wrist...".
Held poses describe the current posture on reread. Cosmetics tooltips keep a generic
subject. Only the registered world controller for a player qualifies. Preview effects are excluded. Native loop
boundaries do not call Play. A replacement or deliberate emoji restart gets a new entry.
For another player, both native visibility checks must pass and the unit's world
position must be inside the main camera viewport and clipping planes at that instant.
Moving into view later does not replay an earlier start. Local actions remain available.

[Chat](chat.md) keeps these local entries in History and the review buffer under Emotes.
The filter affects review only. Announcements > Chat defaults to History and speech.
History only suppresses automatic speech and Disabled also hides retained entries.
No chat packet or incoming message sound is generated.

The scanner reads the current visible effect when describing a player. Repeating actions
and held poses precede appearance details. A stopping effect drops out immediately,
including when movement cancels it. There is no end announcement or change to the cursor
label or player name.

## Capture and verification

Open Cosmetics in a Debug session and run `script/capture-emotes.ps1`. The script starts
a game-thread coroutine. Leave Cosmetics open until the sheets have finished writing in
`tools/local/emotes/`. Use `-Ids oRbmuuaL,vC09QeEP` for a subset. Each ID gets a JPEG
strip in chronological order and a text record of the universal and nine aspect clip
slots. The camera renders into a temporary square target and restores its settings after
each sample. The script plays previews without saving assignments.

[Animation inventory](data/emote-animations.csv) records the 98 captures, main clip
durations in seconds, entrance clip where present, wrap overrides, playback types and
locale keys. The current catalogue uses universal clips throughout. Inspect the native
clip loop flag and override because Cosmetics can restart one-shots. Check the sheets
alongside the emoji sprite grids under `VFX/Emotes` for small details. Sit has a separate
entrance. Sit, Lotus and Lean sustain poses with looping clips.

`script/test-chat.ps1` checks catalogue coverage, playback classifications, localization,
patch signatures and the Chat settings and filters. Live checks covered local Ready and
Waiting across a loop, replacement by Sit then Wave, scanner cleanup, and a Bonk preview
with no history entry. Check remote playback with a second player in a shared session.
