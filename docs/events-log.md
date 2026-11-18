# Events log

Tutorial objectives are concise Progression/Self events. They speak according to
the usual output settings and remain in chronological history without special
pinning, replacement or retention. Full dialog text and first-use explanations
are not copied into Events. See [Tutorials](tutorials.md).

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

The Events log keeps the latest 1,000 short event entries for the current game process. It stays
available across combat, menus and scene changes. Restarting the game starts a new history.
Nothing is written into the game's chat and collection is independent of native chat filters.

Native party level-up messages, friendship increases and mid-run modifier activation are
collected under Progression. Run-quest abandonment is collected under Quests. These notices use
their native localized wording and are excluded from accessible chat history and automatic chat
speech, regardless of Chat preferences. Teammate level-ups use Allies; the other notices use You.
The local player's party level-up echo is skipped because the existing local level-up banner
already supplies its Events entry. Native party level-up messages identify the player only by
display name, so echo suppression compares that argument with the current character's native name.

Actual player-turn starts add Turn 5, Turn 6, etc. as Combat/Self entries. Enemy-phase starts add
Enemies' turn as Combat/Enemies entries. These follow the category/participant output preferences;
the separate forecast follows the player-turn entry without its own turn-number prefix.
Initial sync/reconnect establishes a silent baseline and repeated phase events do not duplicate
entries. T reads the current turn without writing another event. See [turns](turns.md).

## Controls and review

| Control | Action |
| --- | --- |
| Ctrl+L | Open the Events log panel, or close it if already open |
| Up/Down | Review events or output dropdowns in the current list |
| Home/End, Page Up/Page Down | Navigate within a list |
| Tab/Shift+Tab | Move between the events list and the following filters list |
| Space/Enter on a dropdown | Open its Disabled, Log only and Log and speech choices; Enter selects |
| Escape | Clear an active search, cancel an open dropdown, or close the panel and restore focus |

Ctrl+L is a global mod gesture, including while another accessible screen or text field has focus.
The panel opens at the most recent visible entry, with history ordered oldest to newest. New
entries append without moving focus. Filters retain their own focus when the visible list changes.
The usual shared widget transparency defaults remain in force.

The permanent **Events log** review buffer follows the other gameplay buffers in the Alt+Left/Right
cycle, and remains available outside gameplay. Alt+Up/Down and Alt+Home/End review its short entries.
With no matching history it contains **No events**. Reviewing never issues game commands.

The panel appends the game-provided descriptions of referenced bindings, vestiges, consumables,
statuses and their additional keyword helpers. Binding descriptions use the current binding instance
when available. Descriptions are resolved and copied at collection time, so later item removal or
enemy death does not invalidate history. Consumed equipment without an entity uses the native unit
localization context for action, damage, proc and equipment-stat parameters. A failed description
is marked unavailable without dropping the event. The Events buffer and automatic event speech
contain only short messages. The normal Interface buffer can still review the focused panel row.

## Included events

- Party votes report **Player1 chose The Proving Grounds.** using the player's display name
  and the chosen object's base name. Confirmed native vote starts produce Progression entries,
  with You for your votes and Allies for teammates. Browsing choices, repeated interaction with
  the same pending choice, and unrelated Atheneum players do not add vote entries. Cancelling
  does not remove history; choosing again produces a new entry.
  Moving to cancel your own choice speaks **Choice canceled.** locally, without an event entry.
- Newly opened room passages report **Passage opened north.** or **Passage opened east.**
  under **Progression/You**, using the actual connection direction. Each opening is logged once
  when its native unlock reaches presentation; initial rooms and loading existing rooms are silent.
- Passive quest and progression banners as actually presented by the game. The **Quests** and
  **Progression** filters cover these independently; see [Notifications](notifications.md).
- Timed reward popups, including their native title and description, under **Progression**.
  Rewards requiring confirmation remain dialogs.

- Damage, critical hits, native damage types, shield/health splits when shields absorb damage,
  dodges, healing, shield gains and Will gains.
- Visible status gains, partial stack losses and complete removals. Native hidden-notification
  effects and effects private to a different source player are excluded.
