# Review buffers

Shift+F4 sends the current entry's text to Party chat without advancing the buffer or moving
focus. Shift+F3 sends the focused control's label, value and description instead, regardless
of which buffer is selected. See [Chat](chat.md).

Ported from `D:\games\Dos2Access`'s `Client/Buffers/` Lua system. Buffers are named,
read-only lists reviewed without changing accessible focus, selecting equipment or issuing game
commands. Collection happens again on each review key, and the selected source supplies fresh lines.

Source discovery and text rendering are selective: automatic selection considers sources by
priority, direct shortcuts resolve their fixed slot, and line review resolves the selected key.
Cycling discovers adjacent sources until it finds a nonempty buffer. Unrelated `GetLines`
callbacks, including hazard damage estimates and history text, are skipped.
Each operation keeps its own consistent snapshot; no availability or text snapshot survives
into the next operation. Filtering, empty/failing-source fallback, duplicate-key ownership and
line navigation uses the same shared navigation rules.

Navigation-subject discovery is shared within a synchronous buffer read. Selection events,
focus selection and explicit review gestures use `GameBufferSources.BeginRead()`;
nested readers share the outer scope. The scope retains copied `ScanItem` facts only and
ends before speech delivery. It never spans a yield or game action. Cursor position/revision,
world/player context and frame changes invalidate the subject; the next operation recollects
normally. An absent subject is shared too, and exception disposal releases the scope.

Built-in sources declare conservative key filters through `BufferCollection.Register` so
requests can skip unrelated world/hazard discovery. A filter must accept every key that source
can return; omit it for arbitrary keys, including item/ping snapshots. Unfiltered sources remain
eligible when resolving duplicate ownership in registration order. These filters classify keys,
not game-state availability; the requested source still reads current authoritative state.
Focused-item providers still prepare some description text while enumerating their metadata;
that existing cost remains when those providers are consulted.

| Control | Action |
| --- | --- |
| Alt+Left / Alt+Right | Previous/next buffer, wrapping; read its name and first or remembered history entry |
| Alt+Up / Alt+Down | Previous/next line, holding at either end |
| Alt+Home / Alt+End | First/last line |
| Alt+1 | Select Player |
| Alt+2 | Select Scanner |
| Alt+3 | Select Navigation cursor |
| Alt+4 through Alt+9 | Select the first through sixth other active buffers, excluding the fixed sources |
| Alt+0 | Select Run details |
| Alt+Minus (`-`) | Select Chat |
| Alt+Equals (`=`) | Select Events |

These are global UI manager gestures, including inside dialogs and text fields that trap input.
They currently use fixed chords, like other manager gestures, rather than game action remapping.
Shared dispatch handles speech silencing on the initial press; repeat readouts queue normally.
Direct selection acts once per press and reads the buffer name and first entry (remembered entry for Chat/Events). Missing fixed
sources do not shift shortcuts: for example Alt+2 says `No active scanner buffer` when Scanner
is unavailable. Missing middle entries say `No active buffer 4` (or the requested number).
An unavailable shortcut preserves the current review selection. More than six other buffers
remain reachable through Alt+Left/Right.
With no current buffer, any review key enters the preferred available buffer at its first entry, or remembered entry for Chat/Events.
If the selected buffer disappears, the next review key enters the preferred remaining buffer.
Empty buffers are excluded from selection and cycling, including entries containing only blank
text or rich-text markup. With none available, review announces No buffers. Content is filtered
and snapshotted once per collection, so availability and the spoken entry use the same data.

Run details, Chat and Events always occupy the final three positions when available, in that order.
The permanent [Events log](events-log.md) source is last in the cycle and is also
available outside gameplay. It retains session history and supplies **No events** when empty
or fully filtered. By default, each entry reads its label followed by its description.
Settings > Announcements > Events has separate detail checkboxes for the buffer and Ctrl+L panel.
Changing either keeps your place. Automatic announcements read only the label.

