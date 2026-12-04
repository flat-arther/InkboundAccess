# Binding artwork

## Sources and status

Authoring and native-crop review, 2026-11-06. These descriptions cover still
binding artwork, following the matter-of-fact style in
[screen artwork](screen-artwork.md). They describe visible details rather than
casting animations or gameplay effects. English names come from native localization.

The reviewed scope follows the game's Logbook collection: its draftable binding
list (`6hsNhmUC`) plus every aspect's starter bindings. Following each binding's
native ascension references produces the following coverage.

| Artwork | Count |
| --- | ---: |
| Starter bindings | 24 |
| Other base bindings in the Logbook list | 18 |
| Ascensions | 126 |
| Status-dependent alternate images | 8 |
| Described large images | 176 |
| Mapped normal and large image references | 352 |

All 352 references resolve to extracted crops. All 176 large PNGs have distinct
SHA-256 hashes. This establishes distinct extracted files, rather than a general
claim that every visual detail is unique. The descriptions cover all 42 base
binding families and their three ascensions each. They do not cover augment
icons, vestige effects, enemy abilities, targeting indicators or casting effects.

The broader [definition inventory](data/binding-artwork-inventory.csv) still contains
338 icon-bearing ability definitions, including internal and non-binding effects.
Its four unresolved sprite references belong to vestige or set effects outside
this binding collection. They do not block these descriptions.

## Extraction and review

Run `script/inventory-binding-artwork.ps1` from the repository root to regenerate
`tools/local/binding-artwork/bindings.csv`, `player-art.csv`, individual PNG crops
and the starter overview `starters.png`. Copying regenerated inventory CSVs into
`docs/` is a separate authoring step. Regeneration does not overwrite descriptions.

The script reads decoded definitions, native English tables and exported sprite
rectangles. Unity's bottom-origin rectangles are converted to top-origin image
coordinates. Crops retain source alpha. Normal and large references are extracted
separately, including enabled visual-state overrides. No artwork is generated.

All 176 large crops were visually reviewed in grids at their native 256-pixel
size. All 176 normal/large pairs were also compared side by side at 64 pixels.
The visible subjects and motifs match across each pair; the small and large
exports differ in resolution and edge coverage. Descriptions therefore avoid
claims about the surrounding frame or crop shape. Review corrected details from
the initial reduced starter sheet, including Stitch's single trapped creature
and Constrict's lowered hands.

The [player artwork mapping](data/binding-artwork-player-art.csv) records every
normal/large reference, crop path, hash and alternate-state condition. The
[description catalog](data/binding-artwork-descriptions.csv) contains the authored
text keyed by binding ID and image variant. The same text is presented below by
binding family. These are visual descriptions, not replacement binding tooltips.

## Alternate artwork and integration

Runic Strike and its ascensions change icons when status effect `S0aIsqf3` has
at least one stack. Mission Leader and its ascensions use status effect
`XqvItWko`. The native check is `AbilityDBHelper.TryGetAbilityVisualOverride`.
Both the hand (`AbilityUI.SetAbility`) and tooltip (`TooltipUI.Set`) use this
check. Alternate descriptions are recorded beneath their corresponding images.

Ascensions have their own ability definitions and image references. Descriptions
must follow the resolved ability definition and active visual override, rather
than treating ascension as only a different card frame.

The descriptions are now localized and available through custom item review
buffers. In-game crop, mask and state-selection verification remain pending. The assets come from the
existing October 27 extraction; freshness against the installed game has not
been checked. The mod builds and installs directly into the game. No game launch
was needed for the offline checks.

## Artwork in review buffers

Bindings and ascensions include artwork in the first entry of their
[custom item buffer](buffers.md), attached to the native binding type.
Use the existing Alt review controls. F2 retains its Player Stats action.
The 176 localized descriptions remain keyed by binding ID and alternate variant.
Live builds use the owner's native override; cards use their requested/assigned
asset identity without waiting for a visual load or fade.

## Descriptions

## Chainbreaker

### Eruption family

**Eruption** (`aq8sMHHq`): A dark figure bends one arm above its head inside a broad spiral of pink, orange, and yellow light. Angular purple rays fill the background.

**Spirit Corruption** (`NBzCFPrF`): A dark creature with crossed eyes staggers inside a thick yellow-green outline. A second creature stands behind it amid floating green drops.

