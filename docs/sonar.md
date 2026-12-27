# Object sonar

Object sonar has three independent behaviors: one-time scanner focus cues, looping nearby
objects, and tracking of the scanner-focused object. Configure them in Ctrl+M > Settings > Audio cues > Object sonar.

## Controls and playback

| Key | Action |
| --- | --- |
| ; | Play the tracking sound once at the selected object |
| Shift+; | Start or stop tracking the selected object |
| Ctrl+Shift+. | Cycle enemy loops |
| Ctrl+Shift+, | Cycle player loops (Allies) |
| Ctrl+Shift+M | Cycle all items and services reviewed with M |
| Ctrl+Shift+N | Cycle character loops |
| Ctrl+Shift+V | Cycle Travel, including exits and passages |
| Ctrl+Shift+C | Cycle Quest objectives, including marked interactions |

Ctrl+Shift+M cycles Loot, Healing, Combat pickups and Services together. If these categories
or nearby looping items have different modes, the first press sets the group to Off.
For objects also classified as quest objectives,
destructibles or other categories, the shortcut affects only the objects in the M list.
Changing the other category's loop switch clears its item override. Resetting the category
restores its default override, including item loops for Allies in a run.

Loop shortcuts announce the category, resulting state and active gameplay profile.
Each press advances from Off to While moving to Always and back to Off. An inherited
mode starts from the effective Global value and saves the next mode in the active profile.
Turning off a category stops its background
sounds. Other loops keep their deadlines and playing sounds, and tracking keeps its timing.

Tracking always uses the dedicated tracking sound, including the first pulse and manual replays.
Without tracking, scanner focus plays one beacon by default. A looping category uses the distinct tracking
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

Each profile contains volume, loop detection range, fastest/slowest tracking intervals,
tracking response distance and two independent volume sliders. Global also has one
**Loop interval** slider for all profiles.

- **Repeating tracking volume** starts at 50% of the object's effective volume. It applies
  from the first automatic or manual tracking pulse. Semicolon still plays one ping at the
  usual level, including while tracking.
- **Tracked object's loop volume** starts at 50% of the usual background level. It affects
  only that object's loops, including overlapping sounds and both ends of a passage.
  Stopping or switching tracking restores the previous object's level immediately.

Both sliders allow 0% to 100%. At 50% the level is about 6 dB lower. Delete restores
inheritance in context profiles. Each applicable category then offers:

- Play sound on scanner focus
- Loop nearby objects
- Automatically track on scanner focus
- Volume
- Loop detection range

Global supplies defaults. Context behavior dropdowns can inherit the matching Global
category. Global focus and automatic tracking use checkboxes. Loop nearby objects
offers Off, While moving and Always. Context profile numbers inherit Global profile
numbers. A category volume/loop-range override wins, followed by an explicit context profile value,
then the Global category override and Global profile value. **Delete** on an inheritable numeric
slider restores its current default. Inherited values update in place without rebuilding controls.
Adjusting category volume previews a representative sound when available. The settings root and profile
dropdown remain mounted when changing profiles, preserving focus on the dropdown.

While moving is the default for enabled loops and replaces saved On values. Hold a movement
key (WASD by default) in either camera mode. Holding a cursor key (arrows by default) also
counts when the camera follows the cursor. Releasing the last qualifying key prevents new
pulses and lets active ones finish. The schedule keeps advancing, so resuming skips missed pulses.
Scanner focus, tracking and Always categories remain independent.

Fresh defaults enable focus cues and disable automatic tracking. The Atheneum loops only Quest objectives;
In run loops every applicable category except Allies and Characters. Allies that also appear
under Items still loop by default.
Inside combat loops nothing. Global looping is off.
Explicit category choices remain configurable. Global volume starts at 80% and In run
inherits that level. The Atheneum and Inside combat start at 50%. Loop detection range is 25 m.

The sound catalog adjusts individual recordings before the profile and distance gains.
Fishing spots use -7 dB, Kwillings -6 dB, services and other objects using the mechanism
sound -5 dB, healing, potions and Potion Supply -4 dB, fish -3 dB and Glyphs -2 dB.
Combat pickups use +4.3 dB. Other sonar recordings keep their original gain.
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
Travel range. The player's navigation zone chooses the ends for adjacent passages.
When the camera follows the cursor, additional passages visible only from the cursor's
room use the cursor's side. Travel sonar also includes usable exits in either room.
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
follow. Background loops, scanner focus and tracking use the same stereo placement.
Pan is eastward displacement divided by the greater of horizontal distance and 1.5 m.
A source 0.75 m due east therefore pans halfway right. Within 1 cm it centers.
The nearer ear leads by up to 0.66 ms. The broadband difference between ears reaches
12 dB at the side, with an additional cut of up to 8 dB above 1.5 kHz in the far ear.
Behind the listener, a 3 kHz high shelf reduces treble in both ears in proportion to
the southward component of the bearing, reaching -10 dB due south.

Distance gain is reference / (reference + distance in meters), subject to a minimum.
The reference is the distance at which gain is half the level at the listener.

| Cue | Atheneum and exploration | Combat | Minimum gain |
| --- | ---: | ---: | ---: |
| Background loop | 6 m | 4 m | 10% |
| Scanner focus, semicolon and tracking | 8 m | 6 m | 15% |

Changing the detection range leaves the volume of objects still in range unchanged.

The background loop interval defaults to 0.59 seconds. The Global slider covers
0.1 to 5 seconds in 0.01-second steps. Distance controls audibility and gain.
Movement and changes to detection range leave the interval unchanged.

Each object starts at a stable fraction of the shared interval derived from its ID.
When deadlines for the same ordinary category would fall within 80 ms of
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
defaults to 1.6 s in every context. Reset settings restores these profile defaults. Existing saved preferences win.

The curve applies an exponential distance falloff to frequency (pulses per second). Ninety percent
of the frequency change occurs by the response distance; it keeps approaching the slowest rate
beyond that distance without a fixed-speed zone or sudden boundary. Fastest and slowest interval
settings define the endpoint rates. Every frame applies current distance to pending pulse progress,
without temporal smoothing or waiting for an old interval to finish. Selecting a new scanner
object starts a fresh tracking clock; pauses preserve progress. Playback allows overlapping tails.

Active pulses follow listener and source movement without restarting or changing the
playback pitch setting. Each tick resolves live entity positions from the board and uses
the nearest point on the current footprint. Passage endpoints use the positions above.
Stalls produce at most one pulse per source on return.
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
tracking sound with loops on and off,
voice cleanup and stable timing offsets. Scheduler checks cover live approach/retreat timing,
pause/resume, fixed loop timing for three nearby loot objects, stable offsets, same-category spacing, simultaneous starts for independent categories, stalls and crowded fields. Muted native audio
checks exercise the tracking asset and verify bearing, unchanged pitch, distance gain and movement during playback.
In-game listening and physical keyboard testing remain unverified.
