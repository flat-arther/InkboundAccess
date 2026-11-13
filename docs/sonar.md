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
its existing entity voice and delays its next pulse by a full interval to avoid a doubled cue.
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
| Travel | Transition | Portals, route choices and passage zones |
| Pickups | LootGeneric | Loose loot, orbs and other pickups |
| Mechanisms | Mechanism | Quest/environment mechanisms |
| Destructibles | LootEnvironment | Breakable objects |
| Other | Unknown | Remaining visible environment objects |

Enemies has no exploration settings and cannot emit sonar in that context. Other categories
can be represented by visible scanner objects in either context. Native visibility and the
shared scanner filters remain authoritative. Objects in several groups use one cue, with
priority units, travel, healing, services, rewards, pickups, then environment.
Room zones remain silent. Passage zones use their nearest navigation-boundary point for audio.
Hazards, telegraphs, ground gunk, blight, totems and combat areas use separate
[hazard audio](hazard-audio.md), not ordinary object sonar.

## Position and timing

The listener follows the character, or the navigation cursor when Shift+C selects cursor follow.
East pans right, west left, north raises pitch and south lowers it. Camera rotation does not
change the compass. Distance reduces volume and increases pulse interval logarithmically from
one meter to the category's effective detection range; it does not also alter pitch. Range is
measured to object centers, not route length, and applies to scanner cues as well as repetition.

Sources have stable entity IDs and independent voices, even when they share a sound. Positions
and visibility refresh every 100 ms. Stable ID-derived initial phases and at least 60 ms between
same-cue starts prevent a dense crowd from sounding simultaneously. The oldest overdue source
runs first. Short visibility/radius gaps preserve phase for 1.5 seconds; stalls do not cause
catch-up bursts. The effective far interval is at least the near interval.

Menus, focus loss, cinematics, world exit and changes of stage, player, listening mode or combat
context release old voices and scheduling. Setting changes also release obsolete voices.
Combat context uses the native combat-zone handle, independently of whose turn it is.

## Persistence and migration

Preferences live in `BepInEx/config/inkbound.access.cfg`. Shared values use `[Object sonar]`.
Category sections are named, for example, `[Object sonar in combat Enemies]` or
`[Object sonar outside combat Travel]`. Category Mode defaults to `Inherit`; numeric overrides
use `-1` for inheritance. Volume accepts 0-1 and range accepts 1-60 meters. Shared defaults are
SelectedOnly, volume 0.6, range 25, near interval 0.5 and far interval 1.6 seconds.

The one-time migration adopts exploration volume, range, pulse timing and selected-only mode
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
and legacy migration. Scheduler checks cover category-specific range/cadence and scanner-review
pulse postponement, alongside stable phases, same-cue spacing, stalls, grace and crowded fields.
The native audio suite separately covers independent positional voices. The revised settings
have not yet had an in-game listening test.
