# Object sonar

Object sonar repeats positional sounds for visible nearby scanner objects, in and out of combat.
It has separate combat and exploration profiles, enabled and selected-only by default. NPCs and exits/route choices
automatically sound outside combat and stay silent during combat by default. This implementation uses Inkbound's scanner registries and visibility
filters, with scheduling adapted from the WotR/Grimdark comparison. Exact names, counts and
descriptions remain available through the scanner.

Hazards use the separate [hazard audio](hazard-audio.md) field. Combat areas, telegraphs, ground
gunk, blight and totems do not produce ordinary object-sonar pulses.

## Controls

| Default key | Action ID | Action |
| --- | --- | --- |
| Ctrl+F3 | SonarToggle | Toggle automatic sonar for the current combat/exploration profile |
| Ctrl+F4 | SonarSelectedOnlyToggle | Switch the current profile between all eligible nearby objects and the scanner-selected object |

Both actions apply through Game View; menus take precedence. They ignore key repeats and save
the resulting setting independently for combat and exploration. Announcements identify which
profile changed. Rebind in BepInEx/config/InkboundAccess/InputBindings.json, then restart.
For example: `{"GameActions":{"SonarToggle":{"Key":"F6"}}}`.

Scanner browsing, direct review keys, category/subcategory changes and R also ping the selected
object. These selection pings remain available when automatic sonar or that context's automatic
category is off, unless SelectionPings or the separate selection category is disabled. Thus explicitly
reviewing an NPC or exit during combat can still play one cue. Ctrl+F4 changes the automatic mode
without enabling automatic sonar. In selected-only
mode, select an object with the scanner to start tracking it. Disappearing targets stop sounding;
sonar does not silently replace them with another object.

## Sounds

| Category | Default cue ID | What it covers |
| --- | --- | --- |
| Enemies | UnitsEnemy | Visible enemy units |
| Allies | UnitsAlly | Other player characters |
| Characters | UnitsNeutral | NPC characters and other non-enemy units |
| Rewards | LootChest | Chests, vestige drafts, binding drafts/upgrades and stat rewards |
| Healing | LootSingle | Healing and revival objects |
| Services | Mechanism | Merchants, modifications and services |
| Travel | Transition | Portals and route choices |
| Pickups | LootGeneric | Loose loot, orbs and other pickups |
| Mechanisms | Mechanism | Quest/environment mechanisms |
| Destructibles | LootEnvironment | Breakable objects; enabled by default |
| Other | Unknown | Remaining visible environment objects |

Combat automatic categories default on except Characters (NPCs) and Travel (portals/exits/route choices).
Exploration and selection categories default on, including Destructibles. Selection categories are
independent of both automatic lists. Both contexts default to sounding only the scanner selection;
Ctrl+F4 or the profile's Only the selected object checkbox switches to all eligible objects.

An object belonging to several scanner groups has one sonar cue, using the priority in the
implementation (units, travel, healing, services, rewards, pickups, environment). Hidden/unloaded
objects and loot hidden from the local player are excluded by the shared scanner. Visible
interactables can still sound while temporarily unavailable, matching scanner browsing.
New category coverage can be auditioned by changing its configured cue; no new sound files
were generated for ordinary object sonar.

## Position and timing

The listener follows the character normally, or the navigation cursor when Shift+C selects cursor
follow. East pans right, west left, north raises pitch and south lowers it, using the existing
mod positional mixer. Camera rotation does not change the compass. Distance reduces volume
and increases pulse interval, with logarithmic interpolation from one meter to the detection
radius. Distance does not also alter pitch. Distances here are to object centers, not route length.

Each object has a stable entity ID and an independent playback voice. Several enemies using
UnitsEnemy therefore do not cut each other off. Positions and visibility refresh every 100 ms
from current world registries, without retaining Unity object references. Active voices follow
those refreshed positions and the live listener. Moving objects, despawns and scene changes
cannot leave a source permanently anchored at an old snapshot.