**Chi Overload** (`EpE9gngw`): A dark clenched fist rises in front of a vertical yellow beam. Turquoise outlines mark the fingers, with small yellow drops beside the wrist.

**Tethering Surge** (`VbjAUrpA`): A large fist extends from the upper right toward a smaller dark figure. Turquoise bands radiate from a ring around the wrist, and a white branching mark crosses the smaller figure's chest.

### Infused Fist family

**Infused Fist** (`en6FcnYh`): A large dark figure punches a smaller creature with long upright ears. A white and yellow burst spreads from the smaller creature's torso, and crosses mark its eyes.

**Supercharged Fist** (`RThcNWK8`): Two dark creatures with long upright ears recoil around a central white burst. A raised hand reaches in from the left, and crosses mark both creatures' eyes.

**Equalizing Fist** (`928hHSIo`): Three large fists point toward a dark creature from the left and right. Pale blue bursts surround the creature against a purple and turquoise background.

**Finishing Fist** (`Edo2Ejoh`): A dark fist outlined in turquoise fills the center between two smaller figures. Yellow crosses and crossing pink lines surround them.

### Runic Strike family

**Runic Strike** (`c1MVGCPC`): A dark figure punches to the right with a large rectangular fist. Jagged yellow and orange streaks spread behind the extended arm.

**Alternate artwork** (status `S0aIsqf3`): A dark figure punches to the right with a large rectangular fist. Jagged white and pink streaks spread behind the extended arm against a purple background.

**Reckless Lunge** (`XTAUetqg`): A dark figure lunges to the right with one fist extended and both feet off the ground. Orange outlines trail behind the body against a yellow burst.

**Alternate artwork** (status `S0aIsqf3`): A dark figure lunges to the right with one fist extended and both feet off the ground. Pink outlines trail behind the body against a white burst.

**Twinlash** (`YEqTAHnt`): Two pale yellow curves cross the torso of a dark creature with long upright ears. A white starburst marks the crossing point against an orange background.

**Alternate artwork** (status `S0aIsqf3`): Two pale pink curves cross the torso of a dark creature with long upright ears. A pink starburst marks the crossing point against a purple background.

**Death Palm** (`oyB92n7s`): A large dark fist hangs above a smaller creature with long upright ears. Crosses mark the creature's eyes against a jagged orange burst.

**Alternate artwork** (status `S0aIsqf3`): A large dark fist hangs above a smaller creature with long upright ears. Purple drops surround the fist, and crosses mark the creature's eyes against a yellow-green burst.

## Clairvoyant

### Psychic Pulse family

**Psychic Pulse** (`CYAVrbRl`): A gray sphere floats above concentric yellow and orange rings. Red and purple shapes surround it, and a pale yellow outline follows its upper edge.

**Aura Surge** (`9p0P5b8q`): A gray sphere floats inside upright red and yellow rings. Concentric orange and yellow rings spread beneath it against a purple background.

**Psychic Beam** (`odMRDhHP`): A thick yellow beam extends diagonally from the lower right through two jagged rings. Pink and orange trails curve around the rings against a purple background.

**Spirit Sapper** (`CgXPAzdO`): Thin pale yellow streams descend onto a gray sphere. Jagged yellow and orange shapes rise around the sphere above concentric rings.

### Spirit Bomb family

**Spirit Bomb** (`Jf99O3YE`): A small gray sphere sits within nested blue arches. A jagged pale blue outline surrounds it, and blue rings spread beneath it against a purple background.

**Spirit Well** (`rldAFlg6`): A black circular opening is edged with narrow yellow and pink rings. Broad pointed pink bands spiral around it against a purple background.

**Spirit Cannon** (`fJv6FdQt`): A gray sphere travels toward the lower right with broad blue and white trails stretching behind it. Thin blue streaks cross the purple background.

**Super Spirit Bomb** (`59ra74QH`): A small gray sphere sits inside concentric jagged blue rings. Pale blue spikes and splashes radiate outward above a flat blue ring.

### Telekinesis family

**Telekinesis** (`7YqKwL4b`): A gray sphere sits within a yellow and orange flame shape. Its pointed trails extend toward the upper left against a red background.

**Aurakinesis** (`ILmGMl1q`): A gray sphere is encircled by curved yellow and orange bands. Broad flame shapes sweep around its upper left edge against a red background.

