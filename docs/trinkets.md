# Trinkets

Focused item details use [custom review buffers](buffers.md) with the existing
Alt controls. Artwork is included there; set breakdowns stay out of tooltips.
The [artwork catalog](trinket-artwork.md) supplies descriptions for all 21 native
trinkets using their inspected large icons.

Native opening and closing fades are disabled; scene loading and data initialization still complete normally.

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

Investigated on 2026-10-31 from decompiled game code, decoded definitions,
English localization and the reconstructed `Trinkets.unity` scene. Implemented
on the same date in `src/Screens/TrinketsScreen.cs`; verification is recorded below.

## Opening and closing

The normal entry is the hub's **Cabinet of Trinkets**, a world interactable,
not a main-menu button. `TrinketSelect_Interactable` (`kMNDKqNV`) uses
`ServiceUI_TrinketSelect_FSM`. Its interaction transition includes
`OpenUiTrinketSelect`, whose command is `ForInstigatorClient_OpenUiScreen`
with `paramString1 = "Trinkets"`.

`WorldCommandEntityInteractionStateChange` produces
`WorldStateChangeTriggerOpenUIScreenForInteractable`; the orchestration layer
forwards it to `InteractableSystem.HandleOpenUIScreen`, which emits
`EventScreenOpen(ScreenName.Trinkets)`. `TrinketsScreen` loads the separate
`Trinkets` scene and does not draw the world behind it. The existing scanner,
travel and interaction controls should remain the entry path, respecting native
visibility and availability. There is also a quest-specific
`TrinketSelect_Purchase_Interactable`, with the same Cabinet of Trinkets name
but a different FSM; it must not be assumed to open this screen directly.

`ScreenSystem.HandleEventOpenTrinketsScreen` also accepts
`EventOpenTrinketsScreen` and opens the screen if absent, but no producer of that
event was found in decompiled C#; the asset-driven interaction above is the
confirmed normal route.

### Cabinet availability and unlock quest

The hub cabinet is progression-gated. Its initial state is Idle only when
`Core_Trinkets_Unlock_CabinetPurchased_PR` (`CltFjRk1`) is true; otherwise its
initial state is Hidden. The scanner category mapping does not imply that the
cabinet is currently present/visible. It is authored under Items / Services once
visible, and is not an object in the run's starting room.

The native quest **The Cabinet of Trinkets** starts from a notice named
**New Inventory!** (`vgRBLgEs`). Its objectives are to visit the Carver and ask
about his new wares, purchase the cabinet for **99 Kwillings**, then return to
the Atheneum. The quest purchase cabinet (`vds9pqj4`) is authored in merchant
chunks, including the Radiant Market merchant chunk; it is distinct from the hub
screen-opening cabinet. Its native NPC dialogue also lets the scanner classify
it as a character rather than relying on the hub's Services mapping.

The notice is authored in run starting chunks (including Radiant Market), not
the hub. Its native NPC definition classifies it under scanner Characters. Browse
with N/Shift+N, Home to place the cursor, Backspace to travel, then Enter in
interaction range. Enter advances dialogue and accepts the quest page through
the existing conversation adapter. The notice hides after acceptance.

The notice also starts hidden until `Sentinel_TrinketUnlockSet_PR_Completed` is
true. That hidden sentinel quest has objectives for seeing the Carver's intro
dialogue once and three `QuestObjective_RunCompleted` records. These are native
run-completion counts. `PlayerRecordHelper.UpdatePlayerRecordForRunCompletion`
and `UpdatePlayerRecordForRunFailure` both advance that record; wins are not
required. `ShouldIncrementRunCounterPlayerRecords` excludes hub/intro worlds.
A missing notice can therefore mean prerequisites are incomplete or
the quest has already been accepted; check the Logbook's quest state.

`script/probes/InspectTrinketAccess.cs` reads native unlock/acceptance flags,
sentinel quest subobjective progress, current-world interactables and their
scanner visibility without changing state. Prefer this live check over assuming
that an asset-defined notice is available in the player's current world.

