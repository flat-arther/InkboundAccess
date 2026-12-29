# Cosmetics

`Screens/CosmeticsScreen.cs` adapts the native cosmetic-assignment screen. Open it with the
Cosmetics button in the [HUD Menu](hud-menu.md), or Manage equipped emotes from [Emotes](emotes.md).
The panel contains one Slots tree, followed by the native Confirm button. Escape closes it.

Opening and closing fades are disabled. Content animations remain enabled. Outstanding loading work, other native modal
screens and the save lock still block interaction. `[screen-opening]` log entries record data/
slot readiness and accessible focus times from the native open request.

The tree has Appearance and Emotes categories. Their direct children are slot dropdowns,
following native slot order. Each dropdown reads the native slot name and pending assignment.
Options are the game's owned cosmetics compatible with that slot and current aspect; emote
slots share the native emote catalogue. Descriptions and existing assignment locations are
included where available. Emote slots and choices also describe the [animation and playback type](emotes.md).
There is no whole-catalogue view or purchasing in this screen.

Equipped slots and dropdown options include [audited artwork descriptions](cosmetic-artwork.md)
directly in their accessible tooltips, alongside assignment text. Wide nameplate artwork is
included in the same tooltip where present. None has no artwork. The standard Interface
buffer can review the tooltip without changing the pending assignment or moving focus.

None is included only where the native game allows it: emotes, headwear, nameplate and the
head/back/foot effect slots. Body, weapon and Kwill require an assignment and omit None.
Appearance assignments follow the native aspect-specific model; emote assignments are shared.

| Control | Action |
| --- | --- |
| Tab / Shift+Tab | Move between Slots and Confirm |
| Up / Down in Slots | Browse expanded categories and their dropdown rows |
| Right / Left | Expand/enter or collapse/return from a category |
| Enter on a category | Toggle expansion |
| Enter / Space on a slot | Open that slot's dropdown at its current assignment |
| Up / Down in an open dropdown | Browse options and read their native tooltips without assigning |
| Enter on an option | Change the pending assignment through the native item handler and return to the slot |
| Escape in an open dropdown | Dismiss options without changing the assignment |
| Enter / Space on Confirm | Save all pending assignments through the native handler and close |
| Escape in the panel | Use the native unsaved-changes flow |

Regular openings expand Appearance and focus its first slot. Direct emote management expands
Emotes and focuses its first dropdown before mounting, so there is no intermediate appearance
announcement. Manage waits until the emote wheel has closed and the native menu bar accepts input
again (closing a menu screen locks it for a few ticks), then presses the native Cosmetics button
once. Reopening the wheel first cancels the request. Native slot selection prepares its options; option focus only hovers. Selecting
an option updates the native character preview and pending cosmetic wrappers. Assigning an
emote already used elsewhere moves it to the selected slot, matching the game. Confirm is
required to save. Closing with changes preserves the native Yes/No/Cancel dialog for saving,
discarding or returning to editing. Preview rotation remains visual/native; no extra preview
controls are added to the requested panel.

Roots, categories, slot dropdowns and unaffected options are retained. Assignment changes
update selected values; catalogue changes replace only changed option lists, using shared
scoped focus restoration. Actions re-resolve the native slot/option and recheck compatibility,
locks and the active root. No pooled Components are retained. Native screen closure/destruction
removes the accessible root. Native Set/display-item/lifecycle events schedule updates through
the shared game-thread dispatcher; shutdown releases the adapter.

`script/test-hud.ps1` checks native patch targets and exercises the actual owned/slot/aspect
eligibility query against managed native cosmetic data, native None rules and the shared
tree/dropdown interaction: direct focus, browsing without assignment, cancellation, explicit
selection and modal focus protection. It does not execute native visual handlers or save changes.
