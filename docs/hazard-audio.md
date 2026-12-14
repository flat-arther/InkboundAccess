# Hazard audio

Hazard audio describes the combined hit footprint of enemy area telegraphs, active hostile auras
applicable to the player and, by default, ground gunk and combat blight during the local player's
active combat turn. `ThreatZones` and `AuraZones` share eligibility with cursor inspection,
scanner boundaries and hazard buffers. `HazardFootprint` accounts for the player's targeting
radius using the native overlap rules. Blight Pools and lava puddles with regular
`DirectUnit` ground intents use their native minimum/maximum center-distance range,
without player-radius expansion. Ordinary direct attacks and team-wide effects have no
ground footprint; helpful auras are excluded. These ground warnings describe exposure;
entering a pool does not itself deal damage. Binding use or the enemy phase can activate it.

Cursor zone speech and scanner danger-zone "here" checks use these same character-sized
footprints, rather than checking only whether the cursor's center is inside a drawn zone.
Speech also retains a positive native hit check at the hypothetical cursor position for fixed-point
edge cases. Temporary invulnerability does not make geometric danger coverage disappear.
The ground-gunk/blight audio toggle filters sounds only; cursor speech and arrival checks still
include those zones. Friendly auras and pending spawn markers are informational, not danger.

## Modes and controls

Ctrl+M > Settings > Audio cues > Hazard audio has independent Outside danger guidance and Inside danger
guidance dropdowns. Outside offers Directional pulse, Four tones and Off; inside offers
Nearest clear point, Four-area sweep and Off. Nearest clear point is the fresh default.
Saved Pulse selections retain Four-area sweep; legacy inside Four tones selections fall back to Nearest clear point.
Defaults use:
outside sizzles, inside nearest-point pulses and an enabled low, wide inside-danger bed. Choosing Off for
guidance leaves the independently controlled bed and entry/leave cues available. Overall hazard,
directional guidance and inside-bed volumes are separate. Settings apply immediately and persist;
existing saved range and volume preferences take precedence over new defaults.

Ctrl+F2 toggles the whole feature (`HazardAudioToggle`). Accessible menus take precedence.
Rebind through Ctrl+M > Settings > Controls or `BepInEx/config/InkboundAccess/InputBindings.json`.
No new shortcut is introduced. The Ctrl+M Audio glossary previews the outside tones, the bed and
both pointer variants with descriptions of their meanings.

The listening position follows the same character/cursor choice as the camera.
Shift+C switches that choice; aiming automatically follows the cursor by default,
as configured under Navigation > Follow cursor while aiming. In cursor mode, the exit survey begins at the hypothetical cursor location, but
destinations must still fit the character's current movement region and arena. An out-of-budget
or off-mesh cursor does not receive clear-ground pulses.

## Outside danger

Four tones uses Grimdark's unchanged rough directional sizzles: higher north, lower south,
east right and west left. Louder means a nearer danger boundary. Each direction checks three
lanes, spaced 0.5 meters apart. Side lanes that already start inside danger are excluded so
standing just outside an edge does not produce warnings along or away from that edge.
The nearest hazard ahead in any remaining lane wins, with squared proximity
gain. Analytic shape crossings detect thin hazards without fixed-step marching. Native navmesh
and player-sized collision checks prevent warnings through obstacles. Outside warnings do not
depend on available movement; danger beyond this turn's movement radius still matters.

Directional pulse retains the previous single positional `HazardZone` stream from the nearest
danger boundary. It repeats faster and louder near the edge; ring holes pulse toward their inner
boundary. It describes geometric proximity and does not validate a walking route to the hazard.
Only one combined pulse stream plays, regardless of source count. No outside guidance plays
beyond the configured detection range.

## Inside danger

