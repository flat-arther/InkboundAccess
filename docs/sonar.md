# Object sonar

Object sonar and scanner selection sounds share one set of preferences under
F12 > Audio cues > Object sonar. Shared controls appear directly in Object sonar, followed
by In combat and Outside combat. There is no separate global-settings branch, automatic-pulse
checkbox, scanner-sound branch or category-enable checkbox.

## Settings tree

```text
Object sonar
  Mode: Selected only
  Volume: 60%
  Detection range: 25 m
  Near pulse interval: 0.5 s
  Far pulse interval: 1.6 s
  In combat
    Enemies
      Mode: Inherit (Selected only)
      Sound: Enemy
      Volume: Default (60%)
      Detection range: Default (25 m)
    ...other categories
  Outside combat
    ...applicable categories, without Enemies
```

The shared Mode offers Disabled, Selected only and Always. Every category defaults to Inherit
and can override the mode with Disabled, Selected only or Always. Category rows summarize the
current mode; inherited choices include the effective shared mode. Both context branches are
always available for configuration, regardless of the current context or nearby objects.

| Effective mode | Scanner selection/review | Repeating pulses |
| --- | --- | --- |
| Disabled | Silent | None |
| Selected only | Immediate positional cue | Scanner-selected object only |
| Always | Immediate positional cue | All eligible nearby objects in the category |

Disabled applies to both scanner cues and repetition. Shared Disabled is a default, so an
explicit category override can still sound. Scanner browsing and speech remain available even
when sounds are disabled. Selection changes, category browsing, direct review and R use the
same category sound, volume and detection range as repeating pulses. Reviewing an object uses
an available voice for that entity and delays its next pulse by its current distance-based interval.
Disappearing targets stop sounding; another object is not silently substituted.

Category volume and range initially show Default with the inherited value. Adjusting the
slider stores a custom value; it remains custom even if it equals the shared value. **Delete**
on either category slider restores inheritance and announces the current default. Changing a
shared value updates inheriting controls in place, preserving the mounted tree and focus.
Pulse timing stays shared. Sound choices are independent for each category and context;
choosing a sound previews it at the category's effective volume.

The former Ctrl+F3 (`SonarToggle`) and Ctrl+F4 (`SonarSelectedOnlyToggle`) actions are retired.
Use the Mode dropdowns in F12. Old saved bindings for those action IDs are inert; unrelated
keyboard bindings are preserved.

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

The listener follows the character, or the navigation cursor when Shift+C selects cursor follow.
East pans right and west left. Pitch has three fixed bands: south is four semitones lower,
aligned is original pitch and north is four semitones higher. Aligned means within two meters
north or south of the listener's east-west line. Pitch does not vary continuously with distance.
Camera rotation does not change the compass. Distance reduces volume and controls the pulse interval
using Grimdark's logarithmic curve with slower endpoints: 0.5 seconds at two meters or closer,
about 0.9 at five meters, 1.2 at ten meters and 1.6 at twenty-five meters or farther. All categories share these timing
endpoints, independently of their detection-range overrides. Range is
measured to object centers, not route length, and applies to scanner cues as well as repetition.
Enemies use the same timing, volume and compass-pitch rules as other categories; there is no
enemy-specific proximity pitch boost or urgency rate. Ordinary category overrides remain available.

Sources have stable entity IDs. Positions and visibility refresh every 100 ms; each pulse snapshots
its pitch, pan and distance gain when it starts. Movement affects subsequent pulses, without
bending or restarting a playing note. Stable ID-derived initial phases stagger arrivals.
Grimdark's scheduler pushes scheduled starts of the same category apart by 40 ms with a bounded
16-pass search. Spacing is best-effort in dense crowds or after frame stalls. Different categories
do not push one another, including when assigned the same cue. Sound tails may overlap, including
successive pulses of one entity: completed voices are reused and extra voices cover actual overlap.
Scanner review remains immediate and postpones that object's next automatic pulse without cutting
off other tails. Short visibility/radius gaps preserve timing for 1.5 seconds; stalls produce at
most one pulse per entity on return, rather than a burst of missed repetitions.

Menus, focus loss, cinematics and changes of listening mode or combat context release old voices
while preserving pending timers. Movement and position refreshes do not reseed timers. World exit,
stage/player replacement and setting changes release voices and reset scheduling.
Combat context uses the native combat-zone handle, independently of whose turn it is.

## Persistence and migration

Preferences live in `BepInEx/config/inkbound.access.cfg`. Shared values use `[Object sonar]`.
Category sections are named, for example, `[Object sonar in combat Enemies]` or
`[Object sonar outside combat Travel]`. Category Mode defaults to `Inherit`; numeric overrides
use `-1` for inheritance. Volume accepts 0-1 and range accepts 1-60 meters. Shared defaults are
SelectedOnly, volume 0.6, range 25, `NearPulseInterval` 0.5 seconds and `FarPulseInterval`
1.6 seconds. Near accepts 0.05-3 seconds and far accepts 0.05-5; the effective far interval is
at least the near interval. Retired `NearPeriod`, `FarPeriod` and fixed `PulseInterval` controls
are removed so their saved values do not override the Grimdark defaults. Explicit values for
the new near/far controls are preserved, except that the preceding stock pair of 0.14/0.8 seconds
upgrades once to the slower 0.5/1.6-second pair. Later deliberate timing changes are preserved.

The one-time migration adopts exploration volume, range and selected-only mode
as shared defaults. Existing combat differences become category overrides; enemy volume is
preserved separately in the combat Enemies category. Enabled categories map to their former
selected-only/all-object behavior, while disabled categories/profiles and silent cues map to
Disabled. A muted selection category maps to Disabled when its old automatic mode was
selected-only. Independent scanner/automatic enable combinations cannot all be represented by
the unified model. Existing new-format values win migration, and reset restores clean inherited
defaults. Old bound sonar sections are retired after migration.

## Verification

Offline settings checks cover the tree structure, applicable contexts, mode inheritance,
matching custom/global values, live defaults, Delete reset, context independence, saved values
and legacy migration. Scheduler checks cover logarithmic cadence, pending-timer preservation
during movement, category staggering, stalls, grace and crowded fields. Muted playback checks
exercise independent overlapping tails, voice reuse and schedule preservation across suspension.
The native audio suite checks the widened pitch bands, their boundaries and snapshot playback.
In-game listening remains unverified.
