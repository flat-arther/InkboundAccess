# Events log

In the Events log, Alt+E jumps to Entries and Alt+F to Filters.

Tutorial objectives are concise Progression/Self events. They speak according to
the usual output settings and remain in chronological history without special
pinning, replacement or retention. Tutorial text is not copied into Events; reread it in
[Help](help.md) with Ctrl+M. See [Tutorials](tutorials.md).

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

The Events log keeps the latest 1,000 event entries for the current game process. It stays
available across combat, menus and scene changes. Restarting the game starts a new history.
Nothing is written into the game's chat and collection is independent of native chat filters.
Alt+Equals selects the Events review buffer directly without opening the panel. Alt+Up/Down
reviews entries and Alt+End reaches the latest. Events remains last in the buffer cycle,
after Run details and Chat; see [Review buffers](buffers.md).
Its first entry is the newest event. Later visits restore the last reviewed event, including
after buffer changes and UI focus changes. Incoming events leave that position in place;
Alt+End jumps to the newest event. This review position is independent of panel focus.

Native party level-up messages, friendship increases and mid-run modifier activation are
collected under Progression, except modifier activation under Exploration. Run-quest abandonment
also uses Progression. These notices use
their native localized wording and are excluded from accessible chat history and automatic chat
speech, regardless of Chat preferences. Teammate level-ups use Allies; the other notices use You.
The local player's party level-up echo is skipped because the existing local level-up banner
already supplies its Events entry. Native party level-up messages identify the player only by
display name, so echo suppression compares that argument with the current character's native name.

Actual StartPlayerTurn setup events add Turn 5, Turn 6, etc. as Turns/Self entries, before
turn-start damage, status effects and resource refreshes. PlayerTurn enables the independent
forecast after setup and does not repeat the turn entry. Enemy-phase starts add
Enemies' turn as Turns/Enemies entries. These follow the category/participant output preferences;
the separate forecast follows the player-turn entry without its own turn-number prefix.
Initial sync/reconnect establishes a silent baseline and repeated phase events do not duplicate
entries. T reads the current turn without writing another event. See [turns](turns.md).

## Controls and review

| Control | Action |
| --- | --- |
| Ctrl+L | Open the Events log panel, or close it if already open |
| Up/Down | Review events or filter checkboxes in the current list |
| Home/End, Page Up/Page Down | Navigate within a list |
| Tab/Shift+Tab | Move between the events list and the following filters list |
| Space/Enter on a filter | Toggle whether matching entries appear in the panel |
| Escape | Clear an active search, or close the panel and restore focus |

Ctrl+L is a global mod gesture, including while another accessible screen or text field has focus.
The panel opens at the most recent visible entry, with history ordered oldest to newest. New
entries append without moving focus. Filters retain their own focus when the visible list changes.
The usual shared widget transparency defaults remain in force.

The permanent **Events log** review buffer follows the other gameplay buffers in the Alt+Left/Right
cycle, and remains available outside gameplay. Alt+Up/Down and Alt+Home/End review its entries.
With no matching history it contains **No events**. Reviewing never issues game commands.

Under Ctrl+M > Settings > Announcements > Events, **Include details in the Events panel**
and **Include details in the Events buffer** are both on by default. Each controls whether
that view reads the description immediately after the label. Changes apply to retained
entries without moving focus or the buffer position. Automatic speech reads only the label.

Both views can include the game-provided descriptions of referenced bindings, vestiges, consumables,
statuses and their additional keyword helpers. Binding descriptions use the current binding instance
when available. Descriptions are resolved and copied at collection time, so later item removal or
enemy death does not invalidate history. Consumed equipment without an entity uses the native unit
localization context for action, damage, proc and equipment-stat parameters. A failed description
is marked unavailable without dropping the event. The normal Interface buffer can still review the focused panel row.

## Included events

- Party votes report **Player1 chose The Proving Grounds.** using the player's display name
  and the chosen object's base name. Confirmed native vote starts produce Exploration entries,
  with You for your votes and Allies for teammates. Browsing choices, repeated interaction with
  the same pending choice, and unrelated Atheneum players do not add vote entries. Cancelling
  does not remove history; choosing again produces a new entry.
  Moving to cancel your own choice speaks **Choice canceled.** locally, without an event entry.
