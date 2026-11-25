# Incoming enemy spawns

Native reinforcement previews create one pending enemy entity per spawn puddle. The enemy body
stays hidden while `IsPreSpawned` is true. `IncomingSpawns` reads those pending units in the
local player's active arena, excluding hidden initial waves, other arenas, friendly units,
dead/despawned/suspended sources and units that have already materialized. Future wave definitions
are not exposed. Enemy types, HP and attack details are not revealed by these generic markers.

## Events log

Real `WorldStateChangeUnitAdded` presentation events produce incoming-spawn facts under the
existing **Combat** and **Enemies** filters. Events in one resolution batch combine into, for
example, **Incoming enemy spawns: 3**. The Events panel retains per-marker intended direction and
distance (to the edge of the arriving enemy's targeting footprint) as detail. The Events buffer and automatic event speech use the short count.

The normal Events log automatic-speech setting controls these announcements. No separate spawn
speech loop or hazard sound is added. Duplicate native notifications for the same entity are
ignored within the stage/player/arena context; resume snapshots do not replay announcements.
The log retains historical notices after a marker becomes an active enemy.

## Incoming readouts

**I** (`IncomingSummary`) ends with **Incoming spawns: N**, including zero. **Alt+I**
(`IncomingDetails`) includes the same final total. The count describes currently revealed pending
markers in the current world, not activated units in the end-turn simulation or all future waves.
It is still supplied when damage simulation is disabled or unavailable. Automatic turn summaries
also include it. A failed or still-updating forecast does not invent damage results.

## Scanner and cursor

- **B / Shift+B** includes markers in Combat and hazards. Category browsing has a dedicated
  **Incoming spawns** subcategory, with one entry per pending entity.
- Entries have stable generic labels such as **Incoming spawn 1**. Removing one marker does not
  renumber the others. Repeated scanner refreshes update the same native marker identity.
- Direction/distance and **Home / /** use the nearest edge of the pending enemy's native targeting
  footprint around its intended position. **End** refreshes that edge. Scanner browsing and the review buffer
  describe it as "Enemy spawn point". This inspection footprint is not a claim about the decorative puddle's exact
  visual radius or a damaging hitbox. Final placement can shift when the game finds valid space.
- Moving the navigation cursor into a footprint announces its spawn zone. **X** repeats covering
  zones. Overlapping markers stay separate, and a covering marker has its own read-only review
  buffer. Marker disappearance is silent rather than an outgoing-target or hazard-leave message.

Spawn zones do not join attack targeting, object interaction, object sonar or the hazard-audio
field. They do not imply damage, collision or an escape direction. When the native entity leaves
prespawn, the marker disappears and ordinary active-enemy inspection takes over.

The native wave path creates enemies without running spawn AI. In the usual previewed reinforcement
flow, their next enemy phase materializes them and prepares subsequent attack intents, leaving a
player turn before those attacks resolve. Summoned units and ground hazards use different spawn
paths; these markers do not make assumptions about those effects.

## Verification

`tests/Hazards/test-telegraphs.ps1` exercises installed production code with isolated native worlds,
including current-arena filtering, hidden initial waves, suspension/death/despawn, marker geometry,
stable labels, materialization, zero totals, final summary placement, resume-event exclusion and
combat completion. `scripts/test-events.ps1` checks grouped distinct-marker counts, filters,
panel-only details and non-replay. Combat transition tests check overlapping non-danger zones,
quiet repeated membership, explicit repeats and silent materialization. No game launch or physical
input is required by these checks; live wave timing and speech pacing still need encounter testing.
