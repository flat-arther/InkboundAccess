# Telegraphs and hazards

Ground hazards, including blight pools, lava and combat blight, share `Combat/ThreatZones.cs`
with enemy area telegraphs for sound geometry, cursor readouts, scanner boundaries and hazard
buffers. Active ground controllers qualify from native unit/intent state even when their ordinary
unit viewer is hidden or their intent presentation is None. Dead, despawned, prespawned, suspended,
other-arena and inapplicable-team sources are excluded. Ordinary enemy area attacks retain their
unit visibility checks. Regular intents remain eligible with any presentation flag, including None:
the native area renderer does not use that flag as a visibility gate. Native coverage and dynamic
geometry remain authoritative.

Compact enemy inspection (scanner, cursor placement and K outside aiming) reads direct intent as
`Attacking Alex: 12 damage`, then `applies 2 Poison` on a separate line. Area intent reads only its
shape when it does not affect the character, or `Aura affecting you: 12 damage`, followed by any
status applications, when it does. Damage and applications never join with "and"; multiple status
applications retain their localized comma/and list. Native
wrapper eligibility, conditional graph exits and directly applied visible statuses supply these
estimates; duplicate applications combine by status identity and respect stack/instance limits.
They describe the currently displayed attack, not future status-triggered procs. Full native attack
descriptions and geometry remain in review buffers. Automatic aiming omits this intent block.
Cursor entry into an enemy attack area explicitly says `Cursor in ...`; it does not claim the
character is in that area. Home repeats its target/results while unchanged ground and room text
stays silent; X remains the explicit covering-zone repeat.

Hazard review buffers list eligible affected enemies alongside allies, including sparring
dummies affected by an attack's friendly-team action. Native geometry, team alignment,
target status requirements and caster unlocks determine inclusion. The same entries are
used when reviewing a focused hazard in Scanner or Navigation cursor. These are current
targeting checks, not simulations of future activations or other conditional effects.

Blight Pools are local circles. Lava puddles are separate local hazards whose footprints
depend on the variant, including circles and lines. Creeping Blight spreads inward from the
arena boundary and shrinks the clear ground. Pool readouts use the resolved footprint to
report the shape and dimensions.

Every ring, including Creeping Blight, reads its inner and outer radii, for example
“Radius: 9 meters inner, 11 meters outer.” Both distances are measured from the center.
Equal radii mark a single boundary.

Character coverage uses the same native geometry as cursor inspection. Temporary-zone arrivals
and departures announce in grouped On/Off readouts, including overlapping area attacks, pools,
shrinking danger, helpful/hostile auras and spawn markers. Off retains the source/shape identity
without damage; helpful auras use their native names. Disappearing zones also report Off.
Walking deeper into a banded circle announces On for the added band, with its estimated damage.
Walking outward announces Off for the band you left. The outer band counts as one hazard, and each
deeper band adds a layer. Bands are numbered outward from the caster using the game's distance
and character-radius rules. Damage changes within a band stay silent during movement.
Room/passage location is a separate,
single current environment with no On/Off wording; there is no temporary clear-ground zone.
Loading establishes the initial membership silently. Audio settings and cursor placement do not
disable speech. Space (`BindingReadPreview`) while not aiming reads all character-covered zones
with source, shape, dimensions and directional bearing first, then grouped target results and
the native effect description once. Equal results share names as in aiming; eligible targets
without positive estimated damage read Affected. The same layout is used in hazard buffers,
which can additionally show a distinct applicable At cursor estimate.
This is current native eligibility/coverage, not a future guarantee or proc simulation. See
[Movement](movement.md) for control details; X continues to inspect the cursor.

Damage and visible hostile status additions triggered by using a binding are attributed to their
actual external sources, separately from the binding's outgoing targets. See [targeting.md](targeting.md)
for Enter confirmation and cancellation.

## Team-wide effects and aura coverage

