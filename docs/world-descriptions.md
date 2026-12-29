# World descriptions

Descriptions of how objects and rooms look in the game world. Text follows the
[world description rules](world-descriptions.md).

## Controls

| Default key | Action ID | Action |
| --- | --- | --- |
| X | `ScannerDescribeTarget` | Describe the selected scanner object |
| Shift+X | `ReadZoneDescription` | Describe the zone at the cursor when the camera follows it, otherwise at the character |

Both can be remapped. Each says when there is no description. Alt+X is unassigned. Shift+X uses
`NavigationCursor.AudioCenter`, so it follows the same live camera choice as audio, including while aiming.

Scanner and navigation cursor buffers end with the same object description. They leave it out when
there is none. In-world items, such as vestiges on the ground, never use card artwork there.
Cards, inventory and other UI items keep their artwork descriptions.

## Players

Select a player with Comma or Shift+Comma, then press X to describe their appearance. The readout
uses the player's in-world skin tint, hairstyle, hair colors and face paint. It shares the prose with
[Current Appearance](appearance.md#current-appearance) and adds the headwear, outfit and weapon
cosmetics equipped on the world model. Headwear replaces hair. For one eye design at neutral
placement, the readout includes paint when the combination has been checked in the game. It
describes recognizable crosses and the designs visible under the chef's hat. Where headwear
obscures the shape, it can still report the visible paint color. Equipped wearables without an
audited description use their localized name when available.
A revival orb uses its own identity in the scanner and has no player appearance readout.

The readout also describes the Head Effect, Back Effect and Kwill when their world effects are
active and visible on the selected player. It describes an active Trail in terms of what it
leaves as the player moves, including when you inspect them at rest. Empty slots and hidden
effects contribute no text.
Both review buffers use the same description. Current Appearance is the customization preview
for skin, hair and face paint.

When the headwear and outfit both use “They wear,” the description combines them in one
sentence with “along with.” Any additional details stay in their own sentences. Worn weapon
pieces such as guards and gauntlets use wearing language in a separate sentence. Shardglobes and
similar weapons with a verified hovering model are described floating nearby. Carrying applies
to weapons that may be in hand or stowed.

The worn-equipment audit used native preview overrides in an isolated offline session. Four
angles per item covered 122 headwear, 34 outfit and 158 weapon definitions. Weapon captures
include the worn view and a separate pass of the attached weapon with the rest of the model hidden.
The 312 descriptions exclude the starter body placeholder, which has no visible outfit, and one
weapon placeholder with no wearable asset. Local evidence and stable IDs are in
`tools/local/appearance-captures/worn/` and `tools/local/appearance-captures/worn-weapons/`.

The headwear and face paint audit checked 16 eye designs on each of four pieces: the Gourmet's
Toque, Valkyrie's Helm, Scribe's Stealth Mask and Skullcap. A review of the previous cyan cross
captures verified recognizable crosses with 15 additional pieces. Local renders and the pilot's
ID mapping are in `tools/local/appearance-captures/headwear-paint/`. Custom placement, mirrored
designs, overlapping layers and other unchecked combinations keep the headwear description.

On December 2, 2026, a separate accuracy pass compared all 312 descriptions against the
saved views. Seventy-two items received enlarged angle checks. The pass revised 9 headwear,
7 outfit and 16 weapon descriptions and confirmed the two placeholder exclusions. The
[item-by-item audit](data/worn-cosmetic-description-audit.csv) records the evidence, earlier wording
and corrections. Its `player_readout` column records each item's standalone phrasing. The audit
used saved renders and covered one compatible aspect per item.

The [cosmetic effect audit](data/cosmetic-effect-description-audit.csv) covers all 16 Head Effects,
9 Back Effects, 20 Trails and 24 Kwills, including unowned cosmetics. It records text keys and
local renders. Head Effects, Back Effects and Kwills were captured on an offline world model.
The Trail captures used the native running preview and checked additional angles and animation
samples. Scribbles Paw Prints did not render visibly in the preview or during an offline run,
so its description covers only the paw design verified in the effect textures.

## Data

`assets/world-descriptions.json` maps game identities to text keys in `assets/locale/en-US/ui.json`:

- `room:<chunk data ID>` for rooms. `room:<chunk data ID>:narrative` is the narrative part of the Atheneum.
- `data:<data ID>` for an object whose look isn't determined by its model alone. It is checked first.
- `model:<asset address>` for every object using that model. Loot uses `AssetAddressLoot`, its model
  on the ground, not its wearable model or icon.

Models are shared widely, so addresses avoid repeated entries. In game version 1.1.2, the 175 units
with a model use 82 models, the 560 interactables use 530 and the 330 equipment items use 27 ground
models. One pouch covers 255 equipment items. These counts include unused definitions, so they don't
show what players meet.

`src/Exploration/WorldDescriptions.cs` looks up current game data on each request and keeps no
native objects. Hazards, auras and combat areas have no descriptions.
`script/test-world-descriptions.ps1` checks mappings, text and coverage records offline.
[world-descriptions.csv](data/world-descriptions.csv) records the evidence and review for each identity.
Its `status` values are:

- `described`: checked twice and mapped.
- `pending`: drafted, but not checked a second time. It has no text or mapping yet.
- `held`: its look changes in ways that one text can't cover yet.
- `none`: there is nothing to describe. The notes say why.

`in_play` shows whether the final text has been compared with normal play. It names the views for the
first prologue Nib & Bin, the invulnerable prologue Inkling and `Prologue_Combat3`, which all matched.
Every other described row says `not checked`. The captures of Prologue_Spawn matched the fixed layout,
scenery and lighting in normal play, but its final text hasn't been compared with a new view.

There is no text for individual boss phases or object states yet, so shared text must fit all of them.

## Capture process

Use a separate profile from [tutorial testing](tutorials.md), offline, hidden and muted. Never
use a normal save or cheats. Images go in the gitignored `tools/local/world-captures/`.

1. At the main menu, add the game's `EventLoadScene` for the lighting scene and wait for it to load.
   Then do the same for the room. Direct `SceneManager` loads don't work, because the game unloads
   scenes it didn't register. `script/capture-rooms.ps1 -Lighting <scene> -Rooms id1,id2` does this
   for a batch. It saves a wide view and a grid of gameplay views of each room, then unloads the room.
   Run `script/check-room-scenery.ps1 -Rooms id1,id2` at the main menu too (see Room scenery).
   If it lists animators, capture the room again with `-HideAnimated` before calling anything fixed.
2. For single shots, run `script/capture-world.ps1` with `name,x,y,z,yaw,pitch,distance,fov` shots.
   The gameplay view is yaw 45, pitch 45, distance 37 and field of view 20. Take a wider view and
   close views too.
   Frame shots from chunk bounds, because backdrop meshes are far larger. Long shots fade into fog.
3. Run `script/capture-models.ps1` with `name=address` pairs for models. Each sheet shows the front,
   one side, the back and the gameplay angle. It turns scripts off on the temporary copy and poses each
   animator in its shortest-named idle clip. Check the reported poses, since some models have none.
   These sheets have no post-processing. Their lighting comes from the loaded scene and isn't
   evidence of color on its own. Load a lighting scene first, or models come out almost black.
   `-Hide "Part;Part"` leaves out named parts, such as tall beams that make the model tiny. Use new
   names, because an existing image with the same name is overwritten without a warning.
4. View every image, write from it, then compare the text with the images again.
5. Unload the scenes with `EventUnloadScene`. Check for leftover scenes or objects and new log errors.
   Watch memory during large batches, and restart the game between them if it keeps growing.

Keep each image's subject, scene or address, camera, lighting and game version in the review record.

## Method test, 2026-12-01, game 1.1.2

- **Rooms work.** Prologue_Spawn (`jsPUJRAY`) and Vengewood_Combat1 (`goF8C8Lu`) rendered clearly.
  In normal play on the test profile, Prologue_Spawn had the same position and rotation as the
  direct load. At the same camera position, fixed layout, scenery and lighting looked the same. Small
  floating pieces had moved, and the player was visible.
- Normal play had 520 renderers in the prologue scene, 412 of them mesh renderers. The direct load
  had 429 and 394. The differences haven't been identified, so descriptions don't cover anything
  that isn't in the direct-load captures.
- **Some models work alone.** The melee Inkling rendered with its sword in hand after its prefab's
  disabled animator was turned on. The shared loot pouch was also clear. Its purple edge isn't
  described, because it may be an effect.
- **Some need capturing in place.** In a sample of 60 unarchived interactable models, 35 had no mesh.
  Others had only highlights or effects, such as the gambling interactable, whose capture was blank.
  The Keymaker's three body meshes use the game's `InkFades` material. Its look still needs checking
  in its room.
- Loading the Vengewood lighting removed the prologue scenes. After the Vengewood scenes were
  unloaded, only the three original scenes and no capture objects remained. No new errors were
  logged. Allocated memory went from 309 to 396 MB during the model captures.

## Room scenery

- Fixed scenery is under `ChunkRoot/Visuals`, or `BlueprintRoot/Visuals` in the Atheneum.
  Interactables are under `ChunkRoot/Data`.
- `check-room-scenery.ps1` first skipped components on the `Visuals` object itself. It now includes them,
  and was run again on all 139 room and bridge scenes described. Only the two Log bridges have any there
  (`Animator` and `AnimatorUpdater`). The same 41 scenes have animators as before, so no text changed.
  The only meshes outside `Visuals` are the 13 bridge `ParticleCollider` meshes below.
- `check-room-scenery.ps1` lists active, enabled, non-particle renderers outside those `Visuals` objects.
  It also lists behaviours on scenery, apart from common lighting, footstep and navigation types.
- The first 121 rooms described had no such renderers outside `Visuals`. Behaviours listed in every area
  were `ExitPortalAnchor`, an empty class, in boss and miniboss rooms, and an `Animation` on the spawn
  arch in spawn rooms. In the first 72 rooms (all but Menagerie), there were no others.
- Menagerie also has `Animator` and `AnimatorUpdater` on the shaft (CrewsQuarters Combat0 and
  RuinedShrine), the dynamo (CrewsQuarters Combat1 and AbilityDraft) and the orrery (Bridge Miniboss).
  The dynamo and orrery also have a `StudioEventEmitter`. Exported clips with matching names only rotate
  parts, and the shaft's also move them. The clips the live animators use weren't confirmed. Texts
  leave out the machinery's position and movement.
- In CreatureContainment Combat1 and CrewsQuarters Combat0, every mesh renderer found uses `Simple Lit`,
  which has no built-in animation. The query didn't identify the tanks and screens, or check for scripts
  or other material changes, so it isn't confirmed that their green liquid, dark shapes and blue screens
  never change. Other Menagerie rooms weren't checked. Both rooms have steam particles, so the white
  wisps are left out.
- The ten Prologue and Void rooms have `Animator` and `AnimatorUpdater` on block clusters named
  `Island_*`. They were captured again with every renderer under an `Animator` hidden. In the main
  captures, the clusters include the tall pillars in Prologue_Spawn, both Void Intro spawn rooms and
  behind the Boss2 gate. Drafts had described some of them as fixed, so they were removed. How
  far the clusters move isn't known, so Prologue_Spawn's text covers only the opening in the floor where
  one stands.
- In six of those rooms, the blocks use `UhnShaderEnvironment`. Their brightness also differs between
  captures of the same room, so texts leave it out. The two interstitials differ only in brightness in
  the wide views, so they share the same text.
- Void_Intro_End has scenery that appears twice, with one copy under an object with a cutscene name. Its
  position wasn't measured, and Void_Intro_Unranked wasn't checked for this. Both texts cover only what
  shows in the captures framed by the room bounds.
- Of the 15 villain rooms, 11 have animators: all but Kraken Combat, Shadow's arena, Shadow Intro and
  Unbound Intro. Those 11 were also captured with every renderer under an `Animator` hidden, and their
  texts use only scenery that remains. Kraken Shop, Shadow Shop and Raven Combat, Intro and Shop were
  compared only in wide views. In Unbound Shop, a large dark island and a striped arch are missing from
  the hidden view. Debris there also moves between captures, so hiding may not be the cause.
- The Unbound rooms are surrounded by floating debris that differs between captures. The scenery check
  doesn't cover lighting scenes, so those texts cover only the floor and what stands on it.
- **Changes during the villain fights haven't been checked**, so the arena texts may not fit every phase.
- **The surface around RadiantMarket and Menagerie isn't shown to be water.** Each lighting scene has
  an `InkVoid` object whose material uses the `InkOcean3.0` shader. A name filter found no separate
  water surface in RadiantMarket Combat2, the only room checked for one. RadiantMarket texts say
  "liquid", and Menagerie texts leave the surface out.
- `HollowedLabs_PostBoss` had nothing to list. Of the 16 bridges, all but the two Stone Age2 ones have an
  `Animator`. None of those 14 has a controller, and their scenes have no timeline or legacy animation.
  Exported clips named `BridgeReveal` exist. No decompiled C# file contains that name, but code can play
  a clip without naming it, so what plays them isn't known. The bridges are described as captured. Only
  one Prologue bridge has been seen in normal play. Its middle block and the two smaller blocks at its
  near end match, but its far end was mostly out of view.
- 13 of the bridges have a `ParticleCollider` mesh. It was inspected only in Bridge_Log_EW, where it is
  a flat plane with a transparent particle material. No separate plane was seen in the bridge views.
- The Atheneum has no unexpected meshes. Its bindery machine is animated. Three hub views were repeated
  with animated parts hidden: the book wheel and green frame disappeared, but the round opening and the
  lower floor of bookcases remained. All its views face the same way, so near walls aren't shown.
- The narrative area is `UnboundStudy_Geo`, at about -127 to -77 on x and z. That is outside the bounds
  in the chunk definition. It was also captured from the opposite side, because two of its walls are
  mostly wooden panels. `Cinematic01_Geo` is a separate cutscene copy of the library and isn't described.
- `WorldDescriptions.At` uses each navigation mesh's own bounds, not those in the chunk definition.
  Whether the Atheneum's mesh covers the narrative area hasn't been checked.
- **Limits:** the check doesn't find controllers elsewhere that change scenery. It also doesn't cover
  disabled renderers, particle effects or normal play.
- Texts leave out parts that may change: exit and matching center emblems, purple gate parts, the
  glowing spawn emblem, the boss platform's center, floating bits, backdrop and ragged edge colors,
  loose colored dots in the RadiantMarket, Kraken and Unbound rooms, glowing pools and streaks in the
  SilentPromenade and Shadow rooms, and colored light on the floor in Menagerie. Kraken texts also
  leave out the surface around the rooms.

## Lighting

- Edges uses `Lighting_Forest_Edge`, ProvingGrounds `Lighting_Forest_ProvingGrounds`, Vengewood
  `Lighting_Vengewood` and Menagerie `Lighting_DerelictStarship`. RadiantMarket, Barrows and
  FirstThawFestival use `Lighting_Waterways_Main`. SilentPromenade, HollowedLabs and RuhnstoneCore use
  `Lighting_Magma_Main`. The Prologue, the Void Intro stages and both interstitials use
  `Lighting_Prologue`, except `Void_UnboundIntro_Stage`, which uses Forest Edge. The Kraken, Raven and
  Unbound stages use `Lighting_Villain_<name>`, and Shadow uses `Lighting_Villain_Ruhnstone`. Stages can
  share rooms. Some of these stages use placeholder rooms and may not be playable.
- `Edges_Event_Merchant` was captured under forest, waterways and magma lighting, and
  `Edges_NPC_Gardener` under forest and magma. The scenery described kept its colors, while the
  backdrop and ragged edge colors changed. The Stone Age2 bridges (forest and magma), Wooden bridges
  (ProvingGrounds and waterways) and Prologue bridges (Prologue and all four villain scenes) kept what
  their texts describe. Other rooms and bridges were captured under only one lighting scene.
- Forest Edge, Magma and Atheneum list the same key, fill and rim unit lights, so model sheets made
  under them aren't independent color checks. For Forest Edge and Atheneum, only light names, types,
  strengths and masks were compared, not colors or directions. Ambient light,
  post-processing on models and stage or boss lighting in
  normal play haven't been checked.

## Coverage, 2026-12-01

- **Rooms:** 123 described: Menagerie 24, Edges 18, ProvingGrounds 15, the villain arenas and their
  Void rooms 15, Vengewood, RadiantMarket and SilentPromenade 13 each, other Void rooms 7, Prologue 3,
  `HollowedLabs_PostBoss` and the Atheneum. Its narrative area and 16 bridges also have texts. With
  59 unit models, the loot pouch, 76 character and related object models, and 220 other object
  models, that makes 327 texts for 496 identities. All of them are installed. The CSV also has 42
  held identities and 226 with no description.
- **Other objects:** 428 more models (417 interactables, 10 pickups and the totem) were audited. These
  counts include unused definitions. 220 are described, using 110 new texts and some existing ones,
  20 are held and 188 have no description. They cover chests, shrines, fountains, potions, keys,
  breakables, Atheneum scenery, statues, memories, totems, story books and more.
  - 244 models were captured under both Forest Edge and Atheneum lighting. The capture script reported
    no errors, but some images are blank or show placeholders. Colors are unconfirmed, and any that only
    show in overexposed front views are left out.
  - Captures with no pixel more than 24 levels apart were grouped. Not every model in a group was
    opened. Each unopened one in the object texts has captures identical to an opened one under both
    scenes. Scripts are off in captures, so this doesn't rule out changes in play.
  - No description: 153 have no visible mesh in the prefab, 21 are used only by test, debug or trailer
    objects and weren't captured, 13 captures are blank, and one model (used by the two
    `NPC_CombatTestSign` definitions) isn't in the asset catalog. Four blank captures were opened. All
    13 were then checked, and every pixel under both scenes is the background color.
  - Held: nine use `InkFades`. Three portal effects and the Repository wall change shape between
    captures. Three single-purchase boards are black from most sides. A gray ball and a gray cylinder are
    probably placeholders. Two Nib & Bin models mostly face away and use different meshes from the
    clear captures.
  - Texts leave out loose particles, possible highlight edges, whether lids and doors are open, whether
    candles are lit, and keys that can be taken.
  - **Used objects:** stat fountains, healing, potions and keys use 15 models and 18 definitions. Each
    state machine has an unusable state that a transition enters and none leaves. By the code, used ones
    leave the scanner. This wasn't tested live or checked for other objects, and looks may change before
    the state does. A potion in its usable `ActivatedState` stays listed.