**Psychokinesis** (`rvDN7egI`): A blue sphere is encircled by turquoise bands. Jagged pale blue shapes cross in front of it, with a broad blue trail extending toward the upper left.

**Astrakinesis** (`21cuFfK1`): A purple sphere sits inside a sweeping pink spiral. Two jagged pale pink bands cross in front of the sphere against a purple background.

## Godkeeper

### Celestial Spear family

**Celestial Spear** (`axmNsgCa`): A pale blue spearhead points downward inside a circular blue design. Crossbars mark the ring, with a curved grid across its lower edge.

**God of Lightning** (`xj9zcWfy`): A pale yellow spearhead points downward into a bright starburst. Jagged yellow bolts spread behind it across a purple and orange background.

**Battle Standard** (`bQQf9Yzg`): A gold spearhead points downward amid curling orange flames. A dark red background surrounds its bright yellow center.

**Bloodrain** (`ayCL3RQs`): A dark red spearhead points downward toward an oval red pool. Red drops splash upward on either side against a dark background.

### Impale family

**Impale** (`x97QOvA8`): A bright diagonal shaft passes through two dark creatures with long upright ears. Their bodies arch backward against a purple and orange background.

**Divine Strike** (`PRMFy0r0`): Two dark creatures recoil along a bright diagonal shaft. White and purple crosshairs cover their torsos, and crosses mark their eyes.

**Warspear** (`v6DzAgmR`): A bright zigzag shaft passes through three dark creatures with long upright ears. Yellow starbursts mark their torsos against a pink and purple background.

**Lightning Rod** (`hE08QpOA`): A jagged yellow bolt passes through two dark creatures with long upright ears. Crosses mark their eyes against a purple and orange background.

### Whirlwind family

**Whirlwind** (`0nTu30eO`): A dark creature with long upright ears stands beneath a broad column of yellow light. White curves sweep around its body above a jagged yellow ring.

**Crimson Edge** (`ObpTevP1`): A dark creature stands beneath a broad red and white beam. Red curves sweep around its body and a second creature behind it above a red pool.

**Endless March** (`sTd8eazq`): Four dark creatures occupy different depths beneath descending yellow beams. Bright yellow outlines and jagged rings surround them against an orange background.

**Stormcaller** (`Iy6Bn9AQ`): Three yellow beams descend into bright oval rings on an orange surface. Thin yellow lines connect the rings against a purple background.

## Magma Miner

### Bonk family

**Bonk** (`AA2ASNnV`): A large purple hammer angles down toward an orange surface. Yellow flames and a bright outline surround its head.

**Thwack!** (`uKmlmPMT`): A large purple hammer angles down into a white and yellow burst. Narrow white streaks fall around its head above a curved orange surface.

**Mine** (`hItPEmmj`): A large purple hammer angles down into a bright yellow ring. Small glowing yellow ovals scatter around its head against an orange background.

**Spark** (`e7Q5Hh16`): A large purple hammer angles down into a mass of curling orange flames. Yellow light outlines its head against a dark red background.

### Leaping Strike family

**Leaping Strike** (`Ib6E21JW`): A dark figure with bent legs holds a hammer behind its head. A broad yellow beam and curved orange trails surround the airborne figure.

**Excavate** (`xoApX5jV`): A dark figure stands with a hammer held diagonally across its body. Bright yellow ovals scatter around it above a mound of dark broken rocks.

**Comet** (`Jts5K4U8`): An upside-down dark figure grips a hammer whose head points toward the lower right. Yellow and orange streaks extend upward behind the figure.

**Crater** (`KEDcK2Ng`): A dark figure stands with a hammer held diagonally across its body. Rounded orange clouds and dark broken rocks surround its feet.

### Smash family

**Smash** (`xaQq5YBR`): A broad yellow and white streak plunges vertically through jagged orange shapes. Dark red fills the outer edges.

**Tantrum** (`TzGQRjxN`): Several thick yellow streaks descend diagonally through jagged orange shapes. Dark red gaps divide the overlapping bursts.

**Detonate** (`sY47axU6`): A broad yellow beam ends in a white starburst near the bottom. Angular dark fragments fly outward through orange and yellow streaks.

**Demolish** (`Jj9vl7N1`): A broad yellow beam descends into a jagged orange burst. Small glowing yellow ovals scatter to either side against a dark red background.