- Newly opened room passages report **Passage opened north.** or **Passage opened east.**
  under **Exploration/You**, using the actual connection direction. Each opening is logged once
  when its native unlock reaches presentation; initial rooms and loading existing rooms are silent.
- Passive quest and progression banners as actually presented by the game use **Progression**;
  see [Notifications](notifications.md).
- Timed reward popups, including their native title and description, under **Progression**.
  Rewards requiring confirmation remain dialogs.

- Damage, critical hits, native damage types, shield/health splits when shields absorb damage,
  dodges, healing, shield gains and Will gains.
- Visible status gains, partial stack losses and complete removals. Native hidden-notification
  effects and effects private to a different source player are excluded.
- Deaths, excluding combat gunk.
- Immunity transitions use the scanner's label, for example **Ink Slapper and Ink Slapper 2
  gained invulnerable.** or **Ink Slapper lost invulnerable.** Matching transitions from one
  action group under Effects with the affected units' participant filters. Repeated interactability settings
  and initially immune units are silent.
- Local aspect counter gains and losses, including Heat and Psionic Charge, use the same
  stack wording and Effects/Self filters. Hidden counters qualify only when referenced by an
  active native aspect HUD icon. The native party icon does not expose that numeral, so these
  hidden counter changes are local only. Complete removal uses the usual status-loss wording.
  Removing and recreating a HUD counter in one resolution reports only its net stack change,
  using existing gain/partial-loss wording. An unchanged recalculation adds no history or speech.
  Ordinary status consumption/reapplication, such as Stunned, remains explicit.
- Critical Charge gains group by player within one resolution. Your Resources/Self entry names the
  bindings, for example **Bonk and Smash gained critical charge.** Teammate gains use Resources/Allies
  and name the player, for example **Sam gained critical charge.** or **Sam gained 2 critical charges.**
  Gains during turn setup follow the player-turn entry. Ordinary casting costs and spending
  the cast binding's charge stay silent. A charge clear only counts for previously charged slots.
- A local binding crossing from a positive cooldown to zero reads **Bonk ready**. Basic bindings
  with zero cooldown stay silent. Intermediate changes and teammate results require a binding
  action or a proc triggered by a binding. Routine cooldown ticks stay silent.
- Binding effects can grant or take Will and Movement. Changes in the same direction
  from one identified action sum per player across silent bookkeeping. Opposite changes
  stay separate. Movement entries give the point change.
  Their expanded descriptions give the exact distance using ten Movement per meter, so a
  loss of 15 Movement has the description **1.5 meters**. Walking and turn resets stay silent.
- Pushes, pulls, teleports, swaps, binding movement, summons and totem changes use native
  outcomes. A summoner's wave shares one entry listing the scanner names in spawn order,
  without positions. Silent unit setup does not split the list. Displacement groups
  recipients by movement type and configured position readout. Different directions or
  distances retain separate clauses. A second move of the same unit starts another entry. Pickup creation,
  collection, destruction and turn expiry use localized names such as Power Orb and
  Celestial Spear. Collection stays in Items. The collector's gains from
  the pickup and its triggered effects share a Resources entry, for example
  **FlatArther gained 1 Will and 10 Movement.** Its description reads **1 meter**.
  A binding becoming ready, cooldown or critical charge changes, healing, shields,
  status changes and stat bonuses from that pickup can appear between the rewards.
  They keep their own entries after the combined total. Pickup stat totals can also
  span those announcements and resource changes. Spending, damage, displacement,
  death, a new pickup or a journal flush still separate resource totals.
- Enemy status entries omit underlying stat changes. A friendly status gain or loss
  already in the same batch covers its own stat adjustments. Hidden effects such as
  Stimulate and Mission Leader's Offensive Mode still report Omni Damage, as do
  independent bonuses. When Thread Count rebuilds its hidden Shielding bonus
  in the same batch, only the net change for that player is reported.
  Within a pending action or turn-start batch, same-direction changes
  sum by recipient, source, stat and duration. Gains name the triggering vestige,
  status or binding when the action supplies a localized name. Different sources
  keep separate totals. Repeated turn-start bonuses from one source appear after
  the last intervening shield or status gain. A hit that depends on a
  bonus separates it from later changes. Turn and combat bonuses keep distinct totals.
  An unnamed internal
  stat, unchanged value or combat cleanup does not generate a stat entry.
