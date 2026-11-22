# Object sonar

Object sonar has three independent behaviors: one-time scanner focus cues, looping nearby
objects, and tracking of the scanner-focused object. Configure them in F12 > Audio cues > Object sonar.

## Controls and playback

| Behavior | Trigger | Sound |
| --- | --- | --- |
| Scanner focus | Browse or review an object, with focus cues on and looping off | Its category sound once |
| Looping | Nearby eligible objects in categories with looping on | Their category sounds at a steady interval |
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

Each profile contains volume, detection range, loop interval and fastest/slowest tracking intervals. Each applicable category then offers:

- Play sound on scanner focus
- Loop nearby objects
- Track scanner-focused object
- Sound
- Volume
- Detection range

Global supplies defaults. Context behavior and sound dropdowns can inherit the matching Global
category; Global behavior controls are checkboxes. Context profile numbers inherit Global profile
numbers. A category volume/range override wins, followed by an explicit context profile value,
then the Global category override and Global profile value. **Delete** on an inheritable numeric
slider restores its current default. Inherited values update in place without rebuilding controls.
Selecting a sound previews it at the category's effective volume. The settings root and profile
dropdown remain mounted when changing profiles, preserving focus on the dropdown.

Fresh defaults enable focus cues and tracking, with looping off. Global volume is 60%, detection
range 25 m and loop interval 1.6 s. All three behaviors off silences a category; Sound: Silent also
silences it. Enemies appears only under Global and Inside combat. The retired Ctrl+F3/Ctrl+F4
sonar toggles remain inert; use F12 to configure tracking on scanner focus.

## Categories and sounds

| Category | Default cue ID | Coverage |
| --- | --- | --- |
| Enemies | UnitsEnemy | Visible enemy units; combat only |
| Allies | UnitsAlly | Other player characters |
| Characters | UnitsNeutral | NPCs and other non-enemy units |
| Rewards | LootChest | Chests, vestige drafts, binding drafts/upgrades and stat rewards |
| Healing | LootSingle | Healing and revival objects |
| Services | Mechanism | Merchants, modifications and services |
| Travel | Transition / Passage | Portals and route choices use exit.wav; open passage zones use passage.wav |
| Pickups | LootGeneric | Loose loot, orbs and other pickups |
| Mechanisms | Mechanism | Quest/environment mechanisms |
| Destructibles | LootEnvironment | Breakable objects |
| Other | Unknown | Remaining visible environment objects |

Enemies has no exploration settings and cannot emit sonar in that context. Other categories
can be represented by visible scanner objects in either context. Native visibility and the
shared scanner filters remain authoritative. Objects in several groups use one cue, with
priority units, travel, healing, services, rewards, pickups, then environment.
Room zones remain silent. Passage zones use their nearest navigation-boundary point for audio.
The default Travel sound (Transition, labeled Exits) selects the Passage cue for open passages
in both automatic pulses and scanner selection pings. Other chosen Travel sounds apply to both.
Hazards, telegraphs, ground gunk, blight, totems and combat areas use separate
[hazard audio](hazard-audio.md), not ordinary object sonar.

## Position and timing

The listener follows the character or the navigation cursor according to Shift+C camera/audio
follow. East pans right and west left. Category sounds use a rear-only compass pitch cue:
south/behind is four semitones lower once the object is more than 0.1 m behind the listener.
North/ahead and aligned objects keep their base pitch; there is no forward pitch increase.
Each object's category sound also has a deterministic ID-derived offset within +/-0.75 semitones.
That small offset is stable as the object moves, making simultaneous sources easier to distinguish.
Tracking overlays use the same rear-only pitch cue without an identity offset. Changing tracking cadence
does not change the recording's playback speed. Distance also reduces volume.

Loops repeat at a steady interval independent of distance. Stable ID-derived initial phases and
best-effort 40 ms spacing within categories stagger starts; sounds can still overlap in crowds.
Separate voices let playing notes finish their tails without restarting another object's sound.

Tracking uses a separate clock with normalized progress through the current interval. It measures
distance and updates progress every frame, including the tracked entity's authoritative position;
world collection and passage boundary positions refresh every 100 ms. Approaching accelerates
the pending pulse and retreating slows it without resetting progress. Distance selects frequency
(pulses per second) linearly across the category's detection range. The fastest/slowest interval
settings define the endpoint frequencies; interpolation happens between their reciprocals rather
than between seconds. This keeps frequency changes evenly distributed instead of concentrating
them near the object. With 0.1 s fastest, 1.7 s slowest and a 25 m range, intervals are about
0.143 s at 8 m and 0.113 s at 3 m, reaching 0.1 s at the object.

The current distance's frequency applies every frame to progress through the pending pulse.
There is no temporal smoothing or wait for the old interval to elapse. There are no fixed-speed
zones within detection range. A custom category range scales the whole curve; the slowest
interval cannot be faster than the fastest. Pause/resume retains pulse progress and selecting
a different object initializes a fresh tracking clock. Playback does not wait for a recording to
finish: independent voices let pulse tails overlap.

Each pulse snapshots its pitch, pan and distance gain at its start. Movement changes later pulses
without bending an already playing note. Stalls produce at most one pulse per source on return.
Menus, focus loss and cinematics release voices and freeze tracking progress. Switching listening
mode or gameplay profile releases old voices; tracking follows the current scanner selection while eligible.
Setting changes release old voices and rebuild loop scheduling while retaining the scanner target.
World exit or stage/player replacement clears both timers and tracking.

## Persistence and migration

Preferences live in `BepInEx/config/inkbound.access.cfg`, in sections such as
`[Object sonar profile Global]` and `[Object sonar profile Combat Enemies]`.
Context behavior overrides use Inherit/Off/On, inherited sounds use an empty string, and inherited
numbers use -1. Volume accepts 0-1, range 1-60 m and intervals have a minimum of 0.1 s.

A one-time migration reads the retired shared/category settings and earlier split formats.
Always becomes looping plus focus/tracking permission; Selected only becomes focus/tracking
permission with looping off; Disabled turns all three off. Focus remains silent while looping.
Former outside-combat category settings populate both Atheneum and In run. Existing sounds,
volume, range and tracking cadence are retained where representable; explicitly saved new profile
values win. New context defaults remain inherited, and Reset settings resets all four profiles,
including profiles not currently displayed. Retired settings sections are removed after migration.

## Verification

Offline checks cover profile selection and focus preservation, inheritance and override priority,
independent behaviors, Delete reset, saved values, migration, tracking overlay/fallback selection,
voice cleanup and stable identity pitch. Scheduler checks cover live approach/retreat timing,
pause/resume, steady loops, wide-range cadence, stalls and crowded fields. Muted native audio
checks exercise the tracking asset and combine identity pitch with the rear-only positional cue.
In-game listening and physical keyboard testing remain unverified.
