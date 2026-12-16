# Object sonar

Object sonar has three independent behaviors: one-time scanner focus cues, looping nearby
objects, and tracking of the scanner-focused object. Configure them in Ctrl+M > Settings > Audio cues > Object sonar.

## Controls and playback

| Key | Action |
| --- | --- |
| ; | Replay the selected object's beacon once |
| Shift+; | Start or stop tracking the selected object |
| Ctrl+Shift+. | Toggle enemy loops |
| Ctrl+Shift+, | Toggle player loops (Allies) |
| Ctrl+Shift+M | Toggle Loot, including loose items and reward objects |
| Ctrl+Shift+N | Toggle character loops |
| Ctrl+Shift+V | Toggle Travel, including exits and passages |
| Ctrl+Shift+B | Toggle Quest objectives, including marked interactions |

Loop shortcuts announce the category, resulting state and active gameplay profile.
They save an explicit On or Off in that profile. Turning off a category stops its background
sounds. Other loops keep their deadlines and playing sounds, and tracking keeps its timing.

Scanner focus plays one beacon by default. A looping category uses the distinct tracking
sound over its ordinary loop. A non-looping category uses the object's own sound.
Manual playback and tracking work even with automatic focus cues off. Replaying a tracked
beacon restarts the current pulse interval. Tracking speeds up as you approach.

Automatic tracking is off by default. Enabling it starts tracking on scanner focus, with
the first pulse serving as the focus cue. Shift+; stops it until another focus event or
manual start. Changing selection ends the previous object's tracking. Losing the target,
clearing selection or leaving the world also stops it. Out-of-range tracking pauses until
the same object returns to range. Native visibility and combat-fence filters still apply.

## Profiles and settings

The first control is **Profile**, offering Global, In the Atheneum, In run, and Inside combat.
Only the selected profile's settings follow it; there are no expandable branches for other profiles.
Changing the dropdown edits preferences, without changing which gameplay profile is active.
Gameplay uses Inside combat whenever the native combat-zone handle is active, independently of
whose turn it is; otherwise it uses the native hub state to choose Atheneum or In run.

Each profile contains volume, loop detection range, fastest/slowest tracking intervals and
Tracking response distance. Global also has one **Loop interval** slider for all profiles. Each applicable category then offers:

- Play sound on scanner focus
- Loop nearby objects
- Automatically track on scanner focus
- Volume
- Loop detection range

Global supplies defaults. Context behavior dropdowns can inherit the matching Global
category; Global behavior controls are checkboxes. Context profile numbers inherit Global profile
numbers. A category volume/loop-range override wins, followed by an explicit context profile value,
then the Global category override and Global profile value. **Delete** on an inheritable numeric
slider restores its current default. Inherited values update in place without rebuilding controls.
Adjusting category volume previews a representative sound when available. The settings root and profile
dropdown remain mounted when changing profiles, preserving focus on the dropdown.

Fresh defaults enable focus cues and disable automatic tracking. The Atheneum loops only Quest objectives;
In run loops every applicable category except Allies, which inherits Global looping off;
Inside combat loops nothing. Global looping is off.
Explicit category choices remain configurable. Global volume is 60%, loop detection range is
25 m.
Loop detection range does not limit scanner tracking or focus cues.

Turn all three behaviors off to silence automatic sounds for a category. The retired Ctrl+F3/Ctrl+F4 sonar toggles remain inert;
use Ctrl+M > Settings to configure tracking on scanner focus.

## Categories and sounds

| Category | Default cue ID | Coverage |
| --- | --- | --- |
| Enemies | UnitsEnemy | Visible enemy units |
| Allies | UnitsAlly | Other players and allied totems |
| Characters | UnitsNeutral | NPCs and other non-enemy units |
| Loot | By object type | Rewards and loose items |
| Combat pickups | LootCombat | Power Orbs and other combat pickups |
| Healing | LootSingle | Healing and revival objects |
| Services | Mechanism | Services and quest/environment interactions |
| Travel | Transition / Passage | Portals and route choices use exit.wav; open passage zones use bridge.wav |
| Destructibles | LootEnvironment | Breakable objects |
| Other | Mechanism | Remaining visible environment objects |
| Quest objectives | Underlying object sound | Objects with quest acceptance, turn-in, objective, special dialogue or dialogue markers |