TeamImmediate intents now have scanner entries under Combat and hazards / Team-wide effects.
Their position is the source's position: Home goes to the source, not an invented boundary.
Scanner browsing and the review buffer describe native timing, effect and currently eligible party members.
Target status and caster unlock gates are checked. Unfiltered team targeting says "Cannot evade
by moving"; closest/farthest/random and other filtered selection says "Target selection may vary".
These statements describe native targeting, not a guarantee of damage through immunity or later
action-graph conditions. I/Shift+I report simulated damage in a separate Team-wide attacks group.

During the player turn a newly applicable next-turn team effect announces its source, effect,
timing, eligible targets and positive conditional damage estimate with a centered two-note cue.
Changed announcements are compared by stable source/ability within stage/player/arena/turn.
Unchanged polling and cursor movement stay silent. Cancellation/source removal silently retires
the warning; a returning intent or a new turn can announce again. Menus, cinematics and pending
cursor previews hold delivery. Ctrl+Shift+B and the existing hazard volume/tag settings govern the cue;
speech remains available when hazard audio is disabled. No directional escape tones are generated
for team-wide effects.

`AuraZones` shares native active/removed/unlock/team checks between scanner, cursor, buffers and
sound. Aura zones under Combat and hazards use the nearest circular edge for distance and Home,
including helpful auras. Opposing-team auras applicable to the local player join the hazard field;
same-team auras stay inspectable without danger tones. This classification follows native teams,
not English effect names. The native totem/aura active state is authoritative even if its creator
dies; an actual removed totem or disabled/locked aura disappears on refresh.

Hostile visible status additions from native cast simulation now join damage in Enter confirmation,
with their source and stack count. They do not also appear as outgoing binding recipients.
End-turn simulation includes the same status consequences in I/Shift+I. Repeated records group by
source/status; self effects, other targets and hidden notification statuses are excluded from this
warning path. Helpful/self outcomes retain their existing outgoing readouts. A trigger that creates
a persistent bomb or pool is picked up through that new entity's ordinary intent.

Native previews still omit procs marked `DisallowDuringCombatPreview`; the current extracted data
sets that flag on five procs across three status definitions (Monopoly, RollTheDice and the hidden
enemy-death-stat trinket). The mod preserves those exclusions and never invents their results.
Effects without simulation records or persistent intents cannot be promised by these readouts.

See [hazard-audio.md](hazard-audio.md) for inside exit pulses and outside pulse/tone modes,
reachable-exit guidance, the inside bed, entry/leave cues, controls and geometry limits.

Initial source investigation and first incoming-damage implementation on 2026-10-25.

Incoming reinforcement markers are informational spawn zones, separate from damaging telegraphs.
They appear under Combat and hazards / Incoming spawns, and use B/Shift+B and cursor-zone inspection.
They have no Events log entries. I/Shift+I end with the current pending-spawn count, including zero.
See [Incoming enemy spawns](incoming-spawns.md) for native lifetime, footprint and controls.

## Incoming damage readouts

At the start of each player turn, Events announces the native turn counter (one-based).
The separate incoming forecast then groups predicted damage into direct attacks, area attacks
and other damage such as status effects. I/Shift+I never repeat the turn number; T reads it on demand.
Each nonempty group lists source names and combined damage. The summary ends with total nonzero
losses, for example "-5 shielding. -6 health", and a lethal warning when applicable. Zero-loss
fields, empty groups, source counts and remaining-stat totals are omitted. There is no separate
invented round counter.

| Key | Action ID | Behavior |
| --- | --- | --- |
| I | `IncomingSummary` | Request a fresh current-position end-turn forecast |
| Shift+I | `IncomingDetails` | Grouped per-source damage, with short shapes for area attacks |
| T | `ReadTurn` | Read turn number and active players, or Enemies' turn |
| Ctrl+Space | `WorldEndTurn` | Native End turn / Resume turn flow, including the Will warning |

Shift+I groups damage by source entity and ability/status identity, then reads each contribution:
"Direct attacks: Enemy 1 for 10 damage, Enemy 2 for 5 damage. Area attacks: Cone from Enemy 3
for 8 damage." It does not repeat the summary, shield/health totals, shape dimensions or missed
attack intents. Native damage-type names follow the numbers when available, using the same
`ActionHelper.TryGetDamageTagName` lookup as `MessagingSystem`'s sighted combat log. Mixed types
keep separate amounts. Source names fall back to localized unit definitions. Dodged damage and
damage to other units are excluded. Losses are gross damage reductions, not net changes after healing.