- Deaths, excluding combat gunk.
- Local aspect counter gains and losses, including Heat and Psionic Charge, use the same
  stack wording and Status/Self filters. Hidden counters qualify only when referenced by an
  active native aspect HUD icon. The native party icon does not expose that numeral, so these
  hidden counter changes are local only. Complete removal uses the usual status-loss wording.
- Critical Charge gains group by player within one resolution. Your Binding/Self entry names the
  bindings, for example **Bonk and Smash gained critical charge.** Teammate gains use Binding/Allies
  and name the player, for example **Sam gained critical charge.** or **Sam gained 2 critical charges.**
  Gains during turn setup follow the player-turn entry. Spending a charge generates no entry.
- Newly revealed incoming reinforcement markers, grouped by distinct native entity in a resolution
  batch under Combat/Enemies. Panel details retain their intended positions; automatic speech and
  the Events buffer use the count. Initial hidden waves, future wave definitions and resume snapshots
  do not generate these notices. See [Incoming enemy spawns](incoming-spawns.md).
- Successful allied binding activations and consumable use. Internal action-node helper bindings,
  targeting previews and cancelled targeting do not announce use. Monster use/preparation is omitted.
- Native binding selections, upgrades and ascensions, plus vestige selections, pickups and drops.
  Opening a tuner/vault or browsing its choices does not generate a result. General consumable and
  consumable pickups are not added beyond the native reporting scope.
- Confirmed gains and losses for your character when the game flags a stat change for
  notification. Entries give the amount and stat, for example “Gained 5 Max HP.”
- Kwillings and Glyphs gained or lost, with the actual signed native delta and resulting balance.
  Zero changes, enemy currency and other currency types are excluded. Consecutive gains for the
  same player in one presentation batch share one entry and announcement, with summed amounts
  and the final balance for each currency. Spending, other players and intervening events separate
  gains, so gains and losses retain their order without netting. Native 64-bit amounts are preserved.
  Sea Breach cost popups are not logged separately: their HP cost uses the existing damage
  path and their Kwilling cost uses the currency path, avoiding duplicate announcements.

Equal damage from one source/effect groups targets without the word "each". Unshown differences
in health removed by lethal hits do not split otherwise equal damage. Unequal amounts and displayed
shield/health splits remain explicit. Repeated hits sum per target within a batch; critical hits and
different effects remain separate. Status changes on one target combine, and multiple targets with
the same resulting effect/amount set share one sentence. Stack counts remain per target rather than
being summed across targets. An opposite status change is an aggregation barrier, preserving sequences
such as lost Controlled Weaving, gained Controlled Weaving, then lost Controlled Weaving again.
Deaths in the same resolution combine.

Damage attributed to an unnamed internal status uses the native source unit's name. This
keeps the hazard name in reactive damage announcements such as “Blight Pool dealt 2 damage
to FlatArther.”

Short event messages use past-tense sentences, spaces within sentences, and localized lists with
commas and "and". This is the user's exception to the general newline composition rule. Panel-only
descriptions and keyword explanations remain separated with newlines.
Enemy names use the shared [enemy identities](enemy-names.md) across all readouts.
Per-kind numbers persist through combat cleanup and reset at combat end; retained
history keeps its original names. Removing one enemy never renumbers another.

Examples (one event entry per line):

```text
Alex used Smash.
Alex dealt 12 damage to Enemy 1 and Enemy 2.
Alex gained +5 Burn and +4 Frostbite.
Enemy 1 and Enemy 2 lost Threaded.
Enemy 1, Enemy 2, and Enemy 3 died.
```

## Filters and speech

Output preferences cover combat outcomes, status changes, binding use, consumable use,
equipment/upgrades, currency, quests, progression, stat changes, and participants (you, allies, enemies).
Each dropdown has three choices, shared between this panel and F12, Announcements > Events:

- Disabled: exclude matching entries from the panel, Events buffer and automatic speech.
- Log only: include entries in the panel and buffer for manual review without automatically speaking them.
- Log and speech: include entries in the panel/buffer and speak new matching events.