- **Characters:** the list has 113 models: 76 described with 30 texts, 18 held and 19 with no
  description. It was built from definitions marked as NPCs or with "NPC" in the name, so other
  interactables may be missing. It also includes books, a desk, a tree and flowers.
  - Held: 17 use the `InkFades` shader, seven of which have captures that haven't been opened. The other,
    `GardenerFlowerFinal`, has meshes that the capture doesn't show.
  - No description: 16 have no visible mesh in the prefab, and three aren't in the asset catalog:
    `b09d926501cd5cf48a0e45fbaa5906b6`, `7c40a67e4ae10ae4bb444004de512458` and
    `dc78b0654153e5646979ef1e8ba7b419`. A first request for those three logged three
    `InvalidKeyException` entries.
- **Bridges** are also chunks, so they use room mappings. In normal play, Shift+X read one Prologue
  bridge's text with the cursor on it, but wasn't pressed while the character was on it.
- **No room description:** `Void_UnboundIntro_End` (`Dp77j7os`) is an unfinished test layout of plain gray
  blocks. `vX2YEhqn` (`Placeholder_Miniboss`) shares the RadiantMarket_Miniboss scene with `YtNqtxWD`,
  which is described. The placeholder's chunk bounds are empty, and it has no sockets, entities, spawn
  points or exits, so it is probably never entered. Its navigation mesh wasn't checked. Barrows,
  FirstThawFestival, HollowedLabs and RuhnstoneCore refer to it. Chunks used only by deprecated, test or
  trailer stages are skipped.
