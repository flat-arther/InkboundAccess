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

F12 > Audio cues > Hazard audio has independent Outside danger guidance and Inside danger
guidance dropdowns. Each offers Directional pulse, Four tones and Off. Defaults follow Grimdark:
outside sizzles, inside exit pulses and an enabled low, wide inside-danger bed. Choosing Off for
guidance leaves the independently controlled bed and entry/leave cues available. Overall hazard,
directional guidance and inside-bed volumes are separate. Settings apply immediately and persist;
existing saved range and volume preferences take precedence over new defaults.

Ctrl+F2 toggles the whole feature (`HazardAudioToggle`). Accessible menus take precedence.
Rebind through F12 > Controls or `BepInEx/config/InkboundAccess/InputBindings.json`.
No new shortcut is introduced. The F12 Audio glossary previews both tone banks, the bed and
the pointer with descriptions of their meanings.

The listening position follows the same character/cursor choice as the camera.
Shift+C switches that choice; aiming automatically follows the cursor by default,
as configured under Navigation > Follow cursor while aiming. In cursor mode, an exit route begins at the hypothetical cursor location, but
destinations must still fit the character's current movement region and arena. An out-of-budget
or off-mesh cursor does not receive reachable-exit pulses.

## Outside danger

Four tones uses Grimdark's unchanged rough directional sizzles: higher north, lower south,
east right and west left. Louder means a nearer danger boundary. Each direction checks three
lanes, spaced 0.5 meters apart. The nearest hazard in any lane wins, with squared proximity
gain. Analytic shape crossings detect thin hazards without fixed-step marching. Native navmesh
and player-sized collision checks prevent warnings through obstacles. Outside warnings do not
depend on available movement; danger beyond this turn's movement radius still matters.

Directional pulse retains the previous single positional `HazardZone` stream from the nearest
danger boundary. It repeats faster and louder near the edge; ring holes pulse toward their inner
boundary. It describes geometric proximity and does not validate a walking route to the hazard.
Only one combined pulse stream plays, regardless of source count. No outside guidance plays
beyond the configured detection range.

## Inside danger

Directional pulse surveys the walkable region within 15 meters on a fixed one-meter grid,
searching through danger to clear ground and grouping connected clear samples into areas.
Up to four areas are sounded per round, with a longer pause after the last pulse. Each area's
entry favors the shorter crossing through danger. Shared cells preserve area identity; the old
entry stays within one meter of the best crossing, and another area overtakes its predecessor
only when more than two meters nearer. This limits bearing and ordering changes while moving.

The short triangle pointer has a 440 Hz base with compass pitch spanning 220 Hz south to 880 Hz
north. East/west controls pan independently of distance. Playback resampling changes its
90 ms base duration with pitch. The cue points along the first visible portion of the route,
so a destination around a wall initially points toward its corner. Routes use the native navmesh,
collision body radius, collision filters, arena fence and maximum movement radius around the
turn's movement anchor. Movement locks suppress exit pointers. Trigger volumes do not block routes.
The route is checked again before each pulse. No destination means no pointer; the bed can still
indicate danger. No movement or resources are committed by these read-only queries.

Four tones uses a separate hollow, gently warbling bank, keeping the same compass pitch bands
and panning as the outside sizzles. Quieter means nearer reachable clear ground along that compass
ray; louder means danger extends farther. The first genuinely clear interval must leave **all**
included shapes. Overlapping and touching zones have no internal exit. A blocked straight route,
an exit beyond movement/arena limits, or no exit within range gives maximum strength. The small
level floor preserves inside feedback beside an edge. These are straight cardinal measurements;
the pulse mode can instead guide around corners and toward diagonal exits.

The independent bed uses Grimdark's two decorrelated 260 Hz low sizzles, at pan -0.5 and +0.5.
It remains the same in either guidance mode, with a default relative volume of 45 percent.
The inside warbles and outside sizzles remain distinguishable when the bed is disabled.

## Transitions and suspension

`HazardEnter` plays on entering the union, including first activation inside it. `HazardLeave`
plays only after leaving every included zone. Internal overlap boundaries do not play transitions;
source removal and geometry changes can change membership. Starting on clear ground does not play
leave. The files remain `hazard_enter.wav` and `hazard_leave.wav`.

