# TODO

Recorded after the 2026-10-29 live Weaver encounter. Unchecked items are proposed changes,
not implemented behavior.

## Aiming, spatial information and verbosity

- [ ] Resolve distance/direction origins before adding more spatial readouts. Define a consistent
  policy for player-relative navigation, caster-relative aiming, cursor-centered inspection and
  positional audio. Explicitly identify a totem or other non-player origin when it matters.
  Camera follow must not silently change spoken navigation or cast-range origins. Distinguish
  player-to-cursor distance, native cast range, distance to an area's center and distance to its
  boundary. Preserve native range validation and attack geometry. Audit player, casting-totem,
  grid/polar, cursor-follow and placed-area cases, including switching modes without moving aim.
- [x] Use existing scanner review with Home or `/` for explicit unit aiming, retaining manual
  polar/grid adjustment and resolving attached units by stable ID. Added an aiming-only Valid
  targets category; period/Shift+period keep ordinary enemy review. Separate automatic target
  cycling is not requested. See [targeting](targeting.md).
- [x] Use stable enemy identities across scanner, aiming, forecasts and Events, such as
  Jabber 1 and Jabber 2, including identical enemies entering/leaving the aim area.
  See [enemy names](enemy-names.md); counters reset at combat end.
- [ ] Add an explicit concise spatial overview: nearby enemies with player-relative bearings
  and distances, with the measurement origin named when it differs from the player.
- [ ] Shorten automatic aiming updates to changes such as an added/lost target or newly lethal
  outcome. Keep K as a complete repeat. Avoid repeating unchanged full hit lists on every rotation.
  The 2026-11-03 Mosscloak encounter also reproduced attachment, range, position, hit summary and
  individual preview from one scanner jump, including duplicate kill information.
- [ ] Make automatic speech priorities configurable. Prioritize target changes, lethal outcomes,
  danger warnings and turn-start forecasts; keep detailed damage/status history in Events.
  Assess audible pacing with the user before changing defaults: the autonomous test captured
  speech text with Prism output suppressed.
- [ ] Add a concise native-route risk read before travel. Report endpoint exposure separately
  from hazards crossed en route; account for movement allowance, arena boundaries, player size,
  changing hazards and unknown coverage without declaring an unverified route safe.
- [ ] Investigate travel across newly opened passages. In the 2026-11-03 encounter test, Begin
  Combat was visible but Backspace reported no route from the previous room/connector; ordinary
  walking farther through the passage made the same destination routable. Identify the native
  path-query failure before changing route behavior or promising reachability.
- [x] Include current Shuriken stacks in the Player buffer, resolving the native aspect HUD's
  referenced counter, including zero when absent. Normal stackable Player effects also read
  one stack when the visual HUD hides that numeral. Live buffer fixtures verified these cases.

## Current origin behavior to review

| Readout or behavior | Current reference |
| --- | --- |
| Scanner distance, direction, sorting and Here | Player; object position or nearest zone boundary |
| Combat cursor position when not aiming | Player to cursor |
| Binding aim distance/direction and polar rotation | Native caster (player or casting totem) to cursor; attack bearing uses native effective target |
| Positional audio / sonar distance | Player by default; cursor in exploration and combat when cursor-follow is selected |
| Cursor hazard inspection | Tests coverage at the cursor; this is hypothetical exposure, separate from the actual player's forecast |

Relevant implementation: `WorldModel.Collect`, `Scanner`, `BindingPreview.AimLine`,
`BindingPreview.PolarPositionLine`, `NavigationCursor.AudioCenter`, `SonarSystem`, and `HazardBuffers`.
This table describes existing code; the intended origin policy still needs agreement.

## Live encounter findings

- [ ] Preserve the source name for Blight Pool damage events; observed "dealt 2 damage to FlatArther."
- [ ] Support automatic travel across native room/bridge connections. The battle marker was
  unreachable to automatic routing from the starter room; travel worked after crossing normally.
- [ ] Investigate premature Power Orb arrival: travel stopped about five meters away, Enter
  reported no available object, and closer movement followed by Enter collected it.
- [ ] Name prologue segment portals and normal battle route choices instead of Unnamed object.
- [ ] Review final-kill preview wording: combat cleanup included Creeping Blight and Blight Pool
  in the Kills list alongside the actual last enemy.
