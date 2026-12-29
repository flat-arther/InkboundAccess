# Cosmetic artwork

For the appearance of equipped models during world inspection, see
[Player world descriptions](world-descriptions.md#players).

## Corrections, 2026-12-29

All five locales now include the 98 motions and their shared templates, the
paw print design, six revised equipment descriptions and revised Thumbs Up
artwork. The motions describe visible gestures without assuming a clap for
Applause or ears for Kawaii. The review below preserves the original findings.

## Description review before corrections, 2026-12-29

The [review CSV](data/cosmetic-description-review.csv) lists each cosmetic ID
once per surface, with findings first. It includes all 503 cosmetic definitions
and 17 bundles, regardless of ownership. The 54 definitions with
`promoDlcOrIgnoreItem` set include promotional or ignored items as well.
The flag alone cannot identify DLC membership.

| Surface | Reviewed entries | Findings |
| --- | ---: | --- |
| Icons and wide nameplates | 520 + 22 | One ambiguous expression |
| Equipped items | 314 | Two errors, four omissions, two intentionally empty starter models |
| Effects | 69 | Scribbles Paw Prints has only a generic line with its name |
| Emote motion | 98 | Six errors, one omission, two uncertain gestures or shapes |

Of 1,023 entries, 1,020 have specific English descriptions. For the missing
trail, the paw textures show four toes and a rounded pad. Neither the running
preview nor the offline movement capture establishes its in-world appearance.
For Scribbles, the kitten circles the feet, so the shared emoji introduction
puts it in the wrong place. For other emojis, “near the raised hand” allows
for images that overlap or move below the palm.

Checked the installed definitions and 1,582 image mappings. Compared English
text with store crops, banner art, selected size variants, worn model views,
effect captures, emote strips and emoji sprite frames. Cross-checked the
[motion records](data/emote-animations.csv) against saved clip metadata.
Reviewed means no discrepancy stood out at that scale. Sampled frames can
miss brief gestures, and equipment can be obscured by the wearer. The review
does not cover every aspect, angle or lighting condition.

German, French, Japanese and Simplified Chinese have all the English artwork,
worn and effect keys. Each lacks the 98 motion strings and the shared emoji
introduction, so those use English fallback. Only key coverage was checked
outside English. The CSV records findings before any wording changes.

## Coverage and evidence

Reviewed and audited on 2026-11-06. The catalog covers every extracted
`CosmeticData` definition (503) and `CosmeticBundleData` definition (17), including
prototype/default entries. This is definition coverage, not a claim that all
520 entries can currently be obtained or purchased. The native names and stable
data IDs are retained in the [description catalog](data/cosmetic-artwork-descriptions.csv).

There are 542 authored descriptions: 520 icon descriptions and 22 separate wide
nameplate descriptions. The [image mapping](data/cosmetic-artwork-player-art.csv)
records all 1,582 effective image references: 520 normal, 520 large, 520 store
and 22 nameplate images. All resolve. Their crops have 1,561 distinct SHA-256
hashes. Distinct hashes establish different files, not different subjects.

The mapping follows `CosmeticData.AssetAddressIconLarge` and
`AssetAddressIconStore` fallbacks, and the corresponding bundle getters.
`CosmeticsScreenVisual` uses normal icons for choices, large icons for equipped
appearance slots, and normal icons for equipped emote slots. `EmotePlayScreenVisual`
uses large icons. `StoreItemUI` uses store images, while `StoreFocusUI` uses a
large icon alongside a wearable/emote preview or the separate nameplate image.
Bundles use full-figure normal/large icons and bust-like store portraits.
Descriptions shared between resolutions describe their common visible clothing
and ornaments without assuming identical framing or pose.

## Extraction and visual audit

Run `script/inventory-cosmetic-artwork.ps1` from the repository root. It writes
PNG crops, a generated mapping and comparison sheets into
`tools/local/cosmetic-artwork/`. It does not overwrite the authored catalogs.
It indexes original `m_RenderDataKey` identities, checks named atlas subobjects,
and follows texture GUIDs through exported PNG metadata. Crops use Unity's
bottom-origin rectangles converted to top-origin coordinates, enclosing their
fractional edges and retaining source alpha. Source rectangles may overshoot
texture edges by a few millionths of a pixel; only overshoot within 0.001 pixel
is clamped. Larger bounds errors stop extraction. No artwork was generated.

The initial visual pass inspected all 520 store images and compared every
normal/large subject alongside them. The second pass rechecked every store crop
at its native extracted size beside its draft description. The 22 wide nameplates
received two unscaled visual passes separately from their square icons.
Big Imp's store image and all three Bubble Kwill resolutions also received
individual inspection to resolve uncertain fangs and bubble counts.
These are two passes by the same assistant, not an independent assessment.

The [audit record](data/cosmetic-artwork-audit.csv) records each description's source
kinds and hashes, inspection method and outcome. It preserves the original text,
new text and reason for all 43 revisions. The other 499 descriptions had no
correction identified. That outcome is not a guarantee of perfect interpretation.
Corrections include Bubble Kwill's two bubbles, High Five's single raised hand,
leaf headwear previously called hair, dark eyes previously called sunglasses,
and unsupported background colors introduced by the dark review sheets.
The four blue Mahjong tile descriptions distinguish the visible character shapes
without inventing translations. Static emote/effect images do not establish
animation timing, movement order, looping or in-world behavior.

`script/test-cosmetic-artwork.ps1` checks all catalog, localization, crop-hash,
original sprite-identity and audit links. It also compares the current installed
FlatBuffer payloads with the exact extracted payloads for all 520 definitions.
Those payloads matched on 2026-11-06. The Unity image exports still come from
the October 27 extraction. All six recorded decompiled assembly hashes also match
the installed game. Image-bundle freshness has not been independently
re-established. Final in-game masking, presentation backgrounds and 3D wearable
or effect appearance were not verified by this static-image audit.

## Readout and controls

`Screens/CosmeticArtwork.cs` adds artwork directly to accessible tooltips for equipped
Cosmetics slots, open dropdown choices, direct Emotes buttons, store items,
bundles and bundle contents. It uses `artwork.cosmetic.<data ID>.<kind>` keys in
the existing English localization table. Normal, large and store keys remain
explicit even when they share wording. Missing items or variants use the existing
unavailable-description fallback. None has no artwork and cannot inherit
the equipped slot's artwork.

Cosmetics have no custom review buffer. Artwork is the tooltip's description text,
with native description/assignment text retained and separate parts joined by
newlines. Wide nameplate artwork is included in the same tooltip with its localized
caption. The shared tooltip/focus behavior announces this text normally; the
ordinary Interface buffer can review it through the existing Alt controls.
Reading never assigns, plays, saves or purchases anything. No controls were added
or rebound. Mounted widgets are retained, and current slot/option data is resolved
on demand.

Verification: direct build/install completed without warnings or errors.
The installed artwork fixture passed 15 checks covering variant lookup,
unknown/missing fallback, direct tooltip text, live assignment changes, None
isolation, normal/large variants, bundles, wide nameplates, retention of native
and assignment text, newline separation and unchanged focus. Existing HUD/store
checks also passed. The original integration passed the 44 review-buffer checks;
the tooltip revision removes its custom buffer provider.
These checks use managed native data and installed adapters; no game launch,
desktop focus change, cosmetic assignment, emote playback or purchase occurred.