- **Units:** 46 texts cover 59 models. Raven, Shadow's head and Kraken are described from their main
  body meshes. Phase effects and material changes during their fights haven't been checked.
- **Held:** Unbound has five bodies that change by phase. The Mimic has four rigs, the Slimpe egg has
  one-, two- and three-egg states, and it's not known which parts of Quillion's damaged look change.
- **No description:** 17 unit models: 4 placeholders, 2 bombs, 4 flat puddles, 6 without a visible
  mesh and the missing MoltenCore asset. Don't request that address
  (`ea10a79b9d6af174daac61c3910fdfce`) again, because it logs `InvalidKeyException`.
- **Loot:** only the shared pouch is described, from one image. Its lighting wasn't recorded.
- **Character captures** use only `Lighting_Atheneum`, loaded first. At the main menu the only lights
  are for the character preview, which the capture camera leaves out, so models come out almost black.
  The first attempt was made that way. It is kept in `npcs-unlit` and isn't evidence. Front views are
  overexposed, so colors were also checked in the other views. The cause of that wasn't checked.
- **Matching variants** have no pixel that differs by more than 24 levels out of 255 from the capture
  they were compared with. Captures turn scripts off, so a match doesn't rule out changes in play.
  `GardenerWilt` lists the same mesh and material names as `GardenerLab`, with no wilt-specific script.
  The six other Nib & Bin variants, `TinkererFinalPlea` and `TroubadourFinalPlea` were compared by eye.
  Tall beams were hidden for the study and well Scribe models.