## Mosscloak

### Flurry family

**Flurry** (`my7gMbFo`): A purple hooded figure crouches inside an orange ring with pointed spikes. A blade extends from one hand, and a bright orange outline surrounds the body.

**Lethal Burst** (`jTyQgD7j`): A purple hooded figure crouches within concentric orange rings. Thick pointed spikes radiate from the rings across a pink background.

**Poison Outburst** (`p2eoUTX4`): A purple hooded figure crouches inside a jagged yellow-green ring. Green flames and drops rise behind it.

**Relentless Barrage** (`O7ad0SHM`): A small blue hooded figure crouches inside three pale blue rings. Triangular spikes radiate from the rings across a dark turquoise background.

### Scavenger's Dash family

**Scavenger's Dash** (`80M2wI7A`): A dark figure runs to the right with one knee raised. Orange trails and pointed star shapes fill the space behind it.

**Contaminate** (`2mBmUgtk`): A dark purple figure runs to the right with one knee raised. Round yellow-green drops and green streaks fill the space behind it.

**Deadly Dance** (`IvbG9kxX`): A dark blue figure runs to the right with one knee raised. Pale blue stars, turquoise streaks, and turquoise drops fill the space behind it.

**Shurikenjutsu** (`gEH7SOLJ`): A dark pink figure runs to the right with one knee raised. Pointed orange stars and curved yellow trails surround its body.

### Throw family

**Throw** (`BgYyjDyO`): A gray three-pointed blade has a circular opening at its center and a yellow outline. Orange and yellow trails stretch behind it toward the lower left.

**Poison Shot** (`WX0p3rEX`): A purple three-pointed blade has a circular opening at its center and a pale yellow outline. Broad yellow-green trails stretch behind it across a purple background.

**Sharpshoot** (`7wLnAWfs`): A large gray three-pointed blade fills the upper right. Bright orange trails converge on a small dark figure in the lower left.

**Ricochet** (`wsccuVSj`): A gray three-pointed blade appears above a yellow zigzag trail. Two white starbursts mark sharp bends in the trail against a dark red background.

## Obelisk

### Ironclap family

**Ironclap** (`tO6fNEBA`): A dark figure braces both arms against a tall rectangular shield on the right. Blue light behind the figure changes to orange behind the shield.

**Impulse** (`1Hoa2nYx`): A dark figure braces a tall rectangular shield against a bright yellow impact. Angular dark rocks break apart beneath the shield and scatter to either side.

**Slam** (`3KfSBp0B`): A dark figure braces behind a tall rectangular shield. A bright yellow impact sends a creature with long upright ears backward on the other side.

**Shell** (`ERhh42c1`): A dark figure stands between two rectangular shields with long spikes. A pale circular glow surrounds the figure against a blue and orange background.

### Seismic Slam family

**Seismic Slam** (`qaHMJya2`): A broad dark figure faces forward with arms spread between two tall rectangular shields. A yellow and orange column descends behind it.

**Avalanche** (`W65pyb5T`): A dark figure raises two broad rectangular shields above its head. Jagged pale blue crystals and falling shards surround its legs.

**Earthquake** (`HgMD9abE`): A dark figure raises two broad rectangular shields above its head. Orange blocks and jagged yellow streaks fill the background.

**Cataclysmic Slam** (`zHD1qE6X`): A dark figure raises two broad rectangular shields above its head. Jagged yellow bolts descend behind it while dark pointed rocks rise around its legs.

### Shield Bash family

**Shield Bash** (`TyYa9hvJ`): A dark figure charges to the right behind a tall rectangular shield. Jagged orange trails extend behind its body against a yellow background.

**Shield Slam** (`KO4gcMzk`): A dark figure charges behind a rectangular shield into a creature with long upright ears. A white and yellow burst spreads around the creature's torso.

**Battering Ram** (`hv8s12un`): A dark figure charges to the right behind a pale yellow shield. Orange streaks and angular dark rocks scatter behind and around it.

**Headbutt** (`V5Do0sLV`): A dark figure charges to the right behind a blue rectangular shield with long spikes. Purple streaks trail behind its body against a pink background.

## Other bindings

### Afterimage family

**Afterimage** (`FslsTSsw`): A dark figure leans forward with one bent arm raised. Thin yellow streaks pass behind its head and torso against an orange background.

