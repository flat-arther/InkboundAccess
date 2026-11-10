# Hazard audio

Ground hazard eligibility uses the shared `ThreatZones` filter, including active blight/lava
controllers with hidden unit viewers or unshown intents. These sources also supply cursor
inspection, scanner boundaries and hazard buffers. Audio converts their drawn shapes into
footprints that account for the local player's targeting radius.

Hazard audio describes the combined hit footprint of visible enemy area telegraphs and, by default,
ground gunk and combat blight, plus active opposing-team auras applicable to the player, during
the local player's active combat turn. Direct attacks have
no ground footprint and are excluded. Helpful totem auras are not hazards in this field.

## Clear ground: pulse

When the listening position is outside every included zone, one positional `HazardZone` pulse
comes from the nearest danger boundary, rather than an enemy or zone center. It repeats faster
near the edge and slower farther away, using logarithmic distance interpolation. Distance also
reduces volume. Nothing pulses beyond the configured range. Ring holes count as clear ground:
from inside a hole the pulse comes from the ring's inner edge.

There is one pulse stream for the combined field, not one per enemy. More specific source,
shape and damage details remain available through scanner browsing, cursor inspection/X, I and Alt+I.

## Inside danger: directional tones

Hazard pulses stop while the listening position is inside any included zone. Four continuous
tones describe distance to clear ground north, south, east and west. East pans right, west left,
and north/south are centered with distinct pitches. These use Grimdark's directional sizzle bank
at its original pitch, with independent playback, volume and enable state. Its rough texture
distinguishes it from wall tones. The copied bank is already level-balanced, so it does not use
the old wall bank's per-direction gain boosts.

For each direction, the field finds the first stretch of ground outside **all** included shapes.
Overlapping and touching zones behave as one zone: crossing into another constituent does not
count as reaching clear ground. This includes chains of circles, strips, cones and rings.
Gaps remain clear only if the player's center fits between the hit footprints; a drawn gap
narrower than the player's diameter can disappear. The calculation does not march in fixed steps.
An isolated point of contact is not a stretch of clear ground.

Tones grow stronger where danger extends farther, and quieter toward a nearby exit. A small
level floor preserves feedback beside an edge. Maximum strength means danger continues at
least to the configured range; it does not promise an exit at that distance. There are at most
four tones regardless of source count. Loudness describes clearance, not damage or overlap count.
There is no single nearest-exit pointer.

The field follows the existing audio center: character normally, combat cursor when Shift+C
selects cursor follow. Walking the character or moving the cursor explores specific boundaries.
Switching the listening mode starts a fresh feedback context.

## Enter and leave

The former Up/Down sounds are now `hazard/hazard_enter.wav` (`HazardEnter`) and
`hazard/hazard_leave.wav` (`HazardLeave`); their audio content is unchanged. Enter plays when
entering the combined footprint, including first activation inside danger. Leave plays only
after leaving every included zone. Internal overlap/touching boundaries do not play transitions.
Geometry changes, growth and source removal can also change membership. Starting on clear ground
does not play leave. These cues follow the listening position, including cursor follow.

Menus, focus loss, cinematics, combat exit and the end of the player's turn silence feedback.
Resume, turn, stage, player, arena and listening-mode changes start a fresh membership context;
they do not generate a spurious leave cue. Sounds do not interrupt screen reader speech.

## Controls and configuration

Ctrl+F2 toggles hazard audio (`HazardAudioToggle`). It applies through Game View, with accessible
menus taking precedence. Rebind through `BepInEx/config/InkboundAccess/InputBindings.json`, then
restart. Example: `{"GameActions":{"HazardAudioToggle":{"Key":"F3"}}}`.

Settings live under `[Hazard audio]` in `BepInEx/config/inkbound.access.cfg`:

| Setting | Default | Meaning |
| --- | --- | --- |
| Enabled | true | Enable pulse, tones and transitions |
| GroundHazards | true | Include visible gunk/blight alongside enemy telegraphs |
| Range | 12 | Pulse detection and tone clearance range in meters (0.5–40) |
| Volume | 0.6 | Hazard audio level (0–1), independent of wall tones |
| NearPeriod | 0.3 | Pulse interval near a boundary in seconds (0.15–2) |
| FarPeriod | 1.2 | Pulse interval at maximum range in seconds (0.15–4) |

The far interval is clamped to at least the near interval. These are configuration-file settings,
not controls in the game's Settings screen. Master mod audio volume also applies.