- **Replaced capture:** the original Inkwell Nib & Bin image was overwritten by another model with the
  same file name. The current image is a new capture of the Inkwell model.
- **Character corrections:** the first batch was published with mistakes that closer variant views
  showed: shoes instead of sandals on the Underborn, several straps and curled boot toes on the Tinkerer,
  and the Troubadour's hair over one side of the face. Ten texts and the variant mappings in the second
  batch were published before they had been checked against reopened sheets. That check also changed
  Unbound's hair. None of the uncorrected texts were installed.
- **Object reviews:** seven wording changes to the first object batch were published without being
  printed first. The sheets were in view then, but three of the changed texts weren't compared with
  them again until later, and passed. Batches 4 and 5 were published and installed, marked as checked
  twice, with their texts and sheets in context but no recorded comparison. One wording change in batch
  4 hadn't been printed. Both batches were then compared with reopened sheets. That changed five texts
  (the StarCaptain statue, small lockbox, totem stones, large cage and Menagerie book) and moved the
  three portals to held. The fixed version replaced that build. The first batch's notes on used
  fountains and matching models were published before either was checked. Both claims were then
  checked, and the notes were corrected before that batch was first installed.
- **Not started:** the other loot models, and text for single boss phases and object states.
- **Second pass:** some texts were compared with sheets already viewed, without opening every original
  image again. Larger sheets were shrunk when viewed, and full-size originals were opened for only
  some rooms. Fog hides parts of some wide views.