- Successful allied binding activations and consumable use. Internal action-node helper bindings,
  targeting previews and cancelled targeting do not announce use. Monster use/preparation is omitted.
- Native binding selections, upgrades and ascensions, plus vestige selections, pickups and drops.
  Opening a tuner/vault or browsing its choices does not generate a result.
- Completed consumable pickups and player drops, including teammates, use the **Items**
  category with the usual You/Allies filters: **Alex picked up consumable Healing Potion.** and
  **Sam dropped consumable Healing Potion.** Native item names and descriptions are retained.
  Pickup predictions, rollbacks, failed attempts, enemy drops and unknown owners do not produce
  these entries. Native `WorldItem` equipment with `CanConsume` qualifies, matching the game's
  consumable count; nonconsumable keys and quest items are excluded. A pickup flagged for
  draft-style presentation still uses pickup wording.
  Transfers keep their native chronological position; only actual use moves before its effects.
- Confirmed gains and losses for your character when the game flags a stat change for
  notification. Entries give the amount and stat, for example “Gained 5 Max HP.”
- Kwillings and Glyphs gained or lost, with the actual signed native delta and resulting balance.
  Zero changes, enemy currency and other currency types are excluded. Gains collect independently
  of ordinary log flushes, sharing one entry per player with summed amounts and final balances
  for each currency. Alternating co-op recipients, quest/progression notices and presentation
  batches do not split a reward burst. Notices still publish immediately; currency summaries
  appear when their collection closes, after half a second without another gain or at a two-second
  continuous-stream limit. Opening the Events panel or changing stages also publishes pending gains.
  Spending closes that player's collected gains before the loss; other players can continue
  collecting. Later gains never net against spending. Native 64-bit amounts are preserved.
  Sea Breach cost popups are not logged separately: their HP cost uses the existing damage
  path and their Kwilling cost uses the currency path, avoiding duplicate announcements.

One damage entry covers the initiating attack or status tick and its triggered damage.
Hits reporting zero damage with no health or shield loss are silent. Dodges remain audible.
The game emits a boss's phase cleanup before the hit that reaches the threshold.
When the native phase status and that hit share a recipient and attack, the journal
puts the hit before the cleanup and groups adjacent losses from that attack before
Phase Shift. The named phase status replaces the accompanying invulnerability gain.
Ordinary invulnerability changes keep their own entries.

`Events/DamageSummary.cs` sums repeated hits per recipient, effect, damage type and critical
state. It groups matching amounts and displayed shield/health losses, ignoring unspoken
overkill differences. Binding damage comes first, triggered effects and equipment follow,
and transferred damage comes last. Each source keeps its amounts on one line with its
label on the first amount. Sources share a recipient list only when each has a single
amount and displayed loss breakdown across the exact same targets. Speech, the panel
and the review buffer use the same summary.

```text
Alex dealt 300 Magic Binding damage to Ink Slapper 1 and Ink Slapper 2.
200 Magic Frostbite damage to Ink Slapper 1 and 150 to Ink Slapper 2.
Leviathan transferred 950 damage to Argolath.
```

The native LinkHealth status (`1gB9yUTj`) identifies Leviathan transfers. Sum actual transfer
events per recipient independently of direct damage, including when a tentacle reaches its HP
floor. Each damage event gets a unique ID. Queued effects retain the triggering hit ID
through action execution. A transfer can cross stack and invulnerability changes on
other units when its exact hit is already in the same attack summary. Changes on the
transfer recipient still constrain ordering. Direct damage to the recipient stays
separate from transferred damage. Reflected hits on the attacker start a separate summary. Stack consumption by an
effect whose damage is already selected follows the summary, allowing repeated hits and
queued transfers to stay together. A binding's initial status application after a direct
hit can follow the combined damage, even when it occurs before the splash hits. Spending
Shocked on one unit can follow damage dealt to other units when the same trigger includes
that unit. Frostbite on one target can be spent through different branches of the same
attack. Reapplying a spent status still separates dependent hits.

