# Trinket artwork

## Coverage and review

Reviewed on 2026-11-06 from the existing October 27 extraction using the
[screen artwork rules](screen-artwork.md). The catalog contains 21 descriptions,
covering every trinket in the native Cabinet of Trinkets scene order. All 21
decoded definitions are non-WIP and match the installed shared-data payloads.

The [description catalog](data/trinket-artwork-descriptions.csv) records native names,
stable data IDs, large sprite names and English text. The
[image mapping](data/trinket-artwork-player-art.csv) records all 63 references at
64, 128 and 256 pixels, original sprite GUIDs, exported source paths, rectangles,
crop dimensions and SHA-256 hashes. All references resolve. `CardUI.Set` uses
`TrinketData.AssetAddressIcon256` for the native card.

All 21 large crops were inspected individually at native size. Review sheets
also compare each large crop with both smaller resolutions; the depicted
subjects match. The [review record](data/trinket-artwork-audit.csv) preserves the
description, inspection method and hashes of all three source crops per item.

## Second-pass description audit

On 2026-11-07, all 21 finished descriptions were compared with their individual
large source crops again. Six ambiguous icons also received threefold
nearest-neighbor enlargement: Blessing of Kwills, Boon of the Godscourt, Essence
of Quillion, Scales of Infinite Potential, Talons of Cyn and Union of the Needless.
Enlargement aids pixel inspection without recovering additional detail.

Six descriptions were revised. Blaze of Brigid no longer asserts engraving or
suspension. Blessing of Kwills has a curled central mark, rather than a crescent.
Boon of the Godscourt's red shapes no longer receive an unsupported sleeve
identity. Scales of Infinite Potential places the gold squares beside the pale
forms. Talons of Cyn describes the white points and green base without assigning
jaw anatomy. Union of the Needless identifies the orange badge's hammer.

The review record preserves every pre-audit description, the final text, a
per-item result, review notes, correction reasons and the inspected large crop's
hash. The original review date and method are retained separately. No correction
was identified for the other 15 entries; this does not guarantee their accuracy.
This is a second pass by the same assistant, not an independent visual review.

Descriptions cover visible subjects, colors, shapes and markings. Uncertain
materials, identities, functions and meanings are omitted. They describe static
icons, without claims about animation or unseen surfaces. Image-bundle freshness
against the installed game and final runtime crop/mask verification remain
pending; matching definition payloads does not verify image-bundle freshness.

## Regeneration and verification

Run `script/inventory-trinket-artwork.ps1` from the repository root. It writes
`player-art.csv`, original texture crops and labeled comparison sheets into
`tools/local/trinket-artwork/`, without overwriting the authored catalogs.
It resolves original sprite identities through `m_RenderDataKey`, validates
texture GUIDs and bounds, and converts Unity's bottom-origin fractional
rectangles to enclosing integer crops. Source alpha is retained. No image is
generated or reconstructed. Large review images are unscaled; the smaller
versions are fitted to 64 pixels for subject comparison.

After direct deployment, run `script/test-trinket-artwork.ps1`. It checks all
21 source/installed localized descriptions, 63 mappings and crop hashes, review
records, native scene membership, definition references and installed definition
payloads. It also checks second-pass record completeness, correction status and
the audited large crop's hash. `script/test-item-buffers.ps1` checks the existing shared readout flow.
These checks validate integration and source integrity, not visual interpretation.

## In-game readout

The existing [item review buffer](buffers.md) resolves
`artwork.trinket.<native data ID>` from `assets/locale/en-US/ui.json`. Artwork is
the first trinket entry, followed by the native effect, sets and explanations.
The shared adapter reuses it for the Cabinet, equipment, party and results
trinkets. Accessible item tooltips retain their existing content.

Use the existing Alt review controls. No controls were added or rebound, and
no focus or refresh behavior changed. Unknown IDs retain the existing
unavailable-description fallback. Extraction, visual inspection and verification
were performed without launching the game or sending desktop input.