Scanner groups organize browsing. Sonar categories control playback independently.
Loot covers both reward objects and loose items. They share focus, looping, tracking,
volume and range in each profile. Each object uses its own recording automatically.
Combat pickups remain separate.

| Loot object | Default file | Coverage |
| --- | --- | --- |
| Vestige drafts | `loot-vault.wav` | All Vestige drafts, including chests with item drafts |
| Single Vestiges | `loot-vestige.wav` | Individual Vestiges on the ground |
| Binding rewards | `loot-binding.wav` | Binding drafts, Augments and Ascensions |
| Glyph Globule | `loot-gliffs.wav` | Glyph Globule and Glyph Globe |
| Kwilling Cage | `loot-quillings.wav` | Both sizes and tiers |
| Potion Supply | `loot-potion-stand.wav` | All three supply variants, including starter supplies |
| Single potions | `loot-potion.wav` | Individual potions, including Small Health Potion |
| Fishing Spot | `loot-fishing-spot.wav` | Standard, Seawell, Scribe and Slab fishing spots. The route to a fishing event stays under Travel. |
| Fish | `loot-fish.wav` | Loose consumables in the native AllFishList used by the fish tutorial |
| Other loot | `loot-generic.wav` | Loose Glyphs and Kwillings, stat rewards and remaining loot |

Native visibility and the
shared scanner filters remain authoritative. Objects in several groups use one cue, with
priority fishing spots, units, travel, healing, services, destructibles, loot, then other environment.
Breakables with loot tables also carry a chest tag, but retain the Destructibles sound and staggering group. Quest-marked breakables retain that same underlying identity.
Services combines the former Services and Mechanisms controls. Existing Services settings win;
saved Mechanisms values are adopted only where no Services preference exists. The glossary calls the shared cue Services and other objects (`object.wav`).
Room zones remain silent. In a room, each adjacent open bridge sounds only from the
center of its entrance on that side. On the bridge, both ends loop independently within
Travel range. The player's navigation zone chooses the ends even with cursor follow on.
Each end keeps its own timer across the crossing. The scanner still lists one passage.
Its single beacon uses the room-side entrance or, while crossing, the end leading to the
room named by the scanner.
Travel uses the Passage cue for open passages and the Transition cue for exits.
Hazards, telegraphs, ground gunk, blight and combat areas use separate
[hazard audio](hazard-audio.md), not ordinary object sonar.

Quest objectives uses the existing native quest/dialogue marker projection (`quests` membership).
Generic Interaction available prompts do not qualify. Marked objects use this category's behavior,
volume and loop range while keeping their ordinary category's sound and staggering group, including passage
versus exit sounds. There is no separate quest cue. A marked object emits once
per loop cycle, without a duplicate from its ordinary category. Marker clearing returns it to its
ordinary category on the next world refresh. Native visibility and eligibility filters still apply.

## Position and timing

The listener follows the character or the navigation cursor according to Shift+C camera/audio
follow. Background loops, scanner focus and tracking pan by eastward displacement
divided by horizontal distance. A source directly east pans fully right even at
close range. All three center within 1 cm. Behind the listener a 3 kHz high shelf reduces treble in
proportion to the southward component of the bearing, reaching -10 dB due south.
All pulses keep the original pitch and skip filtering within 1 cm.

Background loop gain is 8 / (8 + distance in meters), with a 15% minimum.
Scanner focus and tracking use 10 / (10 + distance in meters), with a 20% minimum.
Changing the detection range leaves the volume of objects still in range unchanged.

The background loop interval defaults to 0.59 seconds. The Global slider covers
0.1 to 5 seconds in 0.01-second steps. Distance controls audibility and gain.
Movement and changes to detection range leave the interval unchanged.