**Refraction** (`S8du1E7v`): Two dark figures lean away from one another with bent arms. Turquoise rays surround the left figure, while yellow and orange rays surround the right.

**Phasing Image** (`3sk0J26c`): A dark figure runs to the right with one knee raised. Several overlapping yellow outlines repeat its head and body behind it across an orange background.

**Shadow Image** (`zarKUoP1`): A dark figure stands with both arms bent beside a bright yellow duplicate. Several additional yellow outlines trail behind them against a dark red background.

### Blink family

**Blink** (`5wyBWo28`): A dark figure hangs above a pink oval with one knee raised and both arms bent. Jagged pink light rises around the body against a purple background.

**Flash** (`ASj6kIxa`): Two dark running figures emerge from separate pink rings. Broad yellow and pink trails extend behind them against a purple background.

**Blast** (`IGCa5F9h`): A dark figure leaps to the right with legs spread and both arms bent. A broad white and pink burst spreads behind it across a purple background.

**Warp** (`0jlbQoTT`): A dark human-shaped figure and a smaller creature stand at opposite ends of a broad pink loop. Pale yellow streaks follow the loop across a purple background.

### Cleave family

**Cleave** (`aa8zcoaH`): A dark figure raises both arms inside a broad curved yellow slash. Orange and red trails follow the slash against a dark pink background.

**Eviscerate** (`1EQTE2T5`): A dark figure raises one arm between two broad curved yellow slashes. Pointed orange trails sweep above and below its body.

**Serrated Sweep** (`PIAT2w25`): A small dark figure with raised arms stands inside a thick yellow spiral. Orange and red bands follow the spiral across a dark pink background.

**Hemorrhage** (`YUWzXbVx`): A broad curved yellow slash crosses the torso of a dark creature with long upright ears. Red drops and orange trails follow the slash.

### Cone of Frost family

**Cone of Frost** (`kpg2EhRs`): A dark hand reaches toward a curved pale blue ring with pointed spikes. Broad turquoise trails sweep around the ring against a dark blue background.

**Blizzard** (`JyVlPePk`): A small dark figure stands with both arms spread inside broad pale blue spirals. Small turquoise ovals scatter around the spirals against a blue background.

**Frigid Gust** (`GGK3oCMc`): A small dark figure floats with arms spread near the top. Broad pale blue streams and small turquoise ovals converge beneath it against a dark blue background.

**Flash Freeze** (`FmFx4pQW`): A dark hand reaches toward two creatures enclosed in jagged pale blue crystals. Broad turquoise trails and small blue drops surround them.

### Cultivate family

**Cultivate** (`Hwu8OolF`): A turquoise sphere floats above a small green plant with broad pointed leaves. Concentric blue rings surround the sphere above a cracked turquoise surface.

**Mushroom Growth** (`B9HBsnFd`): A mushroom has a broad pointed pink cap with yellow spots and a yellow rim. Its pale striped stem rises from jagged pink shapes against a purple background.

**Flower Bloom** (`WOEq49Dr`): A blue flower with broad pointed petals rises on a curved green stem. Small green shoots and turquoise drops surround it above a cracked blue surface.

**Crop Harvest** (`AWysjEKT`): A bright blue oval rests inside an open flower with pointed orange and pink petals. Yellow drops rise around it against a turquoise and purple background.

### Discharge family

**Discharge** (`vcp4oaBa`): A dark figure runs diagonally toward the upper right. A jagged blue trail zigzags behind its feet across a purple background.

**Efficient Conversion** (`uTIxP6Ce`): A small dark figure runs to the right above two broad zigzag blue streaks. Purple gaps divide the pointed streaks beneath it.

**Energize** (`zMmKWEgm`): A dark figure runs diagonally to the left with one leg extended behind it. Broad pink trails stream from its body across a dark red background.

**Surge** (`3XVodvzJ`): A dark figure leaps diagonally to the right with both fists raised and legs spread. Broad yellow and orange trails stream behind it across a purple background.

### Grasp family

**Grasp** (`gFe7E5oW`): Two curved gray hooks are joined by a looping brown rope. Broad yellow and orange trails circle behind them against a red background.

**Envelop** (`PCbHmtr9`): Two dark creatures are caught beneath a broad yellow net. Curved lines divide the net into large panels against an orange background.

