# World scanner

The scanner adapts the category/subcategory review system from `D:\games\wotr-access` to Inkbound's live
world registries. Browsing reads the current area. Outside combat, Home immediately follows a route toward the
selected object without queuing interaction. In combat, Home only places the cursor; Backspace moves to it.
Enter interacts with an object in range of the character in either case. While aiming, Home places the aiming cursor
without moving the character. Nearby currency and health retain the game's automatic collection behavior.
End refreshes only the scanner target's distance and direction, using the scanner's distance-then-direction format.

| Default key | Action ID | Action |
| --- | --- | --- |
| Page Down / Page Up | `ScannerNextItem` / `ScannerPreviousItem` | Browse objects |
| Ctrl+Page Down / Ctrl+Page Up | `ScannerNextCategory` / `ScannerPreviousCategory` | Browse categories |
| Shift+Page Down / Shift+Page Up | `ScannerNextSubcategory` / `ScannerPreviousSubcategory` | Browse subcategories |
| R | `ScannerReadTarget` | Read the selected object again |
| Home | `ScannerMoveToTarget` | Place cursor on the selected object; also approach it outside combat |
| End | `ScannerTargetPosition` | Read the selected object's current direction and distance |
| X | `ScannerDescribeTarget` | Read the object's game description, when available |
| Ctrl+K | `ScannerPosition` | Read character position relative to the area's coordinate origin |

Rebind these action IDs in `BepInEx/config/InkboundAccess/InputBindings.json`, then restart the game.
For example: `{"GameActions":{"ScannerNextItem":{"Key":"F6"}}}`.
Bindings apply through Game View; menus with their own focus take precedence. Empty categories are skipped.
Each category includes its All entry. Lists sort nearest first and preserve the selected entity when distances
change. The first item key reads the nearest object; subsequent presses cycle, wrapping at either end.

Distances are horizontal straight-line distances in meters, measured between object positions, not walking
route lengths or distances to collision edges. Directions use eight compass points: forward (+Z) is north,
right (+X) east, back south, and left west. Camera rotation does not change these directions. Sub-meter
distances are retained to one decimal place; positive distances below 0.1 m are spoken as less than 0.1 m.

Inkbound movement is continuous, not a fixed distance per key press or animation step. `WorldEngineHelper.EvalMovement`
uses direction × speed × simulation interval × acceleration. The simulation runs at 20 Hz. Extracted default
speeds are about 10.3 m/s outside combat and 8.7 m/s in combat: roughly 0.515 m or 0.435 m per simulation tick
at full input, before fixed-point rounding, acceleration, movement limits, and collision. A keyboard tap can span
multiple ticks. The scanner reads actual world positions and does not convert meters into guessed steps.

Units contains Characters, Players, and Enemies. Characters are identified by their NPC dialogue definitions;
the broad NPC-interactable flag is also set on battle route markers and is not used for character classification.
The five main categories, in browsing order, are Units, Travel, Items and services, Combat and hazards,
and Environment. Subcategories retain characters/players/enemies; portals/route choices; rewards, healing,
pickups and services; combat areas/hazards/blight/totems; and destructibles/quest mechanisms/other objects. Classification
uses game flags and data fields plus `assets/scanner-interactables.json`, a small data-ID map for authored healing,
destructible, service, and quest objects confirmed in the extracted definitions. Hidden/unloaded entities and
loot the game hides from the local player are excluded. Combat areas currently report their center; attack
telegraphs, aura boundaries, and sonar are not yet part of this scanner.