- **Bridges and PostBoss:** these 17 texts were first published before their second pass was complete.
  The five still unchecked (PostBoss, and both Ruhnstone and Prologue bridges) went back to pending. They
  were published again after PostBoss's closer views and the other Ruhnstone direction had been opened,
  and the Prologue text had been changed to two sentences.
- **Reviews that were redone:** RadiantMarket and SilentPromenade were first marked reviewed before
  every sheet had been opened again. Both went back to pending until all 26 texts had been compared with
  their sheets. The session log shows each RadiantMarket and Menagerie text or its file in context when
  its sheet was opened for that check. Working notes said that RadiantMarket Combat3 and eight Menagerie
  texts were drafted without images, but the log shows their sheets were opened first. The eight
  were still checked again in a separate pass.
- Those reviews changed RadiantMarket Combat4 and Spawn, and several Menagerie details: hatches, cages,
  lamps, stool colors, a wheel that had been called a gauge, and lanterns and traps that had been
  described as standing or lying. "Water" was then removed from both areas, without opening the
  RadiantMarket sheets again.

## Live test, 2026-12-01

Tested on the separate offline profile with the window hidden and the game muted, using the build
with 91 identities (31 rooms).

- All 91 identities loaded, and each had text. This doesn't show that live objects match them.
- X said when nothing was selected, and said "No description" on a room without one.
- The prologue had nothing described, so two temporary mappings in memory gave other descriptions to
  its room and to Nib & Bin. X read them both, and Shift+X read the room's. This tests speech, not
  whether a description belongs to its subject. Restarting removed the mappings.
