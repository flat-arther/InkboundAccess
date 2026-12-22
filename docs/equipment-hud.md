# Equipment HUD

Press **Alt+E** anywhere in Game View to enter the Equipment tree at the last focused
row, or the first available row on first entry. Escape returns to the view.

Focused item details use [custom review buffers](buffers.md) through the
existing Alt review controls. Artwork is included there; F2 retains its stats action.

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

`Screens/EquipmentHud.cs` adds one Equipment tree to `GameViewScreen.Root`, alongside the gameplay
View. Tab and Shift+Tab move between gameplay, Equipment, Party and Menu; Escape from the tree returns to gameplay.
This is the local player's HUD. The [Party tree](party-hud.md) follows it and combines member
status with teammate build inspection.

Content follows the native hand's changed-content `UpdatePile`, inventory `SetItem`, swap/lock
and world/locale events. The every-frame `UpdateAbilities` wrapper schedules no accessible work.
The root and surviving rows stay mounted; focus is captured/restored only when slot identities
or detail children change. Live input/transaction locks still govern activation. The two-call
`script/probes/VerifyHudRefreshEvents.cs` probe forces native hand invalidation and checks that
one refresh repairs current text without replacing controls or capturing/moving focus.

The tree has three initially collapsed categories followed by a trinket leaf, in this order:

- Bindings: five slots, with current name (immediately followed by **critical** when charged,
  for example **Bonk, critical**), adjusted Will cost, base cooldown, remaining cooldown,
  full effect text and ascended state. Expand a binding to review its augments, including rarity
  and effect descriptions. Enter/Space on a binding or an augment child selects that binding.
- Consumables: two slots, including empty slots. Each occupied row reads its name, rarity and effect
  description; Enter/Space selects that slot for use. Moving and dropping use keys on the slot,
  without child action buttons.
- Vestiges: seven slots, with name, rarity, combined primary/dynamic attribute totals and effect
  descriptions. Expand a vestige for its set names; use its custom buffer for current counts
  and all threshold breakdowns, as in draft and replacement buffers. Focus a vestige slot to drop it with Delete.
- Trinket: `Trinket: name` for the equipped trinket, with a live description and the native referenced counter where
  supplied, or No trinket. This is read-only and resolves current state on each read.

| Control | Action |
| --- | --- |
| Tab / Shift+Tab | Move between gameplay, Equipment, Party and Menu |
| Up / Down | Browse visible tree rows |
| Right / Left | Expand/enter details or return/collapse |
| Enter / Space | Select a binding (including from an augment child) or a consumable |
| Ctrl+Enter | Ping the containing binding, consumable or vestige to the party (`PingEquipment`); the same action works on valid native item contexts in other screens |
| Shift+Up / Shift+Down on a consumable | Move toward the previous/next consumable slot |
| Delete on an occupied consumable or vestige slot | Drop through the native inventory handler |
| Escape in Equipment | Return to gameplay |
| Shift+1 through Shift+5 | Read the binding name and description without selecting it (`ReadBinding1` through `ReadBinding5`) |
| Shift+6 / Shift+7 | Read the consumable name and description without selecting it (`ReadConsumable1` / `ReadConsumable2`) |
| 1 through 5 in gameplay | Select binding slots 1 through 5 (`AimAbility1` through `AimAbility5`) |
| 6 / 7 in gameplay | Select consumable slots 1 / 2 (`UseConsumable1` / `UseConsumable2`) |
| Enter in gameplay with a consumable selected | Use it (`WorldConfirm`) |
| Escape in gameplay with a consumable selected | Cancel the selection (`WorldCancel`) |

Consumables use a two-step confirmation, like aiming a binding without a target. A consumable
that cannot be used right now (a combat-only item outside combat) is refused on selection with the
game's own warning text and fail sound, without a confirmation step or cancelling an aim. Selecting one
moves focus to gameplay and says its name and "Press Enter to use"; Enter uses it, Escape says
Cancelled. Selecting the same consumable again also cancels, and selecting the other one switches
the selection. Selecting a binding silently replaces the selection with that binding's aim, and
selecting a consumable while aiming silently cancels the aim. If the selected item is consumed,
dropped or moved, the selection ends and Enter/Escape keep their ordinary meaning. When the
inventory is locked at Enter, Enter says the consumable is unavailable and keeps the selection.
Tutorial commit gates apply at Enter, and Enter repeats the combat-only check in case combat ended.
Selecting the binding that is being aimed again (1 through 5 or its tree row) cancels the aim and
says Cancelled.

Number actions and the Equipment-only ping action remain remappable through `InputBindings.json`.
See [Multiplayer pings](pings.md) for persistent chat entries and item review details.
Number-action registration and activation
now belong to `EquipmentHud`; navigation no longer sends direct binding activation events. Both
tree and shortcut activation submit the native hand's game button, preserving the game's selection
logic and its selection sound. Successful submissions silently focus the gameplay View. HUD focus
uses native hand-button hover cues; detail rows use their owning binding/vestige's cue. Move/drop
play the native item button's selection cue before invoking their native operation.

Consumable movement uses the same `WorldCommandSwapInventorySlots` as native dragging. That command
requires two valid occupied inventory slots, so it exchanges two carried items; it cannot move an
item into an empty slot. At an outer boundary, movement does nothing. After the native inventory
reflects a swap, focus follows the moved item to its destination slot. Drop uses
`OnItemGamepadDropped`. Combat, protected items and certain status effects can block a drop.
Use follows the native selection handler, including combat-only consumable checks.

Native hand data/swap updates refresh rows on Unity's thread. There is no periodic rebuild timer.
Unchanged occupants retain their widgets,
expansion and focus; changed occupants replace rows and invalidate deferred activation. Actions
re-resolve native entity/inventory/binding handles and check native readiness, swap mode, and the
active root. World shortcuts apply while gameplay View has focus, not while browsing the tree.

## Game View lifecycle

`GameViewScreen` constructs its root at plugin initialization so scanner/navigation can attach
their existing controls, but does not add it to `UIManager` then. A Harmony postfix on the declared
`GameFsmSystem.SetNewGameSate` method mounts it when the native FSM enters `World`, including the
hub, prologue, new runs and resumed gameplay. It remains mounted across world transitions and
detaches on entering other states, including menu, end-run and error transitions. Its scanner and
navigation children survive detachment; equipment rows and remembered expansion reset on exit.
In-game dialogs/settings retain their own higher roots and own focus while open.

## Verification

`script/probes/VerifyEquipmentHud.cs` exercises isolated native visual/model fixtures: Game View
menu/world/transition/exit/remount lifecycle, slot counts and Tab navigation, binding row/number
selection, augment activation bubbling, consumable rows/6/7, native select/hover cue calls, silent
focus return, Delete drop, directional swaps and moved-item focus, stable expansion, and stale
deferred-action rejection. It intercepts commands, speech and sound, and routes intercepted submits
through native `AbilityUI`/`InventoryItemUI` selection code. It does not verify audible output or
real run transactions. The draft/replacement probe remains a separate regression check.
