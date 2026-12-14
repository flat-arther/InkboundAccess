# Object sonar

Object sonar has three independent behaviors: one-time scanner focus cues, looping nearby
objects, and tracking of the scanner-focused object. Configure them in Ctrl+M > Settings > Audio cues > Object sonar.

## Controls and playback

| Behavior | Trigger | Sound |
| --- | --- | --- |
| Scanner focus | Browse or review an object, with focus cues on and looping off | Its category sound once |
| Looping | Nearby eligible objects in categories with looping on | Independent repeating sources, using their category intervals |
| Tracking | Scanner focus, when tracking is enabled for that category | tracking.wav over looping objects; otherwise their category sound |

Tracking automatically follows scanner focus. Browsing or reviewing another object replaces
the tracked target and releases the previous tracking voices. There is no separate tracking key.
A focus cue doubles as the first tracking pulse when looping is off, so focus produces one sound.
When looping is on, scanner focus starts the extra tracking cue over the ordinary loop.

With tracking off and looping off, the focus-cue setting controls a single category sound.
Disabling focus cues does not disable tracking. Ordinary world refreshes do not replay focus
cues or restart an unchanged target's tracking timer. Clearing the scanner selection, focusing
an unsupported or non-tracking category, losing the object, stage/player replacement or world
exit stops the previous tracking. No replacement object is silently selected. Outside detection
range, tracking pauses until the same scanner target is in range again. Native visibility and
combat-fence filtering still apply.

## Profiles and settings

The first control is **Profile**, offering Global, In the Atheneum, In run, and Inside combat.
Only the selected profile's settings follow it; there are no expandable branches for other profiles.
Changing the dropdown edits preferences, without changing which gameplay profile is active.
Gameplay uses Inside combat whenever the native combat-zone handle is active, independently of
whose turn it is; otherwise it uses the native hub state to choose Atheneum or In run.

Each profile contains volume, loop detection range, fastest/slowest tracking intervals and
Tracking response distance. Each applicable category then offers:

- Play sound on scanner focus
- Loop nearby objects
- Track scanner-focused object
- Volume
- Loop detection range
- Loop interval (ordinary categories)

Global supplies defaults. Context behavior dropdowns can inherit the matching Global
category; Global behavior controls are checkboxes. Context profile numbers inherit Global profile
numbers. A category volume/loop-range override wins, followed by an explicit context profile value,
then the Global category override and Global profile value. **Delete** on an inheritable numeric
slider restores its current default. Inherited values update in place without rebuilding controls.
Adjusting category volume previews a representative sound when available. The settings root and profile
dropdown remain mounted when changing profiles, preserving focus on the dropdown.

Fresh defaults enable focus cues and tracking. The Atheneum loops only Quest objectives;
In run loops every applicable category except Allies, which inherits Global looping off;
Inside combat loops nothing. Global looping is off.
Explicit category choices remain configurable. Global volume is 60%, loop detection range is
40 m. Loop intervals belong to ordinary object categories, with context overrides.
Loop detection range does not limit scanner tracking or focus cues.

Turn all three behaviors off to silence a category. Enemies appears
only under Global and Inside combat. The retired Ctrl+F3/Ctrl+F4 sonar toggles remain inert;
use Ctrl+M > Settings to configure tracking on scanner focus.

## Categories and sounds

| Category | Default cue ID | Coverage |
| --- | --- | --- |
| Enemies | UnitsEnemy | Visible enemy units; combat only |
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
volume, range and one interval in each profile. Each object uses its own recording automatically.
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

Enemies has no exploration settings and cannot emit sonar in that context. Other categories
can be represented by visible scanner objects in either context. Native visibility and the
shared scanner filters remain authoritative. Objects in several groups use one cue, with
priority fishing spots, units, travel, healing, services, destructibles, loot, then other environment.
Breakables with loot tables also carry a chest tag, but retain Destructibles settings for both sound and timing. Quest-marked breakables retain that same underlying identity.
Services combines the former Services and Mechanisms controls. Existing Services settings win;
saved Mechanisms values are adopted only where no Services preference exists. The glossary calls the shared cue Services and other objects (`object.wav`).
Room zones remain silent. Passage zones use their nearest navigation-boundary point for audio.
Travel uses the Passage cue for open passages and the Transition cue for exits.
Hazards, telegraphs, ground gunk, blight and combat areas use separate
[hazard audio](hazard-audio.md), not ordinary object sonar.

Quest objectives uses the existing native quest/dialogue marker projection (`quests` membership).
Generic Interaction available prompts do not qualify. Marked objects use this category's behavior,
volume and loop range while keeping their ordinary category's sound and loop interval, including passage
versus exit sounds. There is no separate quest cue or Loop interval control. A marked object emits once
per loop cycle, without a duplicate from its ordinary category. Marker clearing returns it to its
ordinary category on the next world refresh. Native visibility and eligibility filters still apply.

## Position and timing

The listener follows the character or the navigation cursor according to Shift+C camera/audio
follow. East pans right and west left. Category sounds use a rear-only compass pitch cue:
south/behind is four semitones lower once the object is more than 0.1 m behind the listener.
North/ahead and aligned objects keep their base pitch; there is no forward pitch increase.
Each object's category sound also has a deterministic ID-derived offset within +/-0.75 semitones.
That small offset is stable as the object moves, making simultaneous sources easier to distinguish.
Tracking overlays use the same rear-only pitch cue without an identity offset. Changing tracking cadence
does not change the recording's playback speed. Distance also reduces volume.

Each object starts at a stable offset derived from its ID and repeats at its category's
fixed interval. Distance affects volume. Loop starts are at least 200 ms apart when objects
share either their ordinary category or their recording. A potion and an Augment share
Loot even when one has a quest marker. Services and Other share the same recording.
The oldest eligible deadline goes first. Blocked objects keep their deadlines, so crowded
groups can take longer to repeat. This also limits a single source configured below 200 ms.
Unrelated categories with different recordings may start together. Sound tails can overlap.
Scanner focus and tracking run independently of these timers.
Brief range or visibility gaps preserve deadlines for 1.5 seconds. A stall emits at most one
pulse per file and per category per frame and skips missed repeats.

| Ordinary category | Default loop interval |
| --- | --- |
| Combat pickups | 0.45 s |
| Characters | 0.55 s |
| Healing and revival objects | 0.60 s |
| Enemies | 0.65 s |
| Allies | 1.00 s |
| Loot | 1.00 s |
| Destructibles | 1.20 s |
| Travel | 1.60 s |
| Services and Other | 1.80 s |

Global category intervals supply defaults for their context counterparts. Context interval sliders
support Delete to restore the current Global category value. Quest objectives reuses each marked
object's underlying category interval, including context overrides.

Tracking uses a separate clock with normalized progress through the current interval. It measures
distance and updates progress every frame, including the tracked entity's authoritative position;
world collection and passage boundary positions refresh every 100 ms. Approaching accelerates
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

Each pulse snapshots its pitch, pan and distance gain at its start. Like scanner distances, a pulse
sounds from the nearest edge of its object, and range limits and tracking rate use that edge distance. Movement changes later pulses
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

On upgrade, obsolete sound choices are removed. Silent turns off focus, looping and
tracking for the affected profile. The combined Loot category defaults to 1.00 s.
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
voice cleanup and stable identity pitch. Scheduler checks cover live approach/retreat timing,
pause/resume, independent category intervals, order independence, stable offsets, same-file and same-category spacing, simultaneous starts for independent cues, stalls and crowded fields. Muted native audio
checks exercise the tracking asset and combine identity pitch with the rear-only positional cue.
In-game listening and physical keyboard testing remain unverified.