All hazard cues share the singular `hazard` audio tag: the four directional loops, entry, leave
and the outside `HazardZone` pulse. Files live in `assets/audio/hazard/`, with the four unchanged
Grimdark files in `sizzle/north.wav`, `sizzle/south.wav`, `sizzle/east.wav` and `sizzle/west.wav`.
The pulse is `hazard-zone.wav` at the tag root. Tag volume, enable, stop and pause apply to all
seven sounds together. These replace the initial octave-lowered wall tone copies.

## Geometry and limits

`TelegraphBoundary.TryShape` supplies the same native drawn dimensions used for scanner boundaries:
current placement, dynamic targeting parameters, caster/totem origin, circles, rings, cones and
strips. `HazardFootprint` converts these into player-center hit regions before `HazardField`
unions them for membership and directional exits. Circles expand by the player's targeting
radius. Lines expand with rounded corners, matching native rectangle/circle overlap. Native
cones shift their radial limits and test overlap against their two side segments; their inner
exclusion is not a generic inward expansion. Dynamic cones preserve the game's separate body
and side-segment ranges. DynamicTorus (shrinking blight) retains center-only ring membership.
Analytic circle
and segment crossings split each ray into intervals; containment rejects internal edges. State
is read on the game thread every simulation interval (50 ms), without moving the player,
spending resources or requesting combat simulations.

Only visible, alive, active ordinary sources in the player's arena qualify; gunk/blight can qualify
independently of unit-viewer visibility. Regular intent presentation None is accepted, matching the
native area renderer (including newly spawned bombs). Target and action team
alignment must include the player. Unknown/non-geometric modes have no audio footprint.
Exceptions suspend hazard audio and log rather than announce a false leave.

Target-limited charges (Ruhnstone hands, Charger and Quillion) use the native first-unit/arena
endpoint resolver. Team-wide actions have no footprint in this field. Active hostile aura circles
do join the field, expanded by the player's targeting radius; friendly auras do not. See the
[telegraph coverage audit](telegraphs-hazards.md#telegraph-coverage-audit-2026-11-08) for scope and
remaining cases. Charge blockers are resolved at the current world positions, not simulated at
each possible listener position along an escape ray.

Team-wide effects use a centered two-note `TeamThreat` cue with a fresh or changed next-turn
warning. It shares the existing hazard Enabled/Volume settings and tag controls, and does not
suggest an escape direction. Cancellation is silent. Scanner and incoming readouts remain
available when audio is disabled. No additional key binding is introduced.

This is a geometric hit footprint for the local player's radius at the listening point, not an
incoming-damage forecast. Double-precision geometry can differ slightly at exact boundaries from
the game's fixed-point targeting. Status immunity, direct attacks, enemy movement, growth and
future attack phases can change actual exposure. Cursor speech uses native targeting on a copied
player at the cursor; I/Alt+I forecast the character's current position. "Outside marked zones at
cursor" does not promise that the character will take no damage. Wall
tones independently describe obstacles; hazard tones do not check navmesh reachability, movement
allowance or arena limits. Use X and the native incoming forecast for exact details.

## Verification

`dotnet run --no-restore --project tests/Hazards/HazardChecks.csproj` passes 59 geometry checks,
including player-radius pool edges, rounded line corners, body-sized gaps, overlaps, native cone
inner exclusions and unchanged shrinking-blight rings. `tests/Hazards/test-native.ps1` compares
the footprint against the installed game's actual cone and rectangle targeting helpers without
launching Inkbound. It requires .NET 10 and the .NET Framework targeting pack used by diagnostic
compilation. It passed 181,464 comparisons across radii, cone widths, inner ranges and rotated
lines; 12 samples within 0.01 m of a boundary differed because of fixed-point rounding and were
excluded. Dynamic cone integration and live encounter transitions still require runtime checks.

`tests/Hazards/HazardChecks.csproj` runs 38 production geometry checks without Unity: overlapping
and touching chains, source-order independence, narrow gaps, ring holes, filled holes, cones,
rotated strips, boundary-collinear rays, range limits, nearest-edge pulses and 100 overlapping
telegraphs. Live mixed encounters still need checks for dynamic gunk/blight, retargeting, source
death, team filtering and the perceptual distinction between wall and hazard tones.

The hidden startup smoke probe `scripts/probes/VerifyHazardAudio.cs` confirmed all seven relevant
cues load, remain silent in the main menu and register the Ctrl+F2 control. The window remained
hidden. Unity reported `windowFocused=true`, but a Win32 foreground-process check confirmed the
game did not own the real desktop foreground. No live encounter was driven during this change.