**Harpoon** (`xMfbDNPb`): A pointed gray spearhead has a brown banded shaft. Jagged yellow and orange streaks spread behind it toward the upper left.

**Lure** (`ABvArv0N`): Thick gray chains wrap around a dark creature with long upright ears. Loose chain lengths extend to the edges against a jagged yellow and orange burst.

### Incendiary family

**Incendiary** (`BLD6MzIH`): A bright orange sphere has a narrow yellow rim. Orange flames and dark curling smoke rise around it against a red background.

**Wildfire** (`Mdx2MJLG`): A dark creature with long upright ears stands amid curling orange flames. A bright yellow outline surrounds its body against a dark red background.

**Incinerate** (`zpt9FqHk`): Three dark creatures stand at different depths amid sweeping orange flames. Bright yellow outlines follow their bodies against a red background.

**Flash Fire** (`JJSYUOFm`): A dark creature with crossed eyes leans backward inside a wall of yellow and orange flames. Partial silhouettes flank it on either side.

### Invigorate family

**Invigorate** (`9Aqw4P9B`): A dark figure plants one foot on a rock and raises one fist overhead. Vertical yellow and orange streaks rise behind it.

**Call to Arms** (`gYTP4IbD`): Two dark figures raise their fists overhead with one knee bent. Yellow light rises behind them above a row of dark rocks.

**Battle Cry** (`BqDatKyh`): A dark figure plants one foot on a rock and raises one fist overhead. Two creatures with long upright ears flank it against vertical orange and yellow streaks.

**Adrenaline Rush** (`YvnWv1by`): A dark figure stands with legs apart and both fists raised beside its waist. A thick yellow outline and orange flames surround its body above dark rocks.

### Invocation family

**Invocation** (`e1AH92UP`): A dark figure with yellow eyes raises one hand and holds an open book in the other. A yellow star marks its chest, and broad yellow arcs sweep around its raised hand.

**Benediction** (`Mntqxf3R`): A dark hand reaches downward through several pale blue rings. Curled markings follow two rings above a blue pool with small floating blue drops.

**Stormblessed** (`UzeCNamb`): A dark figure floats upright with arms lowered and palms turned outward. A yellow star marks its chest beneath a circular yellow halo filled with curled markings.

**Judgment** (`0QXBpof8`): A dark figure raises both fists inside narrow yellow rings. A yellow star marks its chest beneath a pointed halo, with jagged yellow streaks filling the orange background.

### Jinx family

**Jinx** (`5dDYFY8o`): A dark red skull has narrow yellow eyes and a small pointed nose opening. Curved yellow and purple blades spiral around it against a dark purple background.

**Grim Vortex** (`hSmxnQrv`): A dark red skull sits at the center of a broad yellow and pink spiral. Pale yellow flames fill its eye sockets, with small drops above them.

**Bewitch** (`GIWFjz8U`): A dark hand reaches toward a small creature with crossed eyes. Wavy pink and yellow bands distort the creature's outline against a purple background.

**Dread Harvest** (`Q00xqmYt`): A dark red skull sits inside a narrow yellow ring. Curved purple points cross in front of the skull, and two pale yellow flames fill its eye sockets.

### Lightning Bolt family

**Lightning Bolt** (`KHknEzsp`): A jagged white bolt passes vertically through a dark creature with long upright ears. Thin white branches spread behind it across a blue background.

**Zap** (`Eh3Lqd8n`): A single jagged pale blue bolt descends through a dark creature. A white burst surrounds its torso above an oval blue ring.

**Lightning Storm** (`Jdt8avfd`): Several jagged pale blue bolts descend through three dark creatures. White bursts surround their bodies against a blue background.

**Chain Lightning** (`KlcyWsYN`): A jagged pale blue bolt connects two dark creatures. White and blue bursts surround their bodies against a dark blue background.

### Pilfer family

**Pilfer** (`gq4EPczd`): A dark hand reaches down toward an open brown pouch filled with glowing orange and yellow pieces. More glowing pieces scatter through the red background.

**Plunder** (`YwC16mrb`): A dark hand reaches down between two glass bottles. One holds pink liquid and the other holds blue liquid, with glowing yellow pieces scattered around them.