- The position used by Shift+X moved to the cursor and back when the camera choice changed. Both
  positions were probably in the same room, but that wasn't checked. **Two rooms with different text
  haven't been tested.**
- Alt+End read the description as the last line of an object buffer. Alt+2 and Alt+3 said nothing
  when sent through the bridge, where `2` and `3` were sent as the key names. `Digit2` and
  `Digit3` worked in the second session below. In this session, **neither the scanner nor the
  cursor buffer was confirmed**.

A second session used the build with 200 identities on the same profile, also hidden and muted:

- All 200 identities loaded, 140 of them for rooms, bridges and the narrative area.
- In Prologue_Spawn, Shift+X read that room's real description with no temporary mappings. It read the
  same text with the camera on the character and on the cursor. Its position changed with the camera.
  That both positions were in that room is inferred from the matching text.
- X said "No description" for Nib & Bin, who had no text in that build.
- Alt+`Digit2` read "Scanner: Nib & Bin" and Alt+`Digit3` read "Navigation cursor: Nib & Bin" once the
  cursor was there, and "No active navigation cursor buffer" before that. Both buffers ended with the
  object's name. They weren't tested on different objects or with a description.
- **Open issue:** walking to Nib & Bin with Backspace stopped twice with "Stopped. Route blocked." after
  about half a meter. After single W, D, S and A presses, only the A press had changed the position
  when it was read. The cause isn't known. The description changes don't touch movement code, but an
  older build wasn't tried. The third session has more.