Enemy cursor hover includes direct/zone type, localized ability name, native
shape, the game's own damage estimate against you, and current targeting membership. The estimate
is explicitly conditional on hitting; it is not the aggregate end-turn forecast. The enemy's
dynamic targeting index supplies its current shape. Enemy scanner entries omit telegraph information;
separate Telegraph zones entries under Combat and hazards expose active area intents through B/Shift+B
and category browsing. See [scanner.md](scanner.md) for review controls and nearest-edge jumps.
Outgoing binding previews remain separate.

Direct-attack estimates in enemy buffers, cursor readouts and native attack descriptions
include the same party-size and rank/challenge multiplier as combat resolution. The correction
runs before native rounding and damage reductions. Direct-attack damage does not scale with
distance; distance affects reach. These estimates still inspect current state: I/Shift+I simulate
the turn, so earlier attacks, status changes and other turn effects can change the final result.

A native cone with a 360-degree width and no inner exclusion is announced as Aura by all shape
readouts: it surrounds the attacking unit. An inner exclusion makes it Ring. Totem-centered effects
are Aura. Placed circular
areas remain circles; the native EnemyRadialDistance modes are placed areas despite their internal name.
Narrower cones retain their cone label.

Spoken shape names omit the native "dynamic" prefix. Current dimensions and placement still come
from the owner's targeting parameters. Damage bands are a separate distinction: ScaledRadialDistance
is announced as "Banded circle", meaning a circle with distance-based damage bands. TargetInfo.UseDistanceDamageScaling is true only for
that mode; DamageHelper applies its configured distance-segment multipliers. No separate native
damage-banded aura, cone, line or ring mode was found. Damage bands do not imply a changing radius.

`IncomingThreats` requests a new native turn-phase simulation for every read, even while aiming.
It copies formatted results only after successful `UpdateAdvanceTurnPhaseSimulation` completion,
consumes them in the same frame, and withholds old results across focus/menu pauses. Pending
requests survive temporary native unreadiness and reassert the turn simulation flag, taking one
slot ahead of competing binding simulation work and then restoring that work. Explicit reads say
"Preview updating" after three seconds and keep waiting. Configuration/stage exclusions report
disabled; three simulation failures report unavailable, with retries spaced by one second.
Results from a different turn or position are discarded. Automatic reads wait for
cursor initialization and pending settled feedback, queue behind speech, and occur once per native
player/stage/combat/turn identity. Explicit reads interrupt. No new end-turn confirmation is added.

The native simulation inflates player HP to collect overkill damage and restores final HP afterward.
Per-hit HP differences cancel that temporary offset; the restored final HP supplies lethal detection.
The native combat-preview model remains authoritative, including any limitations of its preview logic.

## How the game presents threats

| Kind | Native representation | Accessibility implication |
| --- | --- | --- |
| Area attack | `AIActionIntentDB` regular intent: ability, target position, timing, retarget behavior | Inspect the attack's actual shape, not just its owner's location |
| Direct attack | Separate direct intent, direct target, range and movement parameters | Say who is being tracked; leaving a drawn area does not necessarily evade it |
| Ground gunk | Units marked `IsGroundGunk`, with ability intents | Read their intent geometry; their unit center is insufficient |
| Combat blight | `IsCombatZoneBlight`; dynamic targeting can describe a ring | Preserve the safe inner region and changing phase |
| Totem aura | Totem data, active aura state, team filter, unlock condition and `AuraRange` | Distinguish helpful effects from harmful ones |

`AIIntentUISystem` consumes native intent-set/clear events and resynchronizes on player-turn
world sync. `WorldUnitController.SetAIIntentUIActive` passes intent data into
`FxTargetingControllerEnemy`. The latter updates source/target positions, range membership,
dynamic targeting, hover emphasis and full-info display. Visibility also depends on player-turn,
unit visibility, movement/interaction state and cinematics. These visual transitions are not
the lifetime of the underlying threat.