Nearest clear point repeats toward one closest clear point within 15 meters, respecting on-mesh
point eligibility, the arena and movement radius. It uses analytic hazard boundary crossings
along 128 bearings, includes each shape's nearest boundary bearing, then refines the best angle.
This approximates the nearest eligible point without snapping to the one-meter world grid.
The destination lies just beyond the danger boundary (up to 2 cm, less for narrow clear gaps).
It updates every 250 ms, or before a due pulse after listener movement, and rechecks the
selected point before playback. The default repeat interval is 0.2 seconds; there is no round gap.
The nearest destination may switch when another point becomes closer; it has no sweep ordering
or entry hysteresis. Both modes indicate clear ground, not a guarantee of no incoming damage.

Four-area sweep surveys on-mesh samples within 15 meters on a fixed one-meter grid,
searching through danger to clear ground and grouping connected clear samples into areas.
Up to four areas are sounded per round, with a longer pause after the last pulse. Each area's
entry favors the shorter crossing through danger. Shared cells preserve area identity; the old
entry stays within one meter of the best crossing, and another area overtakes its predecessor
only when more than two meters nearer. This limits bearing and ordering changes while moving.

The short triangle pointer has a 440 Hz base with compass pitch spanning 220 Hz south to 880 Hz
north. East/west controls pan independently of distance. Playback resampling changes its
90 ms base duration with pitch. The cue points straight toward the clear-ground entry, including when obstacles lie between
it and the listener. Inside pointers do not check collision bodies, trace links or follow route
corners. Samples still use the native navmesh, arena fence and maximum movement radius around
the turn's movement anchor. Movement locks suppress exit pointers. The destination is checked
again before each pulse. No destination means no pointer; the bed can still indicate danger.
No movement or resources are committed by these read-only queries.

The pointer adds a short buzzy tail when clear ground is reachable now, but committing
movement at the listening position would leave too little movement to reach any clear exit
within the survey. Both inside guidance modes use this warning. An alternative clear exit
that fits after commitment keeps the ordinary pointer. The comparison uses the current movement
radius around the movement anchor and the reduced radius around the listening position after
native movement commitment (displacement rounded down to tenths of a meter). In cursor mode,
this describes committing at the hypothetical cursor position.

`exit-commit-warning.wav` contains the complete original 90 ms ping, a 5 ms gap and a
prominent 125 ms smooth buzzer tail with 600/908 Hz main oscillators (300/454 Hz at the lowest directional
pitch), ending at 220 ms at base pitch. Warning pulses allow the
full file to finish at the directional pitch, plus a 25 ms gap, even if the configured repeat
interval is shorter. It plays as one sound,
with the same directional pitch, pan and volume as the ordinary pointer. This compares movement
budgets only; it does not simulate binding effects, future hazards or obstacle-free routes.

The independent bed uses Grimdark's two decorrelated 260 Hz low sizzles, at pan -0.5 and +0.5,
with a default relative volume of 40 percent. It remains available when inside guidance is Off.
The bed rises in pitch with the sum of estimated direct damage from covering area attacks, including
enabled ground hazards. It follows the listening position: the character or the navigation cursor.
Banded circles use the native distance bands, damage modifiers and immunity checks at that position.
The estimate uses a separate world copy every 100 ms; it does not move the player or run a turn simulation.

While covered, the bed plays at its configured volume; damage changes pitch rather than volume.
Zero damage keeps the original 260 Hz pitch, 25 damage raises it half an octave to about 370 Hz,
and 50 damage or more is capped at one octave, about 520 Hz. Every 10 damage adds 2.4 semitones.
The cap keeps heavy hits from becoming shrill and much louder than the configured level.
Both sides use the same pitch, preserving the stereo spread. Changes blend over roughly 120 ms
without restarting the loops; leaving danger silences the bed immediately. Exit pointers retain
their separate directional pitch and volume.
Status-only auras and other zones without direct damage retain the base pitch. This is an area
damage estimate per activation, before shield absorption, rather than a whole-turn HP-loss forecast:
it does not include direct attacks, team-wide effects, future status ticks or hypothetical proc chains.

## Transitions and suspension

