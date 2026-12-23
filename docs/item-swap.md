# Vestige replacement, extraction and consumable replacement

In the destruction or extraction confirmation, Alt+C confirms and Alt+X cancels.

Focused item details use [custom review buffers](buffers.md) with the existing
Alt controls. Artwork is included there; set breakdowns stay out of tooltips.

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

Interaction starts once the incoming card and native inventory/hand state are ready, without
waiting for the intro video or opening flag. Modifications do not require an incoming card.
Browsing leaves visual playback intact; selection/cancellation clears presentation-only opening
state before the normal native handler runs. Card artwork loading does not block ready item data.
The native input handler blocks only outro playback; an intro continuing after preparation cannot
discard the queued native submit. Other native input instructions and video playback stay intact.
Outgoing/closing states, missing item/binding data,
native locks, eligibility and required-selection cancellation restrictions remain authoritative.

`Screens/EquipmentSwapScreen.cs` adapts the native swap screen when picking up a vestige or
consumable requires replacing an equipped item, and when a vestige modification service opens
the same native screen. General local inventory review and consumable
use are provided by the separate [Equipment HUD](equipment-hud.md).

## Vestige extraction and modification

The modification panel uses the game's action instruction as its title, followed by a vestige
tree and Cancel. There is no incoming item row. Equipped vestiges use the same inventory order,
descriptions and expandable set breakdown as replacement. Initial focus goes to the first eligible
vestige. Ineligible vestiges remain present for inspection with activation disabled.

Up/Down browse rows, and Right/Left expand, enter, collapse or return through sets. Enter/Space
on a vestige or one of its set rows selects that vestige. Destructive services open a confirmation
dialog titled "Destroy [vestige name]?" The Vestige Extractor focuses a text row listing the permanent points gained for
each set, combining repeated contributions. It gives a resulting total when the player has points
in that set from other sources. Use the usual Alt review controls on the gains row to read each
affected set's current count and bonus thresholds.

Enter on the gains row confirms destruction. Tab or Down moves to the buttons. When no
summary is available, focus starts on Confirm. Left/Right moves between
Confirm and Cancel. Enter/Space activates the focused button. Cancel or Escape returns to
the selected row without using the service, including when the service requires a selection.
Confirm keeps focus in the dialog while the game processes the request. When the service
ends, the extractor closes before the dialog so focus returns directly to Game View.
If another selection is available, the dialog closes over the refreshed choices.

In the modification panel, Tab and Shift+Tab move between the tree and Cancel. Enter/Space
on Cancel or Escape invokes native cancellation when the service allows it. Required selections
disable panel cancellation.

Eligibility comes from native rarity and untouchable-item filtering. Actions validate current
inventory/entity identity, service handle, native highlight and button availability, data readiness and
lock state. Local modification events capture fresh read-only services without retaining pooled
components. This also supports other native vestige modification services through their own
instruction and selection handler.

## Item replacement

The panel contains a choices tree for vestiges or a list for consumables, followed by Cancel.
The first row is labeled `Incoming vestige` or `Incoming consumable` and describes what will be
received. Initial focus goes to the first equipped replacement choice below it.

The incoming vestige is a tree item without an activation handler. Both incoming and equipped
vestiges expand to their set names. Their custom item buffers contain current counts, every
threshold effect and Earned markers, as in draft buffers. Counts describe the current build, not
a predicted build after replacement. Consumables use a static incoming row and replacement buttons.
Equipped choices include their name, rarity, primary and dynamic attribute totals, full effect
description, and vestige set names. Incoming descriptions use the native prepared card text.

| Control | Action |
| --- | --- |
| Up / Down | Browse choices and expanded set rows |
| Right / Left | Expand or enter vestige sets / return or collapse |
| Enter | Replace the equipped item on a choice row; toggle expansion on the incoming vestige |
| Space | Replace the equipped item on a choice row |
| Enter / Space on an equipped vestige's set row | Bubble to the parent vestige and replace it |
| Enter / Space on the incoming vestige's set row | No replacement; the incoming parent has no activation handler |
| Tab / Shift+Tab | Move between choices and Cancel |
| Escape | Invoke native cancellation when allowed |

Replacement resolves the current slot and checks both inventory and entity handles, the native
highlight filter, button availability, and screen/hand readiness before submitting its game button.
Disabled equipped items remain inspectable. Inventory identity or eligibility changes silently refresh
the choices inside the existing panel and choices container, preserving focus and invalidating old
callbacks. Refresh builds only the replacement rows, without constructing a temporary panel or
action controls. The choices container is replaced only when switching between a list and a tree.
This prevents inventory updates just before a native close from reopening the panel.
Temporary native invisibility retains the mounted panel with actions disabled; local opens and
closes invalidate old callbacks. World commands
are blocked while the item swap is visible, including its opening period. Native pooled callback
components are not retained; read-only services are captured independently.

`script/probes/VerifyUpgradeDraft.cs` includes isolated game-thread fixtures for both modes,
incoming labels and structure, descriptions and sets, incoming activation safety, equipped set input bubbling, native button
submission, disabled/stale choices, opening/lock gates, cancellation, and inventory refresh.
It also covers the modification tree without incoming cards, initial eligibility, set-row native
submits, changed/invalid service handles, hand locks and required-selection cancellation.
It intercepts native submits and speech, so it does not establish real loot transactions or audible
output. Real full-inventory pickup/replacement and localized live item text still need gameplay
verification.
