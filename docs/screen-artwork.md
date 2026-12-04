# Screen artwork descriptions

## Scope and status

The [consumable artwork audit](consumable-artwork.md), completed on 2026-11-09,
covers all 31 usable/world-item definitions. Its 21 descriptions include all 17
Logbook consumables. Seven definitions reference an unavailable atlas and three
archived potions have no sprite references; these gaps are explicitly recorded.

The [augment artwork audit](augment-artwork.md), completed on 2026-11-09, maps all
380 augment definitions and 1,807 main/bonus references. Augment cards reuse binding
illustrations. All 168 player binding/ascension images were visually rechecked;
descriptions now follow the displayed card image in augment review buffers.

Initial file inventory made on 2026-11-05 from the existing 2026-10-27 asset
extraction. The subsequent [binding artwork pass](binding-artwork.md), updated
2026-11-06, maps the Logbook's 42 base bindings, their 126 ascensions and eight
alternate icons, with descriptions for all 176 large images. No game launch,
screenshots or 3D rendering was needed. Installed-game freshness remains unchecked.

The [vestige artwork pass](vestige-artwork.md), reviewed on 2026-11-06, adds
descriptions for all 248 vestiges in the native Logbook list and maps their
496 normal/large image references. Descriptions use the existing item buffers.

The [trinket artwork pass](trinket-artwork.md), audited on 2026-11-07, covers
all 21 native trinkets and maps their 63 image references across three resolutions.
The second visual pass corrected six descriptions and records previous text and
reasons. Descriptions use the existing item buffers. Installed definition payloads match;
image-bundle freshness and final runtime masks remain unverified.

The [cosmetic artwork pass](cosmetic-artwork.md), audited on 2026-11-06, covers all
503 cosmetic and 17 bundle definitions, mapping 1,582 effective image references.
Its 542 descriptions include separate wide nameplate banners. Two visual passes
and a correction record accompany the catalog. Definitions match installed shared
payloads; image-bundle freshness and final runtime masking remain unverified.

The [Aspect Selection audit](aspect-selection.md#appearance-and-artwork) covers eight banner
crops and five visible backgrounds. It also documents the separately captured 3D previews.

[screen-artwork-files.csv](data/screen-artwork-files.csv) lists 5,256 extracted image
files, grouped by source folder. This is a discovery inventory, not a list of
5,256 screen illustrations. It deliberately includes model textures and effects
for later triage. Its rows retain their initial unreviewed status; binding review
is recorded in the linked topic and its separate catalogs. Atlas/sprite-sheet flags are filename
heuristics only. Paths are relative to
`decompiled/assets/unity/ExportedProject/Assets/`.

| Source group | Image files | Initial interpretation |
| --- | ---: | --- |
| Art/UI/Abilities | 26 | Binding icon atlases, including resolution variants |
| Art/UI/ClassSelect | 7 | Aspect banner/icon atlases and five named background images |
| Art/UI/Trinkets | 63 | 21 numbered icons at 64, 128 and 256 pixels |
| Art/UI/Accessories | 14 | Item artwork candidates; mapping pending |
| Art/UI/Cosmetics | 1,823 | Cosmetic image candidates and atlas; duplicate/variant review pending |
| Art/UI/Quests | 12 | Quest artwork candidates |
| Art/UI/EndRun | 16 | Results artwork and icon candidates |
| Art/UI/LevelPassStore | 5 | Store artwork candidates |
| Art/UI/Logbook | 3 | Logbook artwork candidates |
| VFX/Emotes | 31 | Emote image sheets; separate frames from animation claims |
| Texture2D | 2,563 | Mixed flattened exports, UI atlases, model textures and possible duplicates |

Other folders are retained in the CSV. Counts are files, not sprites, distinct
artworks, available player items or approved descriptions. NPC portraits and
loading illustrations have not yet been isolated.
Their coverage is not established by these folder counts.

## Description rules

Adapted from the Rules section of
`D:/games/Accessibility-mod-template/Accessibility-Mod-Template/docs/great-work-descriptions.md`.

- Describe the displayed image and crop, not the imagined full scene or a 3D
  object's unseen surfaces. Inspect the highest-resolution matching source.
- Start with the subject or object and prioritize distinctive, recognizable
  details. Use game-confirmed names where useful. Do not infer identity, lore,
  function, material or emotion merely from a filename or item name.
- Keep wording factual and informative. No praise, fame hooks, invented
  symbolism, narrative embellishment or speculative detail. Omit uncertain detail.
- Do not repeat the item name, statistics, rarity or other information already
  announced by the interface unless needed to make the description intelligible.
- Use present tense, third person and complete sentences with subjects and verbs.
  Do not address the player or refer to a viewer.
- Give each sentence one idea. Avoid semicolons, dashes, parentheses, ellipses
  and slashes. Split sentences with more than three commas. Use at most one
  comparison and one colon, the latter only for a list. Avoid stacked hedges.
- Use American spelling, spell out numbers below ten, avoid abbreviations and
  all-caps prose, and end with a period. Preserve official names correctly;
  the source guide's ASCII-only rule is not a reason to corrupt a game name.
- Simple icons and objects: one to three sentences, roughly ten to sixty words.
  Open with the depicted object rather than "This artifact is".
- Fuller illustrations: target three sentences, maximum four, roughly forty
  to eighty words. Identify the subject/composition first, then the principal
  details, followed by relevant color, lighting or visible surface qualities.
  Do not pad simple images to reach the target.
- Historical artist, medium and artistic-tradition openings from the source
  guide do not transfer automatically to Inkbound. Do not invent them.
- A static emote image description does not assert animation speed, duration,
  order or looping. Those require separate playback verification.
- Keep source/crop evidence and uncertainty notes outside spoken prose. Translate
  only finalized English and retain its structure. Use existing localization.

## Proposed work

1. Trace native screen image assignments to gameplay definitions, asset GUIDs,
   exported sprite metadata and texture files. Record stable data ID, native
   name/localization key, screen context, sprite rectangle and source resolution.
   Verify source freshness before treating this as the current game's catalogue.
2. Separate actual screen images from model textures, fonts, UI frames and
   effect textures. Consolidate resolution copies and identical artwork while
   preserving distinct crops and variants. Produce counts of unique artwork and
   mapped player entries, with unresolved references explicitly listed.
3. Extract native sprite crops without generative reconstruction. Make labeled
   reference sheets for discovery and inspect individual images for authoring.
   Follow native aspect ratio, orientation, alpha and masking; check runtime
   display only where the final crop/composition is unclear.
4. Pilot one aspect's static artwork and starting binding images, several trinkets
   and one emote image. Draft descriptions with source notes for style review.
5. Expand to binding/card art, trinkets, vestiges and consumables, then other mapped
   aspect, NPC, cosmetic, quest, store and results artwork. Order may change after
   mapping establishes actual availability. No promise of unique augment artwork.
6. Integrate a shared localized catalogue with the focused widget's description
   flow. Propose the exact interaction before adding controls. Verify item-to-text
   mappings, missing-description behavior, focus and speech. Reuse descriptions
   across screens when the artwork and displayed crop are equivalent.

The initial discovery inventory changed no runtime code or controls. The linked
binding, vestige and cosmetic passes document their subsequent runtime integration
and verification separately.
