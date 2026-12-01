# Item review buffers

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
## Entry order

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

## Artwork and tooltips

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

## Integration and verification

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

`scripts/test-item-buffers.ps1` exercises header ordering, nested/cyclic keyword
references, styled captions, related binding identification, set counts and all
tier helpers, earned thresholds, buffer cycling, inherited context and focus.
`scripts/test-binding-artwork.ps1` checks the installed artwork catalog and F2's
restored stats behavior. `scripts/test-buffers.ps1` covers the shared collection.
These checks do not launch Unity. The game's pooled localization and combat
values need live Unity/Mono verification; offline fixtures do not exercise those
runtime paths. See the development log for actual checks performed.