`AIActionIntentType` contains `None`, `AlwaysOn`, and `ShowOnHover`. Inspection of
`WorldUnitController.SetAIIntentUIActive` and `FxTargetingControllerEnemy` on 2026-11-08 confirmed
that regular area targeting is initialized and rendered without filtering this field. In particular,
None does not mean that a bomb's ground warning is absent. Source lifecycle, team applicability and
supported geometry still gate the shared threat collection; temporary visual animation gates do not.

## Telegraph coverage audit (2026-11-08)

`script/audit-telegraphs.ps1` reads all 113 extracted AI behavior definitions and resolves their
references against 729 ability definitions, including spawn, phase and opportunity branches.
The current inventory contains 617 ability references across 112 behaviors and 251 distinct abilities.
`-AsJson` includes each reference's branch path for follow-up. These are configuration candidates,
not proof that every branch is reachable or damaging in a live encounter.

| Native mode | AI references | Shared ground-zone handling |
| --- | ---: | --- |
| DirectUnit / DirectUnitIgnoreRange | 14 / 138 | Source inspection and incoming forecast; no ground zone |
| Cone | 54 | Supported, including full-circle bombs |
| StraightLine | 41 | Supported |
| SelfImmediate | 169 | Self action; no ground zone |
| TeamImmediate | 95 | Team selection; no finite ground boundary |
| EnemyRadialDistance | 40 | Supported |
| DynamicTorus | 6 | Supported; inner safe region preserved |
| DynamicStraightLine | 4 | Supported with current targeting parameters |
| RuhnstoneStraightLineTargetLimit | 12 | Added native endpoint resolution in this change |
| ScaledRadialDistance | 44 | Supported, including distance damage bands |

The missing charge mode is shared by Shadow of Ruhnstone's hands, Charger and Quillion (and the
Unbound hand). `TelegraphBoundary` now calls `TargetSelector.FindTargetLimitTargetPosition`, the
same resolver used by the native charge renderer, so its line stops at the first eligible unit or
the arena boundary and refreshes when targeting changes. It is not a maximum-range piercing line.
Native targeting still decides which unit is actually hit; audio describes the resolved current
geometry and does not simulate how moving the listener would change the blocking unit.

The removed None filter could reject 17 distinct next-turn area abilities in the extracted AI
branches. Examples include Bombit's new bombs, Small Bombs, Ruhnstone's fire breath and ground slams,
the ranked guardian beam, Captor's Soulshackle, Scavenger areas, Mimic attacks and Raven's tangling
area. These are covered by the general regular-intent fix, without enemy-name exceptions. Immediate
spawn/phase actions also use None, so the flag alone cannot classify an attack or its danger.

No other unsupported *geometric* mode occurs in those AI references. RadialDistance,
TotemRadialDistance, SkillShot, variable lines, dynamic cones/circles and secondary lines/projectiles
also have geometry branches, although this inventory contains no AI references to them. Bounce and
spread are explicitly player-only native modes. None, PathDistance, unit selection and self/team
selection do not describe an ordinary finite enemy ground zone.

Coverage after the follow-up implementation above:

- TeamImmediate includes real attacks such as Inkpot's countdown, Inkball, and several arena attacks.
  These have team-wide entries and a separate warning, without a fabricated local boundary or
  escape-direction sound. Native source details and I/Shift+I expose their consequences.
- Totem auras now have scanner boundaries and opposing-team hazard audio, sharing native
  activation/team/unlock checks with cursor inspection and review buffers.
- Status ticks, retaliation and other triggered actions without a persistent area intent cannot be
  discovered by enumerating intents. Incoming simulation and binding consequences handle their
  resulting damage and visible hostile status additions; the zone list is not a list of every
  possible damage source. Native preview exclusions remain in force.
- Visibility/lifecycle/team checks still deliberately exclude hidden ordinary units, inactive
  sources, other arenas and inapplicable actions. Geometry audio does not evaluate every status
  immunity or action-wrapper eligibility condition. Cursor membership combines native targeting
  with the same character-sized geometric footprint; temporary invulnerability cannot make
  an overlapping marked zone announce clear ground.