Silent AI, stat, healing and interactability markers do
not split damage already attributed to one resolution. Visible outcomes such as healing,
immunity and caster rewards still constrain dependent hits. For example, when a Bombbit
reaches its HP floor during Thread, the two binding amounts stay together and the queued
Frostbite on the Slasher follows on a separate line in that entry.

Status changes on one target combine, and multiple targets with
the same resulting effect/amount set share one sentence. Stack counts remain per target rather than
being summed across targets. An opposite status change is an aggregation barrier, preserving sequences
such as lost Controlled Weaving, gained Controlled Weaving, then lost Controlled Weaving again.
The dependency applies to that target, allowing separate dummies' Stunned removals to group before
their grouped reapplications. Matching status sets are reconciled after dependency selection so
every named target actually receives the complete displayed effect list. Independent lethal hits
can share one damage entry followed by one death entry. Consecutive matching shield gains sum;
an intervening hit on that recipient separates shield gains before and after consumption.

Equivalent status changes on different recipients can group even when their native proc cause
paths differ. On one recipient, gains from one attack or tick combine across direct hits
and triggered effects. Losses combine separately. Once a recipient has a status in
the group, stat updates and silent bookkeeping can fall between its changes from
the same identified action. For example, Stimulate groups Frostbite and Shocked
before announcing the caster's Omni Damage. Hits that use the caster's bonus stay
after it. An unrelated ally's bonus can move past hits that do not involve that ally.
Each effect appears in first-seen order
with its total stack count. A complete removal uses the name alone, even after a partial
loss. Losing Shocked between two single Frostbite losses gives **Ink Slapper 4 lost
2 Frostbite and Shocked.** Separate attacks, intervening reapplications and other
dependent outcomes still split entries. Silent per-unit AI, stat,
healing and interactability boundaries constrain status grouping only when the affected unit
is the recipient or one of the action's read participants. Independent silent boundaries can
precede the grouped statuses; real healing, damage, opposite changes and unknown dependencies
still preserve their order.

Damage attributed to an unnamed internal status uses the native source unit's name. This
keeps the hazard name in reactive damage announcements such as “Blight Pool dealt 2 damage
to FlatArther.”

Healing from one source and action totals per recipient before grouping equal amounts.
Intervening damage to the recipient separates heals. Dodges of the same attack group by
recipient and number of hits dodged. Each entry retains distinct descriptions once.

Short event messages use past-tense sentences, spaces within sentences, and localized lists with
commas and "and". This is the user's exception to the general newline composition rule. Event
descriptions and keyword explanations remain separated with newlines.
Object names use the shared [object identities](object-names.md) across all readouts.
Per-kind numbers persist through combat cleanup and reset at combat end; retained
history keeps its original names. Removing one enemy never renumbers another.

Examples (one event entry per line):

```text
Alex used Smash.
Alex dealt 12 damage to Enemy 1 and Enemy 2.
Alex gained 5 Frostbite and 2 Shocked.
Hamada and FlatArther healed for 20.
Hamada healed for 20, FlatArther for 30, and Sam for 15.
Ink Slapper 4 lost Shocked and 7 Frostbite.
Enemy 1 and Enemy 2 lost Threaded.
Enemy 1, Enemy 2, and Enemy 3 died.
```

## Filters and speech

The Events panel and mod settings use the same event types:

| Type | Events |
| --- | --- |
| Combat | Damage, critical hits, dodges, healing, shields, deaths, displacement, summons and totems |
| Turns | Player-turn and enemy-turn announcements |
| Actions | Binding activations and consumable use |
| Effects | Status gains/losses, stack counters, immunity and combat stat changes without native notifications |
| Resources | Will, Movement, binding readiness, cooldowns and Critical Charges |
| Currency | Kwillings and Glyphs |
| Items | Item selections, pickups and drops, including combat pickups, consumables and vestiges |
| Upgrades | Binding selections, upgrades, ascensions and notified stat changes |
| Progression | Quests, tutorial objectives, level-ups, unlocks, rewards and run results, including XP reported there |
| Exploration | Opened passages, world destination votes and world modifiers |

