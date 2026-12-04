# Consumable artwork

## Coverage

Audited on 2026-11-09 using native definitions, localization, UI code, exported
sprites and the installed addressable catalog. The three lists consumed by
`LogbookScreen.InitializeInternal` contain 10 potions (`O0OTMWII`), seven fish
(`BhXuVmxK`) and zero keys (`rxpyO1SQ`). All 17 Logbook entries now have artwork
descriptions in their [item review buffers](buffers.md).

The broader audit covers every equipment definition whose native type is
`Usable` or `WorldItem`, including quest items, archived potions and older usable
items outside the Logbook. This matches the shared item renderer's consumable
artwork category. Inclusion in this inventory does not establish obtainability.

| Scope | Count |
| --- | ---: |
| Definitions audited | 31 |
| Logbook consumables | 17 |
| Illustrated definitions described | 21 |
| Nonempty normal/large references | 49 |
| Extracted image references | 42 |
| Definitions referencing an unavailable atlas | 7 |
| Archived definitions with no sprite references | 3 |

The [definition inventory](data/consumable-artwork-inventory.csv) records native names,
name keys, equipment types, Logbook membership and explicit gaps. The
[image mapping](data/consumable-artwork-player-art.csv) records sprite names, original
GUIDs, large-image fallback flags, crop paths, SHA-256 hashes and whether
the atlas GUID appears in the installed catalog's decoded key data.
The [description catalog](data/consumable-artwork-descriptions.csv) contains all 21
authored descriptions. No gameplay descriptions or item labels were replaced.

## Image selection and gaps

`InventoryItemUI` uses `EquipmentData.AssetAddressIcon`; `CardUI` uses
`AssetAddressIconLarge`. The equipment getter falls back to the normal icon only
when the large reference is null. An existing reference with empty fields returns
an empty runtime string; it does not fall back. The seven older items below have
such empty large references, so the mapping records only their normal reference.
The 21 illustrated definitions have both normal and large references.

Beyond the 17 Logbook entries, descriptions cover Plated Key, the illustrated
Jade Key (`hwyYMjVE`), Elder Lapi and an unnamed archived potion (`hawAOM2R`).
Elder Lapi uses an accessory atlas, although its native equipment type is
`WorldItem`; it consequently belongs to the consumable artwork category.
The archived potion retains its empty native name. The mod adds only its image
description and does not invent a player-facing item label.

These seven definitions reference six sprites in `UI_Atlas_Loot_64px`, whose
GUID `f08e7f2a8d60e6d468dbf47980f8f646` is absent from the installed addressable
catalog's decoded key data and whose sprites are absent from the extraction:

| Native name | Definition ID |
| --- | --- |
| Gardener's Shears | `6Hbxqn5J` |
| Health Potion | `7mIWsUwG` |
| Carver's Chisel | `byLnfWRQ` |
| Incendiary Explosive | `j23dQ8fb` |
| Kwill Charm | `jaDnKRBU` |
| Jade Key | `o3bfjObG` |
| Fishing Pole | `YSKhNXWQ` |

The unavailable Jade Key is a different stable item ID from the illustrated
Jade Key; it does not borrow that description merely because the names match.
Three unnamed archived potions (`00KfyWM6`, `JyrF5oPp`, `LrtsESHx`) have neither
normal nor large sprite references. All ten gaps retain the localized
unavailable-description fallback. Their appearance has not been inferred from
names, gameplay effects or the icons of related bindings.

## Visual review

All 21 large images were inspected first in an unscaled overview and then
individually at native resolution. All 21 normal/large pairs were compared side
by side at 64 pixels; their subjects and principal motifs match. Descriptions
cover visible subjects, poses, colors and markings, following the
[screen artwork rules](screen-artwork.md). They avoid inferred materials,
gameplay effects and unseen details.

The [audit record](data/consumable-artwork-audit.csv) includes all 31 definitions,
source hashes, review methods, previous text, final text and reasons. The
second pass revised Plated Key to describe its notched bit rather than assert
a single tooth; the other 20 descriptions had no correction identified. This
was a second pass by the same assistant, not an independent assessment.

## Runtime integration

Descriptions use `artwork.consumable.<native item ID>` in
`assets/locale/en-US/ui.json`. The existing shared equipment renderer already
resolves this category, so no new input binding, screen root or runtime patch
was needed. Artwork accompanies rarity in the first buffer entry across
Equipment, drafts, replacements, party/results builds, Logbook and item rewards.
Accessible tooltips continue to omit artwork. Existing Alt review controls apply.

## Regeneration and verification

Run `script/inventory-consumable-artwork.ps1` from the repository root. It writes
`inventory.csv`, `player-art.csv`, source PNG crops, an unscaled large review
sheet and a normal/large comparison sheet under `tools/local/consumable-artwork/`.
It validates original sprite/texture GUIDs and converts Unity's bottom-origin
rectangles to enclosing image rectangles while retaining source alpha.
Regeneration does not overwrite authored descriptions, audit records or locale.

`script/test-consumable-artwork.ps1` regenerates and compares the inventories,
checks all descriptions against source and installed localization, verifies
crop/audit hashes and explicit gaps, compares all 31 equipment and three native
list payloads with the installed game, and exercises installed artwork readouts
and unavailable fallbacks without Unity. It also checks the native getter's
distinct null/empty reference behavior. It passed 26 checks; the shared
item-buffer suite passed 64 checks. Direct deployment succeeded with zero build
warnings or errors.

No game was launched or desktop input sent. Final in-game masks, live navigation
and image-bundle freshness remain unverified. Definition payload matches and
catalog GUID presence do not establish that an extracted texture is unchanged.