`script/test-hazards-telegraphs.ps1` checks the installed mod with actual native world objects,
without launching the game. Checks cover charge blocking, the arena fence, retargeting,
invulnerable blockers, ordinary lines, full-circle geometry, all three regular presentation flags,
despawn exclusion, team action filters, aura lifetime/radius/applicability and triggered status
attribution. `test-native.ps1` passed 181,464 footprint comparisons (12 near-boundary
rounding differences excluded). Real boss/bomb encounters and audible behavior remain unverified.

`FxTargetingControllerGunk` drives growth phases from the unit's dynamic targeting index and
uses `TargetSelector.ContainsTarget` to update its in-range animation and optional FMOD cue.
`BlightHelper.UnitIsInGroundGunk` uses the same targeting operation. Extracted definitions
include small/medium/large gunk, short/long-duration variants, toxin gunk and combat-zone variants.
Do not derive duration or damage from those asset names.

`TargetSelector.ContainsTarget` implements native team/status rules and shape-specific overlap.
It usually considers the target unit's targeting radius, but `DynamicTorus` explicitly tests
center distance between the current inner and outer radii. Preserve these differences.
Dynamic cones/lines/radial attacks also depend on phase and native arc calculations.

Direct intents contain maximum range, range without moving, preferred distance and permission
to move to reach a target. `AIIntentUISystemHelper.HasPredictedDirectTargetInRange` checks the
actual direct target as well as distance. A range circle alone cannot predict the enemy turn.
Regular intents can be fixed or aim at an attacker on hit; native code also retargets/translates
intents. Recompute after those changes rather than treating the first telegraph as permanent.

`CombatPreviewSystem.UpdateAdvanceTurnPhaseSimulation` simulates through `EndEnemyTurn` and
resolves the combat-preview action stack. Its turn-phase world/changes are the best available
source for aggregate incoming damage, shields, healing and lethal outcomes. They are separate
from the binding simulation already copied by `BindingPreview`.

Totem aura application in `TotemHelper` checks active/unlocked auras, team alignment and
distance minus unit targeting radius against `AuraRange`. Existing enter/exit and aura-added/
removed ECS events can drive updates without treating every aura as a hazard.

## World navigation coverage

`WorldModel` lists visible gunk/blight units under Combat and hazards. Their scanner positions
are entity centers. `NavigationCursor` excludes ground zones from object hover; `Combat/CursorZones`
reads their actual coverage separately before the object readout. Automatic travel follows the
navmesh without hazard avoidance. `BindingPreview` reports the
selected binding's effects; `IncomingThreats` handles the incoming enemy turn separately.
`HazardAudioSystem` offers outside pulse/tone modes and inside reachable-exit pulses for the combined hit
footprint. Outside sizzles and inside reachable-exit pulses plus a low bed are the defaults. Native shape-specific rules account for the
local player's targeting radius. Cursor membership and incoming forecasts remain separate.

### Settled cursor inspection

All combat implementation lives under `src/Combat/`. `BindingPreview`'s existing settled-revision
reader prepends `CursorZones.Read()` before position, outgoing targets and hovered objects, including
when aiming. `ZoneTransitions` tracks each source/ability independently: entry reads source, short
shape and damage; staying inside is silent unless damage changes (including scaling damage bands).
Banded circles read the current band number and estimated damage at the settled cursor. Shift+Space
at the character and Shift+Z at the cursor find the nearest reachable drop in hazard layers and
include the current band and total number of bands.
Detailed geometry and Shift+I use the same "Banded circle" name.
All these names and dimension templates come from `Combat/ZoneShapeText.cs`, also used by binding,
scanner, hazard-buffer and enemy-attack readouts. Dynamic arena percentages are resolved through
native world geometry before being described as meters.
Leaving one overlapping zone announces its source/shape followed by “out” while another remains. Entering clear
ground within the native arena fence says "Clear ground"; outside the fence it
does not. This describes the character's targeting footprint placed at the cursor, while I/Shift+I
forecast the character's current position.
Direct attacks, other damage sources and enemy movement can still produce incoming damage.
Combat blight uses its native ring membership. The scanner, cursor and hazard buffer use the
controller's localized name, usually "Creeping Blight". Cursor entry also reads damage. X repeats
all covering zones through the same reader. Direct attacks have no ground zone and are excluded. Native
intent visibility filters ordinary attacks; gunk/blight controllers display zones independently
of the intent visibility enum. Sources must be visible, alive and in the player's combat zone.