You, Allies and Enemies remain separate participant filters.

The panel's Filters list contains checkboxes that only hide or show retained entries in that
panel. Space/Enter toggles a checkbox. Choices last for the current game process, including
closing and reopening the panel. They do not change saved output settings, delete history or
replay automatic speech. Restored entries return to chronological position. Refresh keeps the
mounted root, unrelated rows and filter focus. The panel can inspect retained history even when
its output mode is Disabled.

Ctrl+M > Settings, Announcements > Events controls saved delivery with three choices per type and participant:

- Disabled: exclude matching entries from the Events review buffer and automatic speech.
- Log only: include entries in the review buffer without automatically speaking them.
- Log and speech: include entries in the review buffer and speak new matching events.

Both category and participant permission are required for delivery. The most permissive matching
participant setting wins, then the category limits it. Disabling Enemies alone still permits
your damage against enemies when You is enabled. Panel checkboxes use the same any-participant
matching rule, independently of these delivery modes.

New settings default to Log and speech. There is no separate automatic-speech switch.
Announcements queue through `ScreenReader.Say` without silencing or requesting interruption.
Delivery preferences persist under `Events log categories` and `Events log participants` in the
BepInEx config. Only the current category and participant settings are supported. Obsolete
boolean filters and previous category mappings are ignored; missing current settings use
Log and speech.

## Collection and verification

`Exploration/VotingChoices.cs` reads native `WorldStateChangeChannelingStarted` changes through
the same ordered presentation collector. It copies player/object text into normal notification
entries and shares current party-voter annotations with world readouts. Object names use the
scanner's native title rules. The mod saves the localized name before the confirmed vote command
can remove the choice and attaches it to that vote's presentation event. Native vote payloads
provide fallback names. No initial-sync vote events are synthesized. `script/test-voting.ps1` checks
name preservation, vote routing, player filters and current annotations without launching Unity.

`Events/ChatNotices.cs` identifies those four native message keys, including nested localized
messages, as they reach the native chat presentation callback. It copies text/category/participant
facts into the normal notification path, preserving Events filters and delivery order without
adding another announcement path or retaining native message objects. `script/test-chat.ps1`
checks this routing and communication-message exclusions against the installed assembly.

`Events/GameEventLog.cs` patches the declared `EventOrchestrationSystem.ScheduleWorldStateChanges`
method, copying the ordered native queue before animation waits and parallel enemy presentation
queues split its resolution. It does not consume or modify the queue. Eligibility
follows `MessagingSystem` combat/friendly gates, plus the native status visibility rules. Healing,
currency and loot prediction wrappers are accepted only when real; prediction and rollback copies are ignored.
Like native `SendLocalGameplayMessage`, combat outcomes, Will gains, status changes and
binding/consumable use are excluded in the Atheneum hub. This also excludes unrelated lobby
players' gameplay changes. General notices, currency changes and draft/equipment results remain available.
Ordinary damage/shield changes are unwrapped by the native engine itself. Hover/end-turn simulations
do not pass through this presentation stream.

Friendly binding starts/finishes, queued command boundaries, turns, stage transitions and the end
of the native queue flush combat aggregation. Currency gains use their independent collection
clock and are not released by normal combat/notification flushes. Enemy binding presentation boundaries do not split shared
status updates. A 250 ms quiet period remains a fallback for individually collected events.
Native consumable use arrives after its effects;
within the pending command it is moved before its associated results, including untagged shielding.
Only copied scalar values and resolved strings survive a callback. No native event, pooled Components,
viewer or live entity is retained in history. Capture exceptions are contained and logged.

`Events/ImmunityTransitions.cs` snapshots old/new invulnerability around the native
`CombatEngineHelper.ToggleEnemyInteractabilityState` call. The emitted interactability event
incorrectly supplies false flags even when enabling immunity. Weak metadata attaches the actual
transition to that exact event, consumed once when it reaches the real queue. Initial registration
and prediction-only events do not announce.

