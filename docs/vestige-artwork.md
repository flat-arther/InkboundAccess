# Vestige artwork

## Coverage

Reviewed on 2026-11-06 using the existing October 27 asset extraction and the
matter-of-fact [screen artwork rules](screen-artwork.md). The catalog contains
248 descriptions, one for every vestige in the native Logbook list `QAgrXo76`.
The list follows `LogbookScreen.InitializeInternal` through each loot ticket's
equipment reference. It excludes quest-only and other equipment definitions
outside that list. Consumables have a [separate artwork audit](consumable-artwork.md).

The [description catalog](data/vestige-artwork-descriptions.csv) records native names,
stable item IDs, large sprite names and the authored English text. The
[image mapping](data/vestige-artwork-player-art.csv) records all 496 normal/large
references, original sprite GUIDs, extracted paths and SHA-256 hashes. All
references resolve, and the 248 large crops have distinct hashes. These are
distinct files; that does not establish that every visual detail is unique.

## Extraction and visual review

Run `script/inventory-vestige-artwork.ps1` from the repository root. It writes
the mapping, PNG crops, native-size large review sheets and small/large comparison
sheets into `tools/local/vestige-artwork/`. Regeneration does not overwrite the
authored descriptions or documentation catalogs.

The extractor reads the native English equipment table as UTF-8, validates each
sprite's original GUID and its texture GUID, and converts Unity's bottom-origin
rectangles to top-origin coordinates. Vestige sprites have fractional rectangles
and variable dimensions. Their enclosing integer rectangles retain the outer
pixels and source alpha. No image is generated or reconstructed. Review sheets
show the large crops unscaled; comparison sheets scale both resolutions to
64 pixels for subject matching only.

All 248 large crops were visually inspected, and all 248 normal/large pairs
were compared. Their subjects and principal motifs match. Descriptions cover
the depicted objects, colors, shapes and visible markings. They avoid claims
about unseen surfaces, gameplay effects, animation or the final UI frame.
`CardUI.Set` selects equipment's `AssetAddressIconLarge` for the native card.
Final runtime masking and crop verification remain pending, as does freshness
against the installed game's assets.

## Description audit

A second pass on 2026-11-06 inspected all 248 large crops individually, rather
than relying on the initial overview grids. Thirteen ambiguous crops also
received threefold nearest-neighbor enlargement. Enlargement makes the source
pixels easier to inspect; it does not recover additional detail. This is a
second review by the same assistant, not an independent visual assessment.

The [audit record](data/vestige-artwork-audit.csv) identifies each inspected item and
source crop hash, the inspection method, and whether a correction was identified.
For all 48 revised entries it preserves the previous wording, revised wording
and the reason for the change. The other 200 entries had no correction identified
in this pass; that status is not a guarantee of accuracy.

Substantive corrections include Marbled Cuffs' single gauntlet, the fruit cluster
in Nydas' Golden Touch, The Emerald Leaf's open glove, and the glove shapes in
Miser's Purse. Other revisions correct counts, attachment positions, page contents
and color claims. Uncertain anatomy, material properties, tiny lettering and
hidden-item totals are omitted or described through visible shapes. For example,
Victor's Chits contains additional thin stacked tags, so its description no longer
asserts an exact total. Wit’s Book of Magic no longer has an inaccurate cover-title
transcription.

The localized text and authoring catalog must match for all 248 items. Automated
checks establish that mapping and source-file integrity, not the truth of the
visual interpretation. Final in-game crop/mask and extraction freshness checks
remain pending.

## In-game readout

The existing [item review buffer](buffers.md) resolves
`artwork.vestige.<native item ID>` in `assets/locale/en-US/ui.json`. Each
description accompanies rarity in the first entry. The shared adapter reuses
it across equipment, drafts, replacements, party/results builds and Logbook
items. Accessible tooltips continue to omit artwork.

Use the existing Alt review controls. No player controls were added or rebound.
Items outside this catalog retain the existing unavailable-description fallback.
No game launch or desktop input is required for offline extraction and review.