Ctrl+M > Settings > Audio cues > Hazard audio > Stacked hazard sounds is on by default. Each included hazard
entered queues the existing `HazardEnter` sound; each hazard left queues `HazardLeave`. Sounds are
centered and spaced at least 100 ms apart, waiting for the previous cue to finish (the original
files last about 150 ms at base pitch). Pitch follows the overlap count after each note, rising two semitones per
hazard up to two octaves. The lowest note marks leaving the last hazard onto clear ground.
This count is independent of the bed's estimated-damage pitch. Expanded geometry for one source
counts once; hostile aura effects have independent identities. Helpful auras and team-wide attacks
do not join these transitions; helpful auras have their own chimes (below). The listening position follows the character or navigation cursor,
as it does for guidance.

Each band in a banded circle adds one layer, starting at the outside. Stepping into a deeper
band adds one layer and plays the enter sound. Stepping outward removes one layer and plays the
leave sound. Shift+Space and Shift+Z count these same layers when finding the closest reachable
spot with fewer hazards. Clear-ground guidance looks for a spot outside all layers.

Departures sound before arrivals, so replacing one hazard with another gives a down/up pair even
when the total count stays the same. Unchanged coverage stays silent. Source removal and geometry
changes can trigger departures or arrivals. The queue reconciles current coverage with hazards
already sounded: rapid reversals cancel unheard transitions rather than leaving a stale backlog.
First activation inside danger queues the current hazards; starting on clear ground stays silent.

Disabling Stacked hazard sounds restores `HazardEnter` on entering the combined danger area and
`HazardLeave` only after leaving every included zone. Internal overlap boundaries then stay silent.
Both modes use `hazard_enter.wav` and `hazard_leave.wav`. Entry and leave volume defaults to 100 percent
of overall hazard volume and controls both transition modes independently of guidance and the bed.

Friendly auras covering the listening point play `AuraEnter` (`aura_enter.wav`, a rising G5/C6
bell pair) or `AuraLeave` (`aura_leave.wav`, the falling pair), generated by
`script/generate-aura-audio.ps1`. Each totem counts once, however many of its auras are active.
Chimes wait for queued hazard cues, departures sound first, and a fresh context starts silent.
They use the entry/leave volume and play in either transition mode.

The incoming forecast can use the queued `PlayerTurn` change. Guidance, the inside thrum,
entry/leave sounds, aura chimes and team-wide warnings wait until the end-turn screen receives
the local arena's `PlayerTurn` event and movement, targeting and action execution unlock.
Later binding animations leave guidance running without replaying entry cues. Synchronizing
during an active turn still checks input locks. Synchronizing during setup waits for delivery.

Menus, focus loss, cinematics, combat exit, death and the end of the player's turn silence feedback
and retire exit search state. Stage, player, arena, turn, listening-mode and settings changes start
a fresh context. They do not generate a false leave. Sounds never interrupt speech. All 14 hazard
cues, including both pointers, the entry/leave sounds, the aura chimes and centered `TeamThreat` cue, share the `hazard` tag and master audio controls.
Team-wide warnings retain their two-note cue, do not offer escape directions and follow overall
hazard Enabled/Volume preferences independently of the guidance mode.

## Tutorial

The Hazard audio tutorial opens directly after Area attacks. It describes only the sounds that
are turned on. It always describes the enter and leave sounds, according to Stacked hazard
sounds, then gives the hazard audio key and where to find the Audio glossary. The inside sound is
called a thrum, to keep it distinct from the outside sizzles. If hazard audio is off, the tutorial
says what it's for and gives the key that turns it on. Each description is followed by buttons
that play its sounds. No sound plays automatically, and there is no exercise. See [Tutorials](tutorials.md).

## Saved configuration

Values live under `[Hazard audio]` in `BepInEx/config/inkbound.access.cfg`:

| Setting | Fresh default | Meaning |
| --- | --- | --- |
| Enabled | true | Whole feature, including transitions and bed |
| GroundHazards | true | Include ground gunk/blight |
| OutsideMode | Tones | Disabled, Pulse or Tones outside danger |
| InsideMode | Nearest | Nearest clear point, Pulse (Four-area sweep), or Disabled; saved Tones values become Nearest |
| InsideBed | true | Independent inside indication |
| StackedTransitions | true | Individual pitched entry/leave sounds; false restores combined danger cues |
| TransitionVolume | 1 | Relative entry/leave level for either transition mode (0–1) |
| Range | 15 | Outside detection, meters (0.5–40) |
| Volume | 1 | Overall hazard level (0–1) |
| OutsideGuidanceVolume | 0.5 | Relative outside tone/pulse level (0–1) |
| InsideGuidanceVolume | 1 | Relative inside exit-pointer level (0–1); pointers also use a 0.7 trim |
| BedVolume | 0.4 | Steady relative inside-bed level (0–1); damage changes pitch |
| ExitPulsePeriod | 0.2 | Seconds between pulses in either inside mode |
| ExitRoundGap | 0.35 | Additional seconds after the final Four-area sweep pointer; ignored by Nearest |
| NearPeriod | 0.2 | Outside pulse interval near the danger boundary |
| FarPeriod | 1.2 | Outside pulse interval at maximum range |

The far interval is clamped to at least the near interval. Exit search radius, grid spacing,
four-area cap, pan spread and hysteresis are fixed defaults following Grimdark.
The fresh range/volume defaults do not overwrite existing saved values. A changed value from the
former shared `GuidanceVolume` setting is copied into both guidance volumes once, and the old key
is removed; both keep a full-volume default.

## Geometry and limitations

The existing analytic union preserves circles, rings, sectors and rounded strips, including native
player-radius targeting rules and center-only shrinking-blight rings. `HazardField.EntryDistance`
also supplies outside approach lanes and rejects thin hazard crossings when connecting clear cells.
Charge stopping edges include a small fixed-point precision margin in their hit footprints, so
rounding the native endpoint cannot label a selected victim's touching collision radius as clear.
The margin grows with ray length (about 1–4 mm for ordinary charge distances); drawn scanner
boundaries retain the native endpoint.
Searches run every 250 ms, or before a due pulse after listener movement. Field membership and
tones refresh at the game's 50 ms simulation interval. Only copied points and grid identities
persist between searches; native services and bodies are resolved in a short-lived query scope.
One native navigation query per mesh is reused within that scope and disposed at the end of the
tick, avoiding per-cell creation/destruction without retaining queries across frames.

`HazardNavigation` collects collision candidates with a containing-circle query and calls native
shape sweep helpers directly. This avoids the native AABB sweep's rejection of exactly horizontal
or vertical rays without modifying game collision code or moving bodies.

The Four-area sweep mode's bounded one-meter exit survey can miss small clear pockets or narrow navigable connections,
and distances rank sampled crossing routes rather than exact optimal paths. Clear samples never
connect across an analytically detected intervening hazard. Exit guidance checks current positions
and locks but does not establish a collision-free route. Obstacles, moving enemies and future growth
can still affect movement.
Target-limited charges still resolve blockers at current world positions, rather than simulating
every possible player location. Fixed-point rounding can differ slightly at exact boundaries.

Outside all marked zones does not mean no incoming damage: direct attacks, status effects and
future phases remain separate. Use Z/Shift+Z for cursor details and I/Shift+I for the native incoming forecast.
See [telegraphs and hazards](telegraphs-hazards.md) for eligibility and coverage details.

## Verification

`dotnet run --no-restore --project tests/Hazards/HazardChecks.csproj` covers analytic unions,
player footprints, approach boundaries, connected clear areas, overlapping sources, bent walkable
regions, movement restrictions, entry/order stability and thin separating hazards. Nearest-point
checks cover a fractional southern exit, narrow clear gaps, overlaps, ring holes and point eligibility.
`script/test-hazards-navigation.ps1` exercises the installed production navigation adapter against
real native collision bodies and a controlled navigation surface without launching Unity.
`script/test-mod-settings.ps1` checks mode defaults, independent controls, localized values,
percentage/time formatting and reset registration. The muted audio backend suite loads every
catalog file. `script/probes/VerifyHazardAudio.cs` can check all hazard cues at hidden startup.
Live encounter transitions, native navmesh search cost and perceptual mixing still need an in-game
listening pass; the new banks have not yet been auditioned in combat.