This gate was identified on 2026-10-31 after the player reported no cabinet in
the hub or starting room. The current game had no diagnostic server, so the
player's live unlock flag was not queried. These source/asset findings establish
the prerequisite, not whether that player has completed it.

The X button, EscapeScreen and gamepad B invoke `OnCloseButtonPressed`, with
native close audio. This queues `EventCloseTrinketsScreen`, fades out, unloads
the scene, destroys the screen and removes its gamepad layer/hover. Gamepad B
first returns from card inspection to the grid when the card has navigation focus.

## Native controls and content

The scene and serialized fields establish this layout; it has not been verified
against a live rendered screen.

| Area | Content and controls |
| --- | --- |
| Header | **Select Trinket**, Trinket Keys balance, currency help tooltip, **Filters:** dropdown |
| Grid | 12 selectable slots, four columns by three rows; locked, equipped, favorite and preview-selection artwork |
| Pagination | Previous/next buttons and current/total page text; gamepad LT/RT also paginate |
| Details on right | Selected trinket card, **Make Favorite:** checkbox, locked-item cost banner, one **Unlock / Equip / Unequip** button |
| Exit | X button; native Escape/B behavior |

Filters are **All**, **Unlocked**, and **Favorites**. There is no search, sorting
control, aspect selector or multiple equipment slots in this screen. The shipped
definitions contain 21 trinkets, all non-WIP; the scene explicitly orders the
same number, giving two pages under All. Use the native ordered/filtered list,
not an independent asset-library enumeration: `SetSrcList` also excludes anything
missing from the serialized order.

Currency help is titled **Trinket Keys** and explains that leveling up awards
keys used to unlock trinkets. Preserve that native wording. Names/descriptions
come from `TrinketData`; descriptions resolve through
`TrinketDataLocalizationContext` with `DamagePreviewType.TrinketData`.
The card's helper popup uses `AdditionalHelperDatas`; the adapter includes those
explanations through the shared `GameText.WithKeywords` formatter. Tooltip text
also preserves supplementary flavor text when supplied by native trinket data.

## Native action semantics

- Browsing calls `FocusTrinket`, updates the card, favorite checkbox, action label
  and cost, and moves the native page to the selected entry. Preview selection
  and equipped state are separate.
- Locked trinkets offer Unlock only when the current key balance covers
  `TrinketCurrencyCost`. Locked rows remain selectable for inspection.
- Unlock invokes `OnActionButtonPressed`, opening the native GeneralDialog:
  **Use a Trinket Key to unlock this Trinket?** Yes queues
  `WorldCommandPurchaseTrinket`; No/Escape cancels. The purchase helper checks
  affordability again, deducts the actual data-defined cost and unlocks with
  `setIsEquipped: false`. Unlocking does not equip.
- Unlocked entries offer Equip or Unequip. Equipment is saved for the current
  aspect. The native command accepts at most one trinket: equipping replaces the
  current one; unequipping submits an empty list. Native world-context restrictions
  remain authoritative (`TrinketsHelper.SetTrinketsEquippedForCurrentClass`).
- Favorite toggles `WorldCommandToggleTrinketFavorited`, independently of Unlock.
  Gamepad Y also invokes this action for the previewed entry.
- The screen updates entry flags and key balance from inventory state, hashes
  them and refreshes the visual only when changed. Callback submission is not
  proof that a purchase/equipment change has completed.

## Accessible handler

`src/Screens/TrinketsScreen.cs` adapts the native screen with shared widgets.
The panel announces Select Trinket once. Focus moves between two controls.

1. Main trinket tree. Its label
   includes the current Trinket Keys balance (as "N Trinket Keys"; the native
   counter is a bare number beside an icon) and native currency help text,
   composed with newlines. There is no separate balance/help focus stop.
2. Favorites list, containing favorites in native order.

Escape closes the screen.

The main tree has these top-level rows, in order:

- The equipped trinket as a direct leaf, omitted when none is equipped. Native
  equipment is limited to one trinket for the current aspect.
- **Unequipped**, containing unlocked, unequipped trinkets in native order.
- **Locked**, containing locked trinkets in native order, always last.