The reader copies the predicted world and moves only the copied player's board position to the
cursor. Membership combines the native `TargetSelector` hit check with the character-sized
footprint shared by hazard audio and scanner coverage. The geometric check prevents temporary
invulnerability from announcing clear ground inside a marked zone; the native check retains
fixed-point hit decisions at edges. Dynamic phases and native ring holes remain intact.
Damage uses native action collection against the copied player;
each action's native damage tag accompanies its amount. The native tooltip collector supplies a
null mutable world, which otherwise bypasses `DamageHelper.CalculateDistanceScalingMultiplier`.
A scoped `DamageHelper.GetDamage` prefix supplies the isolated copy only while collecting cursor
damage, restoring the scope in `finally`; live combat calculations are unaffected. This preserves
native distance segments, rounding and damage reduction order rather than scaling a final total.

Active unlocked totem auras affecting the player at the cursor read the totem and aura names,
using native range/radius and alignment rules. They do not invent damage for non-damage effects.
This inspects a hypothetical character position, not an end-turn simulation or a safe-route guarantee.
Hostile aura overlap suppresses the clear-combat-area fallback; helpful auras remain informational.
Scanner zone coverage uses the same character-sized footprint, while distance/Home still use
drawn boundary points. Membership resets on combat
exit and stage/player/arena changes. A settled stationary cursor polls at 250 ms intervals for
changing threat coverage, with reads suspended outside the player's active turn. Failed intent
checks withhold the transition update rather than announcing clear ground from incomplete data.

Cursor direction/distance announces separately first. While valid aim awaits an enabled preview,
hazard and hovered-object inspection waits so outgoing binding results precede hazard zones,
followed by hovered-object details. Zone disappearance has no named "out" readout: target in/out wording
belongs to binding recipients. The clear-ground fallback still announces when the final danger
disappears inside the arena. Home and / repeat all current covering zones even if unchanged.

Verification for this addition: direct build/install passed with zero warnings/errors. No game
was launched, because the user requested manual testing and the current save is outside combat.
`tests/Combat/CombatChecks.csproj` passed 23 standalone transition checks covering overlap entries,
partial exits, damage-band changes, blight, clear ground, auras, repeat, arena boundaries and context
resets. Native geometry, banded circles, dynamic hazards, auras and the scoped runtime patch still
need encounter testing.

## Further work proposed by the investigation

The incoming readouts and settled cursor inspection above implement part of the navigation proposal
below. Scanner area-intent entries are now available; remaining work includes movement warnings, audio and route advice;
its original forecast step is now supplied by `IncomingThreats`.

1. **Build one threat model and native membership checks.** Add `ThreatModel` and
   `ThreatGeometry` under `src/Exploration/`. Snapshot owner, ability/intent identity, timing,
   target, shape, dynamic phase, presentation eligibility and current local-player membership.
   Refresh from native intent, lifecycle, turn-sync and aura events; evaluate position-sensitive
   membership on the game thread via `Ticker`. Keep authoritative and movement-predicted state
   explicit and internally consistent. Clear on area/player changes, death and combat exit.
   Reuse native containment for the actual player. For hypothetical cursor positions, evaluate
   an isolated world copy with the local player's radius/team/status intact; never move the
   live player to test a point. Validate this approach before optimizing shape math.