`Events/EventOrder.cs` selects stable groups while preserving dependencies on copied unit identities.
`EventActionContext.cs` snapshots caster, action target and status proc context as the native action
begin event is constructed; the native ActionState otherwise retains mutable status context that
later procs can overwrite. Only scalar IDs survive collection, never the ActionState or its status.
Unknown participant context and narrative/command notices retain conservative order. The same
dependency rule covers damage, death, status, shield and immunity outcomes; there is no death bypass.

`Events/EventCausality.cs` reconstructs cause paths from native damage, proc announcements, action
begins and proc finishes. Per-unit/effect FIFO queues preserve the originating hit when several
procs are queued before execution. Each top-level ability play starts a new resolution.
For turn effects, the game runs each enemy's start and end procs around its own actions.
Match the same trigger, status, source and per-unit occurrence within the phase and pending
queue. A later tick on the same unit starts a new group. Independent activations receive
separate identities. Missing causes use conservative source/effect matching. Commands,
phase changes, stages and combat completion reset transient provenance. Healing and stat
updates invalidate stale damage parents.

Status losses on dead enemies are excluded before collection. Inkbound removes temporary
statuses from retained dead units during combat cleanup; these bookkeeping events do not
appear in the panel, review buffer or automatic speech. Status changes on living enemies
and friendly units retain the existing visibility rules. Death and damage events are unchanged.

- `script/test-events.ps1`: standalone aggregation, counter reconciliation, combat ordering,
  Stunned reapplication grouping, immunity wording and history checks using .NET reference packs,
  without NuGet restore, game launch or speech output.
- `script/test-native-combat.ps1`: installed managed game-code fixtures without Unity or Steam.
  Reconstructs a five-hit Flurry case using its extracted damage parameter, runs native damage
  and death checkpoints, and feeds those outcomes into the installed journal. Also checks native
  shield gains/consumption and the action-context snapshot against mutable native status reuse.
  The game's Mono Harmony cannot initialize under the .NET 10 fixture runtime, so the snapshot
  postfix is invoked explicitly; live hook installation remains an in-game check.
- `script/test-native-combat.ps1 -Fixture Argolath`: restores extracted health-link,
  Frostbite, near-death and revival action graphs with their original nodes and connections.
  Exercises those mechanics in an isolated active combat zone with neutral fixture stats and
  inert AI, then projects native outcomes into the installed journal. Saves the simplified
  readout to `tests/Events/bin/native/argolath-output.txt`. This is a mechanics simulation,
  not a complete eight-tentacle encounter, native localization/capture/UI test or saved-run replay.
  Unity and Harmony hooks are not running; immunity snapshot postfixes are called explicitly.
  The fixture fails on swallowed native graph errors/assertions as well as wrong outcomes.
  Its three-target case also saves `tests/Events/bin/native/argolath-multitarget-output.txt`.
  This case checks one binding and Frostbite summary with six transfers totaled once,
  followed by stack loss. Trace replays check repeated hits and separate casts. The native
  Poison graph checks end-turn grouping across two recipients and a second tick replay.
  Native Spiked retaliation verifies incoming shield damage precedes retaliation and its transfer.
  `argolath-phase-boundary-output.txt` replays the native trace with a phase-state notification
  inserted between targets. It verifies identical damage and transfer totals across silent AI
  changes. The two-target HP-floor fixture also checks binding amounts precede Frostbite.
- `script/probes/VerifyEventLog.cs`: game-thread isolated world/widget fixtures, installed patch
  presence, use/result ordering, prediction/visibility gates, descriptions, Ctrl+L, filtering,
  chronological restoration, focus preservation and queued speech. Intercepts speech; sends no
  world commands or desktop input and restores configuration/UI state afterward.

The 2026-10-29 Steam-launched Weaver encounter verified native single-/multi-target damage,
critical damage, grouped deaths and Threaded losses, Will gains, actual enemy damage, and Ctrl+L
focus restoration. That session also recorded the missing source name for Blight Pool reactive
damage. Live multiplayer ordering and audible pacing remain unverified. Speech output was
suppressed during the encounter while request history remained enabled.