Menus, focus loss, cinematics, combat exit, death and the end of the player's turn silence feedback
and retire exit search state. Stage, player, arena, turn, listening-mode and settings changes start
a fresh context. They do not generate a false leave. Sounds never interrupt speech. All 15 hazard
cues, including the centered `TeamThreat` cue, share the `hazard` tag and master audio controls.
Team-wide warnings retain their two-note cue, do not offer escape directions and follow overall
hazard Enabled/Volume preferences independently of the guidance mode.

## Prologue explanation

The second-combat Area attacks dialog introduces these sounds in separate readable
rows. It describes the configured outside and inside guidance modes, the enabled
or disabled continuous inside sound, and the whole-feature disabled state. It also
explains entry/leave cues for combined coverage, character/cursor following and the
lack of an exit pulse when no reachable clear area is found. Existing Shift+C and
Ctrl+F2 controls and the F12 Audio glossary are included. No sound is automatically
previewed over the explanation, and there is no required audio exercise.
## Saved configuration

Values live under `[Hazard audio]` in `BepInEx/config/inkbound.access.cfg`:

| Setting | Fresh default | Meaning |
| --- | --- | --- |
| Enabled | true | Whole feature, including transitions and bed |
| GroundHazards | true | Include ground gunk/blight |
| OutsideMode | Tones | Disabled, Pulse or Tones outside danger |
| InsideMode | Pulse | Disabled, Pulse or Tones inside danger |
| InsideBed | true | Independent inside indication |
| Range | 10 | Outside detection and cardinal inside clearance, meters (0.5–40) |
| Volume | 1 | Overall hazard level (0–1) |
| GuidanceVolume | 1 | Relative tone/pulse level (0–1); exit pointers also use a 0.7 trim |
| BedVolume | 0.45 | Relative inside-bed level (0–1) |
| ExitPulsePeriod | 0.2 | Seconds between pointers within a round |
| ExitRoundGap | 0.35 | Additional seconds after the final pointer |
| NearPeriod | 0.3 | Outside pulse interval near the danger boundary |
| FarPeriod | 1.2 | Outside pulse interval at maximum range |

The far interval is clamped to at least the near interval. Exit search radius, grid spacing,
four-area cap, pan spread and hysteresis are fixed defaults following Grimdark.
The fresh range/volume defaults do not overwrite existing saved values.

## Geometry and limitations

The existing analytic union preserves circles, rings, sectors and rounded strips, including native
player-radius targeting rules and center-only shrinking-blight rings. `HazardField.EntryDistance`
also supplies outside approach lanes and rejects thin hazard crossings when connecting clear cells.
Searches run every 250 ms, or before a due pulse after listener movement. Field membership and
tones refresh at the game's 50 ms simulation interval. Only copied points and grid identities
persist between searches; native services and bodies are resolved in a short-lived query scope.
One native navigation query per mesh is reused within that scope and disposed at the end of the
tick, avoiding per-cell creation/destruction without retaining queries across frames.

`HazardNavigation` collects collision candidates with a containing-circle query and calls native
shape sweep helpers directly. This avoids the native AABB sweep's rejection of exactly horizontal
or vertical rays without modifying game collision code or moving bodies.

The bounded one-meter exit survey can miss small clear pockets or narrow navigable connections,
and distances rank sampled crossing routes rather than exact optimal paths. Clear samples never
connect across an analytically detected intervening hazard. Exit guidance checks current positions
and locks; it cannot guarantee against moving enemies, future growth or changing blockers.
Target-limited charges still resolve blockers at current world positions, rather than simulating
every possible player location. Fixed-point rounding can differ slightly at exact boundaries.

Outside all marked zones does not mean no incoming damage: direct attacks, status effects and
future phases remain separate. Use X for cursor details and I/Alt+I for the native incoming forecast.
See [telegraphs and hazards](telegraphs-hazards.md) for eligibility and coverage details.

## Verification

`dotnet run --no-restore --project tests/Hazards/HazardChecks.csproj` covers analytic unions,
player footprints, approach boundaries, connected clear areas, overlapping sources, blocked/bent
routes, movement restrictions, entry/order stability and thin separating hazards.
`tests/Hazards/test-navigation.ps1` exercises the installed production navigation adapter against
real native collision bodies and a controlled navigation surface without launching Unity.
`scripts/test-mod-settings.ps1` checks mode defaults, independent controls, localized values,
percentage/time formatting and reset registration. The muted audio backend suite loads every
catalog file. `scripts/probes/VerifyHazardAudio.cs` can check all hazard cues at hidden startup.
Live encounter transitions, native navmesh search cost and perceptual mixing still need an in-game
listening pass; the new banks have not yet been auditioned in combat.