Do not duplicate the equipped trinket under Unequipped. Omit empty categories.
There is no accessible filter dropdown; the native backing filter stays on All.
Category rows only expand/collapse and never invoke trinket actions.

Initial focus goes to Favorites when it has entries, otherwise the main tree.
Prefer the equipped row when present in the chosen control; otherwise use its
first row. Later updates preserve focus rather than repeating this initial rule.

Trinket rows in the tree and Favorites have identical behavior:

- Label: native name followed by Locked or Equipped when applicable. An unlocked,
  unequipped trinket has no appended status. Tree rows also append Favorite for
  favorited trinkets (the native grid/checkbox mark); Favorites rows do not.
- Tooltip: locked-item cost first, then the complete formatted effect and native
  keyword/helper explanations, preserving native supplementary details. When the
  balance is below the cost (natively only a red cost and a greyed Unlock button),
  Not enough Trinket Keys follows the cost, and Enter says just that. The item
  review buffer carries the same cost lines between the name and the description
  (`ItemBufferSources.Trinket` `preface`).
- Enter: current native default action, Unlock, Equip or Unequip. Unlock preserves
  the native Yes/No confirmation and affordability guard.
- Ctrl+Enter: favorite/unfavorite that trinket, including from Favorites. Keep
  this binding exclusive of plain Enter so it cannot also unlock/equip.
- Delete (Favorites only): remove that trinket from favorites, through the same
  native favorite callback.
- Results: once the native inventory reflects an action taken from a row, the
  adapter says Favorited, Unfavorited, Equipped, Unequipped or Unlocked before any
  focus announcement. A cancelled unlock confirmation says nothing.
- Up/Down browse. The tree uses shared Right/Left expansion and parent navigation,
  Home/End within a level and Ctrl+Home/End across visible rows. Tab/Shift+Tab move
  between controls; Escape closes. Browsing updates the preview without mutation.

Favorites also uses shared Home/End endpoint navigation; shared Page Up/Down
navigation remains available in both controls. The standard shared input-dispatch
speech interruption policy applies. Control reference: [Input](input.md).

Use continuous navigation across native pages in both controls. Resolve the
focused GUID and synchronize the native preview/page before acting. Use the native
All backing list and order, grouping by authoritative unlocked/equipped flags and
populating Favorites from its favorite flags. Do not pass an entry absent from
the native preview's current backing list.

Enter synchronizes the preview, checks the native action button, plays its select
audio and invokes `OnActionButtonPressed` with the resolved trinket. Explicit data
prevents a queued input signal from acting on a later preview. Ctrl+Enter similarly
uses `OnFavoriteButtonSelected` and the native checkbox's select audio. The native
controller owns confirmation, commands and equip/unlock/unequip sounds. Unaffordable
Unlock reads the row's details without dispatching a purchase. Close uses its
native input path. The existing `SimpleDialogScreen` handles confirmation and
returns to the originating row. There are no separate accessible Favorite or
Unlock/Equip/Unequip focus stops.

Player focus changes use the native grid hover sound. Category expand/collapse
uses an enabled native grid button's select sound, independent of whether Unlock
is available. Equivalent-focus refreshes are silent. Empty Favorites still has a
readable empty row and its container supplies a navigation sound.

The registration patch captures independent read services, never pooled
`Components`. Selection uses trinket GUIDs resolved before preview/actions.
Native `SetSrcList`, `Set`, filter and lifecycle notifications schedule updates after
initialization/data readiness. There is no periodic identity or availability scan.
Visual unregistration and shutdown remove the panel. The registration adapter and
shared update bridge target the actual declared native methods.
Details cache on first read and invalidate on inventory/language changes. Native
localization expands data-name references before parameter/icon formatting; shared
text cleanup preserves TMP line breaks between separate effects.