**Heist** (`0rwdkGmm`): A dark hand reaches down toward an open pouch filled with glowing orange and yellow pieces. Three empty open pouches surround it against a pink background.

**Mug** (`w2soQOkB`): A dark hand reaches down toward the head of a creature with long upright ears. Crosses mark its eyes, and glowing yellow pieces scatter around its head.

### Poison Vapor family

**Poison Vapor** (`4a0XRDCe`): A small dark figure stands with arms spread amid thick green clouds. Bright yellow-green drops surround its body against a dark turquoise background.

**Putrify** (`1ssg3vnF`): Two dark creatures with crossed eyes recoil amid green clouds. Thin yellow-green bands cross their bodies, and curling streams rise around them.

**Poison Dart** (`D9lB0w3T`): A long pointed yellow-green streak descends diagonally toward the lower right. Shorter green trails and small oval drops surround it against a dark turquoise background.

**Toxify** (`n24D1C8O`): A green skull is surrounded by thick curling green clouds. Bright yellow-green flames fill its eye sockets against a dark turquoise background.

### Quicken family

**Quicken** (`WhGTKC2A`): A dark figure stands with both fists held beside its waist. Narrow pale pink streaks rise from an oval beneath its feet against a dark pink background.

**Accelerate** (`6kVDrI8d`): A dark figure runs to the right with one knee raised. Pointed turquoise trails curve behind it and coil beneath its feet against a purple background.

**Expedite** (`1wqsvxOu`): A dark figure extends an open hand to the left while holding its other fist beside its chest. Pale pink rings circle the outstretched hand against a pink background.

**Hasten** (`dBC0Jd0I`): A dark figure stands with both fists held beside its waist. Blue streaks and small turquoise ovals rise around it from a pink ring beneath its feet.

### Restoration family

**Restoration** (`QuIzVebS`): A large red droplet hangs beneath a narrow pink stream. Thin pink rings surround it against a dark red background.

**Regeneration** (`N7w5kQI9`): A dark figure stands with both fists raised beside its waist. Pink streams and red droplets descend around its body against a dark red background.

**Quick Mend** (`3JIXy4GI`): Six glossy red droplets form a compact cluster. One large central droplet overlaps five smaller droplets against a dark red background.

**Greater Restoration** (`K9jH5l4J`): Two large red droplets hang one above the other beneath narrow pink streams. Pale pink outlines and curved rings surround them against a dark red background.

### Shield Wall family

**Shield Wall** (`Fg7WalTL`): A tall blue rectangular shield stands within a pale blue burst. Two horizontal bands cross its face, and narrow blue drops fall beside it.

**Forcefield** (`cMYfUIt5`): A tall blue rectangular shield stands above a bright pale blue ring. Several translucent blue outlines repeat its shape behind it.

**Palisade Wall** (`XkILLWzB`): A tall blue rectangular shield has seven pale blue spikes on its face. A jagged blue outline surrounds it against a purple background.

**Fortify** (`QIoNfCfC`): Three blue rectangular shields stand side by side within a pale blue burst. The central shield overlaps the other two against a purple background.

### Smoke Bomb family

**Smoke Bomb** (`4Kvn9dqh`): A round black bomb has a white skull painted on its face and a short burning fuse. Thick gray smoke curls around it against an orange background.

**Cluster Bomb** (`6P65NF4K`): Three round black bombs have white skulls painted on their faces and short burning fuses. Gray smoke curls between them against an orange background.

**Hidden Mist** (`zBdHlrH9`): Three dark figures stand amid thick brown and gray smoke. Narrow white eyes mark their otherwise featureless faces, and orange outlines follow their bodies.

**Smoke Screen** (`3Xa0e47R`): Two dark creatures with long upright ears reach upward through thick pink and brown smoke. Orange outlines mark their bodies, and small white eyes mark their faces.

## Star Captain

### Chillazer family

**Chillazer** (`ktMnqo56`): Two groups of gold circular shapes sit at the ends of bright blue and white beams. The parallel beams run diagonally toward the upper right across a dark blue background.

**Stimulate** (`MIMYJt1z`): Two groups of gold circular shapes sit at the ends of bright pink and white beams. The parallel beams run diagonally toward the upper right across a purple background.

**Freezing Ray** (`scqLFhGt`): Two broad pale blue beams pass through a dark creature's outstretched arms and torso. White rings cross the beams, and jagged blue trails spread behind the creature.