2. **Make threats inspectable.** Add incoming-attack entries to Combat and hazards, without
   duplicating existing gunk entries. Read source, localized ability name, timing, geometry,
   tracking target and whether it covers you. Extend settled cursor/K feedback with all covering
   threats, including empty ground. Label hypothetical membership as "At cursor". Preserve the
   existing binding hit/kill readout and append threat feedback through the same settled reader.
   Use a meaningful shape reference for Home and report boundaries separately from center distance.
   Ground-threat Home placement must remain inspection, never automatically walk into the hazard.

3. **Add concise player warnings and optional audio.** At player-turn start, summarize covering
   attacks and tracked attacks. During movement, announce entry, exit, new overlapping sources,
   retargeting and growth that changes exposure. Deduplicate by threat identity and membership;
   avoid frame-by-frame speech and repeated boundary chatter. Use "Clear of marked areas" rather
   than promising safety from direct attacks or status effects. Keep player danger anchored to
   the player even when the audio listener/camera follows the cursor. Use `Plugin.Audio` and
   `HazardZone` initially; serialize/prioritize pulses because the manager owns one sound per cue
   ID. Provide independently configurable automatic speech and cue volume/rate.

4. **Expose a fresh end-turn forecast.** Copy completed native turn simulations, following
   `BindingPreview`'s snapshot/invalidation pattern. Match player, stage, turn, world revision,
   position, intents and relevant effects; reject stale results. Offer a remappable explicit
   read action and a settled current-position forecast: damage, shields/HP remaining and lethal
   outcomes. Use simulated state changes for attribution where available. Per-intent damage
   estimates are useful details, but summing them misses ordering, shields, status effects and
   enemy movement. Do not label hypothetical cursor exposure as a simulated end-turn outcome.
   Space ends the turn; no new confirmation dialog is proposed.

5. **Add route advice after coverage is trustworthy.** First report threat intersections along
   the actual native route, including safe endpoints reached through dangerous ground. Later
   offer opt-in alternate routes or nearby clear-position suggestions, constrained by navmesh,
   movement allowance and combat boundaries. Account for player size and ring holes. Distinguish
   delayed attack exposure from effects triggered while crossing. Revalidate changing hazards;
   an unknown shape or tracked attack must not be reported as a safe route.

All mod-authored speech belongs in localization. Inspection should use the shared widget/focus
system where applicable. Harmony hooks must target methods on their declaring types, catch risky
postfix failures and log through `Plugin.Log`. Preserve startup order and dispose feature state
through `Ticker`.

## Verification

`script/probes/VerifyIncomingThreats.cs` uses copied worlds to verify direct/zone/status
attribution, separate HP/shield losses, dodged and other-target exclusions, lethal final stats,
localization and the three input bindings. It does not cast or advance a live turn.

Hidden prologue gameplay checks verified automatic native turn announcements, I/Shift+I,
enemy scanner/hover output, Space advancing to the next turn, and reading incoming damage while
aiming a binding. The existing binding-preview probe passed its 729-definition shape survey and
copied-world outcome checks in grid mode. It assumes grid aiming and fails its exact string check
if run in polar mode; the player's polar preference was restored after checking it.

## Remaining encounter coverage and navigation work

Before implementing geometry optimizations, add copied-world probes comparing player/cursor
membership against native targeting for circles, lines, cones, rings, dynamic phases, team and
status filters, targeting-radius boundaries, overlapping hazards and direct-target changes.
Check aura activation/unlock and helpful/harmful classification separately.

Then build/install with `deploy.ps1` and verify real encounters through the hidden debug
bridge: moving into/out of telegraphs, gunk growth, retarget-on-hit, killing the source, enemy
movement, blight's inner boundary, turn transitions and overlapping effects. Verify stale
forecasts are withheld, speech settles once, menus/focus loss suspend automatic output, and
cursor-follow does not redirect player warnings. Inspect both game logs and stop the game afterward.

Still requiring runtime evidence: exact prefab colors/animations and hover behavior; which
definition variants use each presentation mode; when each hazard applies damage/status effects;
native turn-preview freshness while moving or aiming; and whether copied-world position tests
need additional spatial-state updates. The live checks above cover the prologue's direct attacks;
real gunk, blight, totem, multiplayer and mixed status-effect encounters still need coverage.