The scheduler seeds new entities at stable ID-derived phases. It spaces actual same-cue starts
by at least 60 ms and serves the oldest overdue entity first, so a dense crowd lengthens the
effective intervals rather than starving some objects. Short visibility/radius gaps preserve
phase for 1.5 seconds. Frame stalls produce no catch-up bursts. These timings are starting
values for listening tests; cue loudness and crowd density still need player feedback.

Menus, focus loss, cinematics, world exit and changes of stage/player/listening mode release
sonar voices and reset scheduling. Entering/leaving combat also releases the old voices and
switches profiles immediately. Combat membership comes from the game's combat-zone handle,
not whether the current turn belongs to the player. Other audio features retain their own voices and settings.

## Configuration

Settings are in BepInEx/config/inkbound.access.cfg. Restart after editing the file.

Automatic settings below exist independently in both [Sonar in combat] and [Sonar out of combat].

| Key in each automatic profile | Default | Meaning |
| --- | --- | --- |
| Enabled | true | Automatic object pulses |
| SelectedOnly | true | Track only the scanner selection |
| Range | 25 | Detection radius in meters (1–60) |
| Volume | 0.6 | Non-enemy volume (0–1) |
| EnemyVolume | 0.6 | Enemy volume (0–1) |
| NearPeriod | 0.5 | Interval at one meter or closer, seconds (0.15–3) |
| FarPeriod | 1.6 | Interval at detection radius, seconds (0.15–5) |

The effective far period is at least the near period. Every category name in the sound table
is a boolean under [Sonar in combat categories] and [Sonar out of combat categories], and a
shared cue ID under [Sonar sounds]. [Sonar] / SelectionPings (default true) and the booleans under
[Sonar selection categories] control manual scanner pings separately. Selection pings use the
current profile's volume and range. Set a sound to
`silent` to mute that category. Unknown cue IDs fall back to the category default. Category
switches affect their own automatic context or manual selection list. The former combined
[Sonar] automatic keys and [Sonar categories] section, if left in an older config file, are no
longer used. If upgrading from the first split-profile build, set Characters and Travel to false
under [Sonar in combat categories] and true under [Sonar out of combat categories]; saved values
take precedence over code defaults. If combat pickups are silent, check Enabled=true and
SelectedOnly=false under [Sonar in combat], plus Pickups=true under its category section.
Existing audio-tag volume, enable,
stop and pause operations also affect the independent voices using that tag.

## Verification

The standalone native audio suite verifies simultaneous same-cue voices, independent position
and volume, release, tag volume/pause/stop/disable, and disposal. The scheduler checks include
log-distance cadence, stable phases, same-cue spacing, frame stalls, grace, resets and a
100-object crowded field in which every object is heard.

Hidden prologue checks found two Inkling Jabbers, Nib & Bin and a route marker, with independent
native voices playing at nonzero volume. Ctrl+F4 reduced the automatic candidate set to one;
Ctrl+F3 removed automatic voices; scanner review still created a selection voice while automatic
sonar was off. Menu and app-focus suspension released voices and resume rebuilt candidates.
No movement, casts or turn advancement were used. Other categories and larger live encounters
still require listening tests. Hazard encounters were not tested as part of this addition.

For the separate profiles, the production category predicate was checked against the live NPC
and route-marker entries. That first check used reversed defaults, corrected after player feedback:
NPCs/exits now default off in combat and on outside combat. Combat
toggle/mode checks left exploration settings unchanged and produced localized combat feedback.
The test did not advance combat to exercise an actual combat-exit transition.

## Remaining ideas

WotR's distinct direct-route, detour and unreachable selection sounds, a serialized sweep option
and a broader interactive sound glossary remain possible follow-ups. They are not implemented.
Grimdark's rejected crowd-volume compression and tiny per-entity pitch variations were not
adopted; its newer stable-ID pulse scheduling informed this implementation.