Buffers other than Chat and Events reset to their first entry when selected.
Alt+Left/Right and direct shortcuts read that entry immediately; the next Alt+Down
advances to the second entry. Automatic selection (for example selecting an enemy
with dot or focusing a control) is silent: the first Alt+Down or Alt+Up reads the
first entry without advancing. Subsequent presses navigate normally. Alt+Home/End
still select the first/last entry immediately. These buffers do not retain a position
when switching away and returning or reselecting the same subject.

Chat and Events start at the bottom (newest entry) on first use and independently remember
your position for the current UI-manager session. Cycling, direct shortcuts and changes of
UI focus retain that position. New messages do not move it; Alt+End reaches the newest entry
and Alt+Home reaches the oldest. Stable entry IDs preserve your place when earlier entries
are filtered or evicted, even when a ping's live location text changes. If the selected entry
itself disappears, the saved line index is clamped to the retained history. Empty-history
placeholders remain readable without replacing your saved position.

## Sources and cycle order

Player, Scanner and Navigation cursor come first when available. Focused items then supply
their [custom item buffers](buffers.md), replacing Interface for that context.
Trinkets can add related binding buffers immediately
after their own. Other controls use Interface as follows.

Chat History [ping entries](pings.md) also replace Interface with copied object/item buffers.
Object pings include their saved point's distance/direction, refreshed from the scanner's current
character/cursor origin in the same world. Binding pings include separate augment buffers.

[Cosmetic artwork](cosmetic-artwork.md) appears directly in tooltips for Cosmetics,
direct Emotes and store entries, including wide nameplates and assignment text.
The ordinary Interface buffer reads that tooltip; cosmetics have no custom buffer.
None does not inherit the equipped slot's artwork.

Interface supplies the focused widget's label, value and description, skipping blank fields.
Each field is one review entry and can contain the source's existing newlines. It uses `GetInfo()`
so duplicate descriptions are suppressed as in normal widget speech. The gameplay View itself
and its scanner/navigation children have no Interface buffer. Focus changes silently select the preferred buffer
at its first entry, or its starting/remembered entry for Chat and Events;
they do not add a buffer announcement to normal focus speech. Refreshing the same
focused control, including replacement by an equivalent focus key within the same
root, preserves the selected buffer and line so Alt navigation can continue.

Entrance objects include the native entrance panel's description in both the Scanner
and Navigation cursor buffers. For example, Binding Empowerment includes its explanation of
the free Binding Augment and optional purchase. The buffer title identifies the entrance;
the description is a review entry, available through the existing Alt controls without X.
Opened room passages instead identify the destination room in their buffer title and omit the
expired reward/encounter description. Their description identifies the two connected rooms,
keeping the object buffer available after opening. The Run details buffer includes the current room number;
see [World scanner](scanner.md) for numbering and return-passage behavior.

The complete cycle follows this order, omitting unavailable sources:

1. Player: aspect, level and rank together in the first entry (`Mosscloak`,
   `Level 14`, `Rank 10`), then Kwillings and Glyphs together in the second
   entry (`75 Kwillings` and `2 Glyphs`). Current/max HP and shield (including zero)
   share the third entry, followed by available/max Will (`4 of 4 Will`), combat
   movement and visible active effects. Parts within one entry use newlines.
   Party summaries and scanner/navigation review of loaded players use the same
   aspect/level/rank first entry. Rank follows the native best solo/party rank's
   localized tier label, including special labels such as Unranked. Missing aspect
   data is omitted. Party summaries use the same combined currency/health and Will formatting,
   with HP expressed as `55% HP left` for anyone other than the local player. Scanner and
   Navigation cursor buffers apply that same rule to all other players, including players
   outside the party. Your own HP and enemy HP retain numeric readouts.
   Stackable effects read count before name (`3 Heat`), even
   when it is one and the visual UI hides that numeral. Aspect passives use the native HUD's
   referenced counter status when present (for example Shuriken), including zero when absent, and are headed `Passive:`, e.g. `Passive: 0 Heat`.
   Each effect includes its native count/progress display, formatted
   description and supplemental keyword explanations where supplied by the game. The aspect's
   HUD passive is included. Combat movement is one entry, such as
   `Movement: 5 of 8 meters`. Remaining is the current native radius minus
   displacement from the saved movement origin, clamped at zero. The maximum is
   the native functional Movement stat converted to meters (10 Movement per meter).
   Movement committed by a binding reduces the current radius, without shrinking the maximum. God mode
   reads unlimited. Outside combat movement is unrestricted, so the combat meter is omitted.