Preserve focus by control-specific widget ID and trinket GUID through updates;
the same trinket can occur in the tree and Favorites. Refresh its state in both.
Preserve category expansion. Equipping from the tree moves the leaf to the top; focus
keeps the same index in the group the player was browsing (clamped), so browsing can
continue there. When unlocking/unequipping moves a tree leaf, retain focus on that GUID
and reveal its new ancestor if necessary. Favoriting from the
tree keeps focus there. Unfavoriting from Favorites
selects its nearest remaining neighbor; removing its last entry transfers focus
to the main tree. Empty controls must be understandable and expose no item action.
Do not trust `lastTrinketEntry` as membership in the filtered list: native `Set`
can retain it after filtering. Also guard the empty-list case before calling
`FocusTrinket(null)`, which can index `trinketVisualEntries[0]` when no previous
selection exists. The adapter uses All and never previews an empty/null row,
so it does not expose these filtering edge cases through accessible controls.

## Verification

Direct deployment passed with zero warnings/errors. `script/test-trinkets.ps1`
audits declared Harmony targets/injections, localization and installed file hashes.
The text formatter suite passed 4,892 regressions plus native-corpus wording checks
on 5,444 entries across five locales, including preserved TMP breaks.

In a muted hidden Steam session, `script/probes/VerifyTrinkets.cs` passed 242
checks across all 21 native entries and recorded 35 native sound events. It checks
ordered membership, labels/helpers, native page synchronization, shortcuts through
shared input dispatch, disabled Unlock, category sounds, initial focus, moved-leaf
focus, modal return and final-favorite fallback. Equipment/unlock states are
temporary visual fixtures; native action callbacks are intercepted in this probe.

Separate native input checks temporarily favorited a locked trinket, confirmed
main-tree focus remained stable, closed/reopened with initial focus on Favorites,
and unfavorited it there. Its original favorite state was restored and focus
returned to the tree. A UI-only affordability fixture opened the real native
purchase confirmation; Enter from its initial text selected the cancel default,
returned to the same locked row, spent no keys and unlocked nothing. Escape closed
Trinkets and restored Game View. No equipment, purchase or saved-run advancement
occurred. Captured initial speech included the tree title, key balance and help.
Invocation and separate Clips of Extraction effect lines matched native text.

The native screen was opened directly via its screen event in the saved world;
the hub Cabinet interaction has source/asset verification only. Physical keyboard,
audible pacing/sound quality, actual purchases and actual equip/unequip remain
untested. The final session stayed hidden (`windowFocused=true`); it was stopped
and diagnostic startup disabled. Runtime logs contained the existing FMOD listener
warning and two failed diagnostic Harmony-overload lookups, corrected before the
passing probe; no handler errors followed. Singular cost wording and a dynamic
localized panel title were polished after live verification and rebuilt/installed.

Remaining encounter/manual checks (some structural items below have fixture coverage):

- Confirm scanner entry, normal opening, loaded screen readiness and close/return.
- Compare all 21 trinkets and native pages with the tree/Favorites membership.
  Verify equipped leaf first, Unequipped next, Locked last, no duplicates within
  the tree, omitted empty categories and current-aspect equipment state.
- Exercise native affordability states; confirmation No/Escape must spend nothing.
  Verify the existing dialog adapter's initial focus and return to the originating row.
- With an explicitly suitable test state, verify purchase completion, balance
  deduction without auto-equip, replacement/unequip and favorite persistence.
- Verify initial focus with/without favorites, category expansion/navigation,
  matching status/tooltips in both controls and Enter/Ctrl+Enter exclusivity.
- Verify focus follows leaves moved by unlocking/equipping, unfavoriting from
  either control, final-favorite removal and empty-control action guards.
- Check localized parameters, text icons and helper text against the native card;
  check speech order and keyboard repeats without extra speech interruptions.
- Build/install directly into the closed game; use hidden Steam diagnostics and
  inspect both runtime logs. Physical keyboard/audible speech verification remains
  separate from injected widget input.

Main source references: `TrinketsScreen.cs`, `TrinketsScreenVisual.cs`,
`TrinketSelectionUI.cs`, `CardUI.cs`, `PaginationHelper.cs`,
`InteractableSystem.HandleOpenUIScreen`, `Ares/TrinketsHelper.cs`, and
`Ares/WorldCommandSetEquippedTrinkets.cs` under `decompiled/Assembly-CSharp/ShinyShoe/`.
