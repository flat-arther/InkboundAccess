# Augment artwork

## Audit and coverage

Audited on 2026-11-09 against decoded definitions, native UI code, extracted
sprites and the installed shared-data payloads. Augments have artwork, but their
cards reuse binding illustrations. There is no separate illustration for each
augment's gameplay effect.

| Scope | Count |
| --- | ---: |
| Augment definitions | 380 |
| Definitions linked to player bindings | 378 |
| Unlinked definitions | 2 |
| All main/bonus binding-to-augment links | 1,807 |
| Links on player bindings and ascensions | 1,512 |
| Player bindings and ascensions with augment links | 168 |
| Distinct large status-effect fallback images | 37 |
| Distinct helper icon references | 42 |

The [definition inventory](augment-artwork-inventory.csv) records every augment's
native English name and name key, effect/helper IDs, helper icon, large fallback
image and localized description key. The [link inventory](augment-artwork-links.csv)
records every `MainUpgrades` and `BonusUpgrades` reference on every ability
definition, including non-player definitions. Player scope follows the existing
Logbook/starter/ascension [binding inventory](binding-artwork.md).

`0IOfudf3` (Infused Fist's unused critical upgrade) and `byRJt6s5` (Runic Strike's
unused movement upgrade) have no main/bonus binding links. Their fallback and
helper artwork still resolve. The inventory does not claim these are obtainable.

## Native image selection

- `CardUI.Set(AbilityUpgradeData, ...)` delegates to its status-effect overload.
  That overload starts with `StatusEffectData.AssetAddressIconLarge`, then replaces
  it with the supplied binding's `AssetAddressIconLarge`. Drafts supply the
  binding resolved from the ability-in-use handle. Ascended bindings consequently
  use their ascension illustration, even when the upgrade's fallback is base art.
- This augment overload does not apply `AbilityDataVisualStateOverride`.
  An active Runic Strike or Mission Leader status therefore does not select an
  alternate augment card illustration.
- Logbook preview uses that same card overload with the selected binding.
  Its augment list entries show labels and rarity-colored pips, rather than
  individual augment illustrations (`AugmentCollectionEntryUI.Set`).
- Native helper/status hovers can use the helper's small icon. All 380 references
  resolve to the existing binding artwork catalog, including some references
  whose source is 256 pixels despite being used as a small helper icon. These
  references are recorded separately from the card's main image.
- `AbilityUpgradeData.AssetAddressIcon` itself returns a description key in the
  native code. It is not a reliable sprite reference; this audit follows the
  status-effect and helper references consumed by the actual UI instead.

Some generic upgrades have placeholder-looking fallback images from a different
binding. Their descriptions follow the actual sprite; the mod does not infer
the subject from the augment's name or copy its gameplay effect into the art text.

## Visual review and descriptions

All 168 player binding/ascension large crops were compared with the existing
descriptions in seven sheets of 24 images, displayed at their native 256-pixel
size. Subject, pose, colors and distinguishing motifs were checked. No wording
corrections were identified. The [visual audit](augment-artwork-audit.csv) records
each crop, SHA-256 hash, description, review date and sheet. All fallback and helper
images belong to the already reviewed binding catalog; no new image prose or
duplicate localization strings were needed. Normal/large pair review is recorded
in the binding topic.

The runtime [sprite map](../assets/augment-artwork.json) maps native GUID-and-sprite
addresses to the existing `artwork.binding.*` localization keys. It retains all
352 normal/large and alternate references from that catalog. Unknown image
identities use the localized unavailable message.

## Accessible review

Augment [item buffers](item-buffers.md) attach the artwork to the first entry,
alongside rarity when supplied. Existing Alt review controls apply; no controls
were added or rebound. Accessible tooltips continue to omit artwork.

Cards use their pending native sprite address first, then their assigned sprite
name after loading. A pending address always wins over an older assigned image,
so review is available before the image or its fade finishes. Equipment, party
builds, results builds and Logbook augment children resolve the current parent
binding's base illustration, matching the native augment card preview policy.
Standalone effects use their own large fallback image. These paths do not change
native visuals, focus, root lifetime, draft eligibility or animation callbacks.

## Regeneration and verification

Run `scripts/inventory-augment-artwork.ps1` from the repository root. It writes
`links.csv`, `inventory.csv` and `sprites.json` under `.local-tools/augment-artwork/`.
It reads every augment definition and all main/bonus links and fails on missing
player descriptions, names, helper images or fallback descriptions. Copying these
generated files to the documented inventory/map is a separate reviewed step.

`scripts/test-augment-artwork.ps1` regenerates and compares those records, checks
the visual audit and all 352 crop hashes, validates installed localized text and
the installed sprite map, compares the relevant installed definition payloads,
and exercises the installed resolver for pending, assigned, ascended and unknown
images. Existing item-buffer and binding-artwork checks cover shared behavior.
The completed checks verified 1,348 installed binding/augment/effect/helper
payloads and passed 708 augment lookup checks, 64 item-buffer checks and 14
binding-artwork checks.

Build/install completed directly with `scripts/deploy.ps1 -NoRestore`, with zero
warnings or errors. No game was launched and no desktop input was sent. Final
Unity masking, live navigation and image-bundle freshness remain unverified;
matching definition payloads do not establish image-bundle freshness.