2. Scanner: the scanner-selected object, re-resolved by stable ID against current visible
   scanner state. The title identifies the object; entries supply description, health/shield
   and visible effects/mechanics where applicable, without an extra object-name entry. **No distance, direction, list position or
   interaction state is added.** Scanner browsing includes its own concise description between
   distance/direction and list position.
3. Navigation cursor: the object under the navigation cursor, with the same object information
   and the selected binding's native damage/result preview when available. It is independent
   of scanner selection. Object identity and live visibility are rechecked before reading.
4. Focused item buffers or Interface, then one buffer per telegraph, ground hazard,
   active totem aura or incoming-spawn footprint covering
   the navigation cursor. Spawn buffers describe informational markers without attack damage or
   affected-allies claims; see [Incoming enemy spawns](incoming-spawns.md).
   See the hazard layout below. Auras use native active/unlocked and team filters.
5. Run details: native location name and room, completed encounters in the current stage,
   shared lives remaining during a run (including zero, from the native shared pool),
   rank as one concise entry (`Rank 2`, the party's selected rank in the hub), challenge
   name, villain description and its native challenge buff, and the challenge or difficulty
   tooltip explanations. Daily challenges include the current native calculated score and
   the HUD's daily challenge explanation. Special key icons contribute their current native
   names, formatted descriptions and supplemental keyword explanations, including keys omitted
   from the ordinary Player status list. Visible ranked/daily modifiers follow.
   Kwillings/Glyphs are personal and appear in Player instead. Hidden modifiers are excluded. Challenge helpers take precedence
   over difficulty helpers as in the native tooltip. Shared challenge/difficulty helpers
   and active stage modifiers are listed once per native helper GUID, retaining the
   first row's stable ID; distinct helpers are preserved even if their wording matches.
   Values refresh on review; background
   changes do not speak. Alt+0 selects this buffer directly.

   On 2026-12-05, verified the duplicated Vestige Shuffle readout came from the same
   helper in the challenge rules and an active stage modifier. After build/install
   and hotloading generation 10, live shared run entries and the Party tree each
   contained exactly one Vestige Shuffle row. All 127 buffer checks passed.
6. Chat: retained communication history, oldest first, matching the Chat panel's show/hide
   checkboxes and saved category output settings. Dynamic ping readouts remain live. It is
   available outside gameplay and says `No messages` when empty or fully hidden. Alt+Minus
   selects it without opening Chat or moving accessible focus.
7. Events: the session event history described above. Alt+Equals selects it directly.

Movement appears only in Player, with no movement-cost entries in either cursor buffer.
Both object buffers end with the [world description](world-descriptions.md) of how the object looks,
when there is one, including for invulnerable enemies. They never use card artwork.
World item descriptions use the native equipment localization context before entering either
object buffer, resolving action values such as consumable shield amounts. Pickups and totems
use their corresponding native contexts. The shared scanner description uses the same formatted
text; raw action parameters are not read as item descriptions.
Invulnerable enemies expose `invulnerable` and their world description, without HP, shielding, statuses
or attack details, including bosses. Normal entries return when invulnerability clears.
Both object buffers otherwise include the currently exposed enemy attack. Enemy entry one groups HP and
shield; entry two remains one complete upcoming-attack readout. Direct attacks lead with
`Attacking hamada: 3 damage`, without separate Target/Affects lists, routine range or a Next enemy
turn reminder. Status applications follow damage on a new line, for example `applies 2 Poison and
1 Vulnerable`; repeated additions aggregate and status lists retain localized commas/and.
Area attacks lead with the shape, then group affected party members with identical damage/status
results, followed by dimensions/facing. Target names occur once per result group. An explicit
Immediate timing remains when exposed. A meaningful native attack name and additional native
effect text follow, omitting generic headings and exact repeated text. No affected party members
is stated without promising damage to an out-of-range direct target.
If no intent is exposed, entry two says No upcoming attack shown. Visible effects
and other mechanics follow the attack, so shield/status counts cannot push it to a later entry.
Visible enemy challenge buffs and status tooltips
provide mechanics such as death effects when the game exposes them. The objective boss also
includes the same conditional phase HP thresholds shown by its native progress UI. These are
current native readouts, not a generated enemy guide or hidden future AI behavior.

Equipment retains its navigable tree; its focused item details use the custom
buffers above. There is no turn-forecast buffer; existing I/Shift+I controls are unchanged.

## Hazard layout

The title is `Hazard: {name}`. It is not repeated as a content entry.

Focused hazards in Scanner and Navigation cursor use the same entries below, without
an extra name or generic description entry. Scanner inspection works even outside the
selected hazard. Navigation cursor reviews a covering hazard when no ordinary object
is under the cursor; overlapping hazards remain individually available in the hazard buffers.

1. Geometry and facing use the [shared shape catalog](targeting.md) as one sentence, such as
   `Line 8 meters, 2 wide`, `Cone 60 degrees, 6 meters` or `Ring 2 to 5 meters from center`.
   Projectiles add `Hits first unit` and charges `Stops at first unit`. One facing phrase includes compass
   direction and clockwise degrees from north. Fully circular shapes have no facing. Banded circles
   include their authored/equal native damage-band boundaries and whether damage is stronger up close. Dynamic shapes use the current
   targeting index and native arc resolution rather than generic ability dimensions.
2. Grouped results use the aiming readout's formatter, with one entry per distinct result:
   `You and Ally: 20 damage`, then `Sparring Dummy 1 and Sparring Dummy 2: Affected`, for example.
   There is no separate affected-unit list. Equal results group; different damage amounts/types
   stay separate. Eligible targets without positive estimated damage read `Affected`; this does
   not claim a future activation. Auras group their eligible targets under `Affected` as well.
   The local player's group comes first, followed by other groups in ally/enemy order.
   Target checks use **actual positions**, native coverage, team filters, action status requirements
   and caster unlock gates. Dead, pending-spawn, despawned, suspended and other-arena units are
   excluded. No eligible targets says `Affects no units`.
3. `At cursor` appears only when the player is eligible at the cursor position and that result
   differs from their actual-position result (including being unaffected there). It is omitted
   for team-wide effects. Estimates use copied worlds and retain native distance scaling.
4. The native formatted ability/aura description appears once, last. Team-wide effects retain
   a separate timing/target-selection entry without repeating geometry, target names or description.

Shift+Space outside aiming uses these same geometry-first entries for each zone covering the character,
after the nearest step to one fewer hazard. Each layer of a banded circle counts toward that step.
The source identifies each block. The readout omits cursor estimates and keeps harmful zones before
helpful ones. Space while aiming retains the binding preview. Spawn markers use geometry and
their explanation, without affected-unit claims.

Overlapping hazards remain separate buffers. Hazard sources are available during the active
player turn; direct attacks belong to the source object's buffer. Telegraph keys include their
turn and ability so a later attack does not inherit a previous attack's review position.
Ground hazards use the same shared zone filter as sounds and cursor readouts, including active
blight/lava controllers whose ordinary unit viewer is hidden. Cursor coverage still uses native
targeting rather than the unit's center.

Team-wide effects use a non-geometric buffer with native timing, eligible units, effect and
conditional damage. They have no invented local boundary. Aura buffers now share `AuraZones`
eligibility with scanner and audio, including native removal, active/unlock and team gates.

## Integration

`UIManager.ReviewBuffers` owns the service from Start to Stop. This preserves plugin startup order
and keeps Game View as the bottom root. `Collection.Register(collect, priority)` returns an
`IDisposable` registration; cycle order follows registration and the lowest numeric priority wins
automatic selection. Keys must be unique and stable for each subject. Collection isolates failing
sources and logs errors. Callbacks run synchronously on Unity's thread via UI dispatch.

Selection is event-driven. Scanner actions select Scanner immediately, including reselecting the
same object or using scanner-follow mode. Deliberate cursor steps, scanner jumps, cursor reset,
explicit cursor inspection with K, and native binding activation select Navigation cursor.
UI focus changes select the focused control's preferred source; equivalent focus restoration
preserves the selected buffer and line. Incoming-damage readouts (I/Shift+I), automatic forecasts,
position/preview delivery and other status announcements do not move focus or select a buffer.

There is no buffer-selection ticker or context check before line review. Alt+Up/Down, Home/End
and sharing read the selected buffer's live contents. Newly available hazards, changed native
values and background readouts cannot take over a valid manual selection. Navigation hazards use
their stable hazard keys rather than the scanner's synthetic numeric IDs.

Availability is resolved live, without cached flags or a separate availability poll. If the selected
source disappears or becomes empty, the next review gesture enters an available fallback and
announces its name and starting or remembered entry without advancing it. The fallback priority
is focused items, Interface, Scanner, Navigation cursor, Hazards, Player, Run details, Chat, Events.
Collection/read callbacks resolve current state on Unity's thread without retaining pooled callback
components. Gameplay sources detach outside World.

## Verification

`script/test-buffers.ps1` (or `dotnet run --project tests/Buffers/BufferChecks.csproj`) checks live refresh, cycle/wrap order,
priority and silent selection, bounds, empty/vanished sources, registration disposal and callback
failure recovery, remaining movement, bearings and cursor preferences.
`script/test-buffers-hazards.ps1` runs the installed hazard target collector against isolated native
world fixtures, checking mixed-team/status-gated targeting, coverage and unit lifecycle filters
without launching the game.
`script/probes/VerifyReviewBuffers.cs` additionally exercises isolated Unity-thread UI and native
model fixtures: trapped-input global gestures, live Interface text, focus preservation, vanished-source
fallback, initial-press speech silencing, lifecycle, shape dimensions/facing, movement from native stats,
effect-visibility filtering, native per-ally target coverage, aura bounds and scaling-band boundaries.
Speech is intercepted and fixtures issue no world commands. Real run readouts, physical keyboard
behavior and audible output still need gameplay verification; see the development log for actual runs.

## Item review buffers

Ctrl+Enter (`PingEquipment`) pings the containing binding, consumable or vestige from any
screen exposing its item context and a valid native instance. Detail descendants, including
augments and sets, inherit their containing item. Data-only definitions and copied Chat
snapshots have no ping action, and trinket controls are unchanged. Consumable/vestige drafts
keep the action when their native instances are valid; new-binding and augment drafts do not.
Ping messages include their
description for incoming speech. See [Multiplayer pings](pings.md).

Focused bindings, ascensions, augments, vestiges, consumables and trinkets have
custom read-only buffers. These replace Interface for that item. Use the existing
Alt+Left/Right to select buffers, Alt+Up/Down to review entries and Alt+Home/End to
go to the first/last entry. They retain accessible focus and never activate an
item. There is no artwork shortcut: F2 retains its Player Stats behavior.

The [trinket artwork catalog](trinket-artwork.md) covers all 21 native trinkets.

Focus silently prefers the item's first buffer. Its title is the item's native
name, which is also the first entry. Artwork is a separate final entry. Detail
children inherit the nearest registered item context; augments have
their own context. Buffers are rebuilt on each review gesture using current data.
The ordinary Interface source remains available for other controls and empty slots.
Live refreshes of the focused item preserve the selected buffer and entry,
including when reviewing a trinket's related binding buffers.

Focused vestige set rows announce the earned set count, then introduce the thresholds with
**Set bonuses:**. Their review buffers give each threshold its own entry and include further
keyword explanations. The first threshold carries the header in the same entry.
### Entry order

Live charged bindings append **critical** immediately after the name in their first entry,
for example **Bonk, critical**, read from the native per-binding charge flag.
Static collection/draft descriptions do not invent a charge.

Bindings and ascensions:

1. Native binding name.
2. Native binding type, such as `Physical Binding`, with no `Binding type:` prefix.
3. Will cost, adjusted for a live equipped binding.
4. Remaining cooldown and total cooldown, such as `3 remaining, 5 turn cooldown`.
   The remaining part is omitted at zero, so a ready binding or static preview
   reads `5 turn cooldown`. The total cooldown entry is retained, including zero.
5. The effect description.
6. Status-effect explanations first, including nested status references.
7. Basic keyword and stat definitions together, in encounter order.
   Character totals are not added to these entries.
8. Artwork description.

Vestiges and consumables:

The [vestige artwork catalog](vestige-artwork.md) covers all 248 native Logbook
vestiges. The [consumable artwork audit](consumable-artwork.md) adds descriptions
for all 17 Logbook consumables and four illustrated definitions outside that list.

1. Native item name.
2. Rarity.
3. Description, including the combined primary/dynamic bonuses displayed by the
   native hover. Stat-only items still have this entry, such as
   `+20 Physical Damage` and `+1 Shielding` for Marbled Cuffs.
4. One entry per distinct set containing its name, earned set count and the
   thresholds under **Set bonuses:**. Each reached threshold is marked **Earned**.
   Counts come from the relevant owner's native set stats.
5. Status-effect explanations, including those referenced by set tiers.
6. Basic keyword and stat explanations together, in encounter order, without
   repeating bonuses already read in the description.
7. Artwork description.

Ground vestiges and consumables use this same entry order in the Scanner and
Navigation cursor buffers, except that the artwork entry is replaced by the
[world description](world-descriptions.md) of the item on the ground, when there is one. They resolve the current
loot entity on each review gesture, including its dynamic bonuses and the local
player's earned set counts. Stat-only items retain their bonus description.

Augments have name, rarity where supplied, description, recursive keyword entries
and finally artwork. A focused set row with its own buffer has its name first,
then its earned set count, individual thresholds and keyword entries. Other set
children inherit the containing item's buffer.
The [augment artwork audit](augment-artwork.md) covers all 380 definitions and
their binding-image reuse. Cards follow the pending/assigned sprite, while build
and Logbook children use their parent binding's preview illustration.
All supplemental keyword sections place status effects before the basic glossary,
preserving encounter order within each of those two groups. Cooldown, Critical
Charge, movement and stat definitions share the basic group; stats are not moved
behind other basic definitions. Classification uses the native status/helper
metadata. Native item contributions stay in
the description; each final stat entry contains its native name and definition.
Character totals are not added. Identical rendered definitions are read once even
if different native data IDs refer to them. Keyword captions prefer the item's
supplied helper metadata. A binding title never overrides a same-named status:
Hemorrhage under a binding explains the status, not the binding itself. Only
explicit native binding references create related trinket buffers.
Basic helpers marked by the game take precedence over same-named upgrade helpers.
For example, Movement explains the distance the player can move; it does not read
an unrelated `+20 Movement Per Turn` upgrade bonus.
Set-tier helpers are identified from native set membership. Their full text stays
in the set breakdown, even when a trinket lists those tier helpers as supplemental
hover helpers. Keyword traversal still follows them, so statuses such as Bleed
and Vigor and basic definitions remain available without extra “Eviscerator 2,”
“Eviscerator 3” or “Eviscerator 6” entries.
As in the native tooltip, only the first helper supplies a tier's description.
Secondary helpers can be actual status definitions, such as Molten's Burn; these
remain keyword entries rather than being hidden as tier text.

Trinkets:

1. Native trinket name.
2. Description.
3. One entry per associated or referenced set with its name, earned set count
   and thresholds under **Set bonuses:**.
4. Status-effect explanations.
5. Basic keyword/stat definitions in encounter order, without added character totals.
6. Artwork description.

Each referenced binding adds a separate subsequent buffer with the binding layout
above. Binding descriptions and their nested keywords are kept in that binding's
buffer. Duplicate binding and set references produce only one of each.

### Artwork and tooltips

All 176 [binding artwork descriptions](binding-artwork.md) are available. Live
binding icons follow the owner's native visual override. Cards follow their
requested/assigned asset identity so base-art previews stay base-art previews.
Vestige, trinket, augment and consumable artwork is also available through their
linked catalogs. Items without inspectable artwork or authored prose say
**Artwork description unavailable**; the system does not infer it from an item name.

Accessible item tooltips now use the same item renderer and ordering as buffers,
with artwork, rarity, full set breakdowns and the entire basic glossary omitted.
Rarity remains in existing item labels and in buffers. Tooltips retain the binding
type without a prefix, Will cost, conditional cooldown text, native bonuses,
effect description, status-effect explanations and special ability definitions
such as Heat, Full Charge and Hazard Aura, including nested references. The filter
excludes native basic/stat helpers rather than requiring a visible status effect;
special helpers retain encounter order after statuses. Tooltip keyword roots
must be referenced by the item's own description; supplemental helpers resolve
those references but do not add unrelated explanations. Nested special/status
definitions are still followed. Vestige tooltips introduce set names with **Sets:**.
They list the names only. Focused set children have their own
full breakdowns and status/special explanations. Their descriptions begin with
the earned set count because the row label already supplies the set name; buffer
entries retain the name. The item's buffer also retains
full set details and their keyword explanations. Referenced trinket bindings
form named sections using that same tooltip layout. Unlock costs remain available
on locked trinkets. Structural quest headers retain their quest requirements and
reward summaries; individual reward items use the shared item tooltip layout.

The shared traversal follows native replacement/data-name references, styled
captions and supplemental helpers in encounter order. It expands nested
references and deduplicates them. Buffers keep both status effects and basic
definitions; tooltips keep only status-effect explanations. Native visual
tooltips are not patched.

### Integration and verification

`Buffers/ItemBufferSources.cs` registers a weakly owned resolver for each widget.
The nearest resolver on the focus path supplies fresh native data and stable
item keys. `ReviewBuffers` registers the typed source before Interface at higher
selection priority. Existing UI roots, navigation and shared speech dispatch are
preserved. Collection runs synchronously on the game thread.
The optional `Widget.DescriptionOverride` supplies the live accessible tooltip;
ordinary widgets retain their normal Description. Returning null falls back to
that description. Screen refreshes can update source descriptions without
overwriting the shared renderer or changing focus.

Coverage includes aspect starters, drafts and comparisons, replacements,
Equipment, party and results builds, explicit result cards, Logbook collections
and rewards, dialogue rewards, the trinket catalogue and daily challenge trinket
previews. Passive notifications continue through Events.

`script/test-item-buffers.ps1` exercises header ordering, nested/cyclic keyword
references, styled captions, related binding identification, set counts and all
tier helpers, earned thresholds, buffer cycling, inherited context and focus.
`script/test-binding-artwork.ps1` checks the installed artwork catalog and F2's
restored stats behavior. `script/test-buffers.ps1` covers the shared collection.
These checks do not launch Unity. The game's pooled localization and combat
values need live Unity/Mono verification; offline fixtures do not exercise those
runtime paths. See the development log for actual checks performed.