- After the movement tests, neither the mod log nor `Player.log` had errors or exceptions.

A third session used the build with 276 identities on the same profile, hidden and muted, with no
temporary mappings:

- All 276 identities loaded. The installed texts and mappings are the same as the project's.
- X read Nib & Bin's description, and the scanner and cursor buffers both ended with it.
- With the camera on the cursor, Shift+X read the bridge from Prologue_Spawn. With the camera back on
  the character, it read Prologue_Spawn. Position checks gave the same rooms.
- On the way to `Prologue_Combat3`, the text at the character's position changed to the bridge, then the
  new room. Shift+X read the new room there, but wasn't pressed while the character was on the bridge.
- In the first fight, X read both Inkling Jabbers. The scanner buffer was on one and the cursor buffer
  on the other, so each follows its own target. Both Jabbers use the same text.
- While aiming a binding, Shift+X read the room and X read the enemy. The cursor's position wasn't
  recorded. The player and cursor were probably in the same room, so this doesn't show which position
  Shift+X uses while aiming. Aiming was cancelled.
- Nib & Bin's front view, both views of the invulnerable Inkling and one wide view of `Prologue_Combat3`
  match their texts. The other Inkling and the bridge were only partly in view. The images are in
  `inplay-prologue`.
- No captured speech asked to interrupt. The only logged error, in both logs, came from sending the
  bridge an invalid key name.
- **Open issue:** walking to Nib & Bin, Normal Battle and, inside its room, Begin Combat worked. Walking
  to either passage marker said "No route to that position", and so did walking to Begin Combat from
  Prologue_Spawn. The bridge can be crossed, because holding D crossed it. The causes of these failures
  and the earlier "Route blocked" aren't known. An older build still hasn't been tried.