**Big Game Hunter** (`W1rK5uqw`): Two dark creatures with long upright ears overlap against a purple background. Pale blue crosshairs cover their heads and torsos.

### Cryoclasm family

**Cryoclasm** (`DEARNOPY`): A dark creature is enclosed in a jagged pale blue crystal. Two smaller creatures flank it above a fractured blue surface.

**Eye of the Storm** (`tPGOnWTO`): A dark creature raises one arm amid crossing pale blue beams. Narrow white spirals circle its body against a blue background.

**Long Winter** (`hqkjeoVN`): Three dark creatures stand inside broad vertical columns of blue light. Pale blue spirals cross their bodies from top to bottom.

**Absolute Zero** (`qf7JPRX3`): A pale blue crystal breaks apart around a dark creature. A white starburst covers its torso, and crosses mark its eyes.

### Mission Leader family

**Mission Leader** (`jWVCKbMb`): A large dark figure stands with hands on its hips in front of two smaller figures. Orange outlines surround them beneath an orange four-pointed star.

**Alternate artwork** (status `XqvItWko`): A large dark figure stands with hands on its hips in front of two smaller figures. Turquoise outlines surround them beneath a blue four-pointed star and circular design.

**Shock Trooper** (`R9BS7p8R`): A dark creature with crossed eyes stands in front of two smaller human-shaped silhouettes. Jagged pale blue bursts surround the creature's head and torso.

**Alternate artwork** (status `XqvItWko`): A dark creature with crossed eyes stands in front of two smaller human-shaped silhouettes. A jagged orange and yellow burst surrounds the creature's head and torso.

**Trailblazer** (`yClAtaf1`): A large dark figure raises one fist in front of two smaller figures. Orange streaks descend around them inside a blue circle beneath a four-pointed star.

**Alternate artwork** (status `XqvItWko`): A large dark figure raises one fist in front of two smaller figures. Blue streaks descend around them inside an orange circle beneath a four-pointed star.

**Arctic Commander** (`RhvCo6Uo`): A large dark figure extends one hand in front of two smaller figures. Jagged pale blue crystals surround them beneath an orange four-pointed star.

**Alternate artwork** (status `XqvItWko`): A large dark figure extends one hand in front of two smaller figures. Jagged pale blue crystals surround them beneath a blue four-pointed star and circular design.

## Weaver

### Constrict family

**Constrict** (`TbYw06xS`): A pink creature with three upright head prongs stands with its hands lowered. Bright yellow strands wrap around its waist against an orange background.

**Entwine** (`X3vWJhII`): Three pink creatures stand one behind another with their hands lowered. Yellow strands wrap around each creature's waist against an orange background.

**Rope Burn** (`Qr5Twwf3`): A purple creature with three upright head prongs stands inside curling orange flames. Bright yellow and orange strands wrap around its waist.

**Strangulate** (`W00baDIh`): A close view of a pink creature shows three upright head prongs and slanted dark eyes. Broad yellow strands wrap around its torso and cross below its face.

### Stitch family

**Stitch** (`5qn8RSSP`): A dark creature with long upright ears is caught in a lattice of crossing yellow and orange strands. Its bent arms and one leg extend between the strands.

**Sew** (`QxzJhwWC`): A dark creature with long upright ears is caught in a dense lattice of yellow strands. Several thick coils wrap around its arms and torso.

**Tangle** (`3BmKSHMa`): Several dark creatures are caught in a dense lattice of crossing yellow and orange strands. Coils wrap around their limbs against a pink background.

**Splice** (`TK1avADn`): A dark creature is wrapped around the waist by sweeping yellow and orange strands. Bright pointed streaks radiate from its upper body against a pink background.

### Thread family

**Thread** (`h63EpHHf`): A dark hand points to the left through a bright yellow ring. A thin yellow strand passes along the extended index finger against a pink and purple background.

**Loom** (`VCX9YwAC`): A dark clenched fist grips several yellow strands. The strands fan upward and to the right against a pink and purple background.

**Tether** (`SYHfJxv6`): A dark hand grips a yellow strand that curls upward into an S shape. Pointed orange bursts mark the strand against a pink and purple background.

**Weave** (`epeC3tRo`): A purple clenched fist grips several pale blue strands. The strands curl outward in broad loops above the hand and around the wrist.