Each object starts at a stable fraction of the shared interval derived from its ID.
When deadlines for the same ordinary category would fall within 40 ms of
each other, the scheduler pushes the new deadline later, checking up to 16 times.
Different categories can play together even when they share a recording. Spacing is
a scheduling target. Pausing or leaving game view freezes pending loop timers and
visibility grace periods. On return, each object resumes with its remaining delay.
After an unrelated frame stall, multiple objects may be overdue on the same frame.
Each gets one pulse and skips missed beats. Brief visibility gaps retain deadlines for
1.5 seconds. Scanner focus cues and tracking run independently of these deadlines.

Tracking uses a separate clock with normalized progress through the current interval. It measures
distance and updates progress every frame, including the tracked entity's authoritative position;
world collection and passage endpoints refresh every 100 ms. Approaching accelerates
the pending pulse and retreating slows it without resetting progress.

**Tracking response distance** controls how far you walk through most of the pulse-rate change.
Global defaults to 40 m, inherited by the Atheneum and In run. Inside combat defaults to 20 m. Smaller values make tracking slow down over a shorter walk away from an
object; larger values spread the change over more distance. Configure it independently in each
profile, or use Global inheritance. Delete on a context slider restores the current Global value.
It changes responsiveness, not how far objects can be heard. Loop range is independent too.
Default fastest tracking intervals are 0.2 s globally and 0.25 s in combat. The slowest interval
defaults to 1.6 s in every context. Reset settings restores these saved-profile defaults, including
Run Allies inheritance. Existing saved preferences win.

The curve applies an exponential distance falloff to frequency (pulses per second). Ninety percent
of the frequency change occurs by the response distance; it keeps approaching the slowest rate
beyond that distance without a fixed-speed zone or sudden boundary. Fastest and slowest interval
settings define the endpoint rates. Every frame applies current distance to pending pulse progress,
without temporal smoothing or waiting for an old interval to finish. Selecting a new scanner
object starts a fresh tracking clock; pauses preserve progress. Playback allows overlapping tails.

Each pulse snapshots its rear filter, pan and distance gain at its start. For ordinary objects,
playback, range and tracking rate use the nearest edge. Passages use the endpoint positions above. Movement changes later pulses
without bending an already playing note. Stalls produce at most one pulse per source on return.
Menus, focus loss and cinematics release voices and freeze tracking progress. Switching listening
mode or gameplay profile releases old voices; tracking follows the current scanner selection while eligible.
Setting changes release old voices and rebuild loop scheduling while retaining the scanner target.
World exit or stage/player replacement clears both timers and tracking.

## Persistence

Preferences live in `BepInEx/config/inkbound.access.cfg`, in sections such as
`[Object sonar profile Global]` and `[Object sonar profile Combat Enemies]`.
Context behavior overrides use Inherit/Off/On and inherited
numbers use -1. Volume accepts 0-1, loop range 1-90 m and intervals have a minimum of 0.1 s.

On upgrade, AutoTrack replaces the former Tracking switch so existing installs also start with manual tracking. Obsolete sound choices are removed. Silent turns off focus, looping and
tracking for the affected profile. Old category and near/far loop intervals are discarded.
Custom settings apply to the whole Loot group. For conflicting overrides of the same
setting, older Rewards and Pickups groups take precedence, followed by Other loot and
then individual types in their former settings order. Pickups overrides also carry over
to Combat pickups. Retired sections are removed on save.
Missing current values use the current defaults. Reset settings resets
all four profiles, including profiles not currently displayed. Tracking response distance is a
separate per-profile preference; the internal audibility limit is not exposed in settings.

## Verification

Offline checks cover profile selection and focus preservation, inheritance and override priority,
shared loot settings, migration of grouped and split profiles, Delete reset, saved current-format values,
tracking overlay/fallback selection,
voice cleanup and stable timing offsets. Scheduler checks cover live approach/retreat timing,
pause/resume, fixed loop timing for three nearby loot objects, stable offsets, same-category spacing, simultaneous starts for independent categories, stalls and crowded fields. Muted native audio
checks exercise the tracking asset and verify bearing, unchanged pitch, distance gain and pulse snapshots.
In-game listening and physical keyboard testing remain unverified.