- **Not tested:** Shift+X while aiming at another room, ground loot without card artwork, the narrative
  area, and other rooms, characters, enemies and objects.

A fourth session used the build with 496 identities on the same profile, hidden and muted. All 496
loaded, and the installed texts and mappings are the same as the project's. Pressing Play resumed the
test profile's own prologue fight, where the lookup at the character's position gave
`Prologue_Combat3`'s text. X and Shift+X weren't pressed. No loaded object there used a new mapping,
so **none of the 220 new mappings have been tested on a live object**.

## Order of work

1. Build the feature and describe a trial batch: enemies, a boss, characters, interactables, loot,
   two combat rooms and a room used in several stages.
2. Continue with enemies and characters, then rooms one stage at a time, then other objects.
3. Compare rooms from each stage with normal play, and capture models that need their room.

## World description rules

Rules for describing objects and rooms in the game world. [World descriptions](world-descriptions.md)
covers the feature, capture process and coverage. Card and menu artwork follows
[Screen artwork](screen-artwork.md).

### Evidence

- Write only from saved captures of the running game. Use extracted files to find and list
  subjects, never as evidence of how something looks.
- Every claim needs a capture that clearly shows it. Use a close capture for small details.
- Recapture anything dark, hidden, cropped or too small. Check that the camera moved. If it still
  isn't clear, leave it out and record the gap.
- A blank capture, a highlight mesh or a default rig pose isn't evidence of an object's look.
- A model captured alone shows only what its prefab contains. Check materials, equipment, effects
  and phases set by game code in place before describing them.
- Make a second pass over every description against its saved images. Record the images and result.
- A direct scene load shows built-in scenery. Mark rooms unconfirmed until checked in normal play.

### Content

- Describe appearance, not meaning. Leave out purpose, ownership, lore and mechanics. Don't repeat
  the game's text or the object's name unless it is needed to make sense.
- Invent nothing and soften nothing. Describe gore plainly.
- Start with what identifies the subject. Give striking details and summarize the ordinary ones.
  Use concrete nouns, shapes, colors and materials that are clearly visible.
- Quote readable lettering exactly, without translating it. Don't guess what glyphs mean.
- Don't give compass directions or distances. Use relative placement only.
- Don't imply a way through without checking navigation data. Say when something striking is out
  of reach.

### Rooms

- Include only fixed scenery. Leave out characters, loot, interactables, socket contents, route
  choices, bridges, exits and anything else that can change.
- Leave out lighting, and colors it changes, unless each stage has its own version. The same room
  can appear under different lighting.
- Don't call the surface around rooms water unless that is confirmed. Check its object and material.
  Leave it out, or say "liquid" when the layout needs it.
- Don't give rooms new names. Rooms share text only when captures show that they match.
- Describe each disconnected part of a room separately. The Atheneum and narrative area share one.

### Objects and characters

- Describe NPCs with visible features such as skin tone, build and facial details alongside
  clothing and equipment. Check the game's portraits against multiple model angles when
  lighting washes out colors. Use dialogue and quest text to confirm gender, and leave
  concealed features out of the description for that version.
- Give enemies and characters their own descriptions, based on their lasting look. Leave out the
  captured pose, animation, highlights, status effects and other temporary states.
- For lasting changes such as boss phases, choose a version from live game state. The fallback must
  be true of every version.
- Player appearance text uses current world customization and the hairstyle and face paint
  captures from [Appearance](appearance.md). Check headwear before describing hair and face paint.
- Objects sharing a model can share text. Use a data ID override when they look different.
- A dropped item's description covers what is on the ground, not its card artwork.

### Style

- Use complete sentences, present tense, third person and American spelling. Give each sentence one
  idea, and end it with a period.
- Avoid dashes, parentheses, semicolons, ellipses and slashes. Don't mention a viewer, camera or image.
- Use one to three sentences for objects, up to four for bosses, and two to five for rooms.