Both category and participant permission are required. Source/recipient matching keeps the existing
any-participant rule: the most permissive matching participant setting wins, then the category
limits it. For example, a Self log-only event stays log only unless another participant on the same
entry permits speech and the category permits it too. Disabling Enemies alone still permits your
damage against enemies when Self is enabled. Filtering never deletes internally retained history;
reenabling an entry restores it chronologically without replaying its automatic speech.

All preferences default to Log and speech. There is no separate automatic-speech switch.
Announcements queue through `ScreenReader.Say` without silencing or requesting interruption.
Preferences persist under `Events log categories` and `Events log participants` in the BepInEx
config. The internal migration marker preserves disabled legacy filters and maps enabled categories
to Log only when the old AutomaticSpeech preference was off; subsequent launches keep the new values.
Changing modes refreshes mounted views in place, preserving focus and unrelated widgets.

## Collection and verification

`Exploration/VotingChoices.cs` reads native `WorldStateChangeChannelingStarted` changes through
the same ordered presentation collector. It copies player/object text into normal notification
entries and shares current party-voter annotations with world readouts. Object names use the
scanner's native title rules. The mod saves the localized name before the confirmed vote command
can remove the choice and attaches it to that vote's presentation event. Native vote payloads
provide fallback names. No initial-sync vote events are synthesized. `scripts/test-voting.ps1` checks
name preservation, vote routing, player filters and current annotations without launching Unity.

`Events/ChatNotices.cs` identifies those four native message keys, including nested localized
messages, as they reach the native chat presentation callback. It copies text/category/participant
facts into the normal notification path, preserving Events filters and delivery order without
adding another announcement path or retaining native message objects. `scripts/test-chat.ps1`
checks this routing and communication-message exclusions against the installed assembly.

`Events/GameEventLog.cs` patches the declared `EventOrchestrationSystem.ExecuteWorldStateChange`
method, the ordered native presentation stream behind chat and animation updates. Eligibility
follows `MessagingSystem` combat/friendly gates, plus the native status visibility rules. Healing,
currency and loot prediction wrappers are accepted only when real; prediction and rollback copies are ignored.
Like native `SendLocalGameplayMessage`, combat outcomes, Will gains, status changes and
binding/consumable use are excluded in the Atheneum hub. This also excludes unrelated lobby
players' gameplay changes. General notices, currency changes and draft/equipment results remain available.
Ordinary damage/shield changes are unwrapped by the native engine itself. Hover/end-turn simulations
do not pass through this presentation stream.

Binding starts/finishes, queued command boundaries, turns and stage transitions flush aggregation.
A 250 ms quiet period flushes remaining events. Native consumable use arrives after its effects;
within the pending command it is moved before its associated results, including untagged shielding.
Only copied scalar values and resolved strings survive a callback. No native event, pooled Components,
viewer or live entity is retained in history. Capture exceptions are contained and logged.

Status losses on dead enemies are excluded before collection. Inkbound removes temporary
statuses from retained dead units during combat cleanup; these bookkeeping events do not
appear in the panel, review buffer or automatic speech. Status changes on living enemies
and friendly units retain the existing visibility rules. Death and damage events are unchanged.

- `scripts/test-events.ps1`: standalone aggregation and history checks using .NET reference packs,
  without NuGet restore, game launch or speech output.
- `scripts/probes/VerifyEventLog.cs`: game-thread isolated world/widget fixtures, installed patch
  presence, use/result ordering, prediction/visibility gates, descriptions, Ctrl+L, filtering,
  chronological restoration, focus preservation and queued speech. Intercepts speech; sends no
  world commands or desktop input and restores configuration/UI state afterward.

The 2026-10-29 Steam-launched Weaver encounter verified native single-/multi-target damage,
critical damage, grouped deaths and Threaded losses, Will gains, actual enemy damage, and Ctrl+L
focus restoration. That session also recorded the missing source name for Blight Pool reactive
damage. Live multiplayer ordering and audible pacing remain unverified. Speech output was
suppressed during the encounter while request history remained enabled.
