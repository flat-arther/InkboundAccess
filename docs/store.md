# Cosmetic Vault

In the purchase confirmation dialog, Alt+P confirms the purchase and Alt+X cancels.

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

Opening and closing fades are disabled. Native catalogue initialization and loading still
complete before interaction. Content animations remain enabled; other native modal
screens, purchase locks and balance/price validation remain authoritative. `[screen-opening]`
log entries record native catalogue readiness and accessible focus from the native open request.

Closing requests only the native parent-store close; that path owns preview destruction. A pending
close blocks further actions and preview requests. The shared scene-cleanup guard waits for the
store and all three native child screens to leave the registry before the scene unloads, so a
queued preview close cannot access already-destroyed Unity objects. No fade is required.

F4 (`OpenStore`, remappable) or the HUD Menu's Cosmetic Vault button opens the native store
destination. `Screens/StoreScreen.cs` supplies one panel containing a Cosmetics tree, Filters
list. Escape closes the panel. `StoreCatalog.cs` holds managed catalogue, price, type and label rules.

The tree label includes the balance and native currency name, for example
`Cosmetics, 200 Vault Dust`. Balance-unavailable state is explicit. Sets start collapsed and
contain their individual cosmetics and bundles. Bundle children show the complete included
cosmetics, regardless of type/aspect filters. There are no accessible pagination controls.

Items, bundles and their contents include [audited catalogue artwork](cosmetic-artwork.md)
directly in their accessible tooltips, retaining any native description. Wide nameplate
artwork appears in the same tooltip where present. The standard Interface buffer can
review this text without purchasing or playing anything. These descriptions cover
static images; the native 3D character and emote previews remain separate.

Item labels follow the user's comma-separated format exception:

- `{name}, {cosmetic type}, {cost} {currency name}`.
- `{name}, Bundle, {cost} {currency name}`.
- Unaffordable labels append `Cannot afford`; owned items replace the price with `Owned`.
- Zero-cost items read `Free`. Unknown balance and offline availability are identified separately.
- Bundle contents read name/type without repeating the bundle price and are read-only.

Native descriptions, where supplied, belong to the widget tooltip, never item labels.
Unavailable/owned items are disabled for purchase but remain focusable for browsing and preview.
Disabled bundles still expand/collapse with Right/Left so their contents can be inspected.

Focus shows/updates the game's native item visual preview, including emote animation, without
mounting an accessible details window or submitting a purchase. The preview's native UI layer
opens once; subsequent focus changes update that same visual. Enter on an eligible item or bundle
opens a shared confirmation dialog naming the item and quoted price, with Purchase and Cancel.
Only explicit Purchase activation submits the native purchase button. It rechecks current target,
ownership, balance readiness, affordability, native lock/button state and quoted versus current
source/preview price. Changed prices require opening a fresh confirmation. A pending native
request blocks repeat submissions; the game owns the transaction, errors and currency refresh.

Filters comprise aspect checkboxes, one checkbox per cosmetic type present in the catalogue
(all emotes share Emote; appearance slots, nameplate and effect slots use native labels), Bundles,
and Hide fully owned cosmetic pages. Aspect boxes start checked when the accessible Vault opens.
Unchecking an aspect hides its exclusive cosmetics and bundles. Entries shared with a checked
aspect remain visible. When all aspect boxes are unchecked, only universal entries remain eligible.
Type and bundle boxes start checked and retain process-local choices. Disabling every type and
Bundles shows no results. Expanded bundles retain their complete contents. Sets with no matching
entries disappear. Hide fully owned cosmetic pages uses the native whole-set ownership rule and
checkbox callback.

| Control | Action |
| --- | --- |
| F4 in gameplay, Equipment, Party or Menu | Open the store (`OpenStore`) |
| F4 in the store | Close using the configured OpenStore chord |
| Tab / Shift+Tab in the store panel | Move between Cosmetics and Filters |
| Up / Down, Home / End, Page Up / Page Down | Browse/jump within the tree or filters |
| Right / Left on a set or bundle | Expand/enter or collapse/return |
| Enter on a set | Toggle expansion |
| Focus an item or bundle-content row | Preview visually without purchasing |
| Enter on an affordable unowned item or bundle | Open purchase confirmation |
| Enter / Space on a filter | Toggle the filter |
| Left / Right or Up / Down in confirmation | Browse Purchase and Cancel |
| Enter / Space on Purchase | Revalidate and submit the native purchase |
| Escape in confirmation | Cancel and restore the store selection |
| Escape in the store, or Close | Close the preview and store through native handlers |

Object sonar modes are configured through Ctrl+M > Settings; its former Ctrl+F4 toggle is retired.
Roots, filters, set branches and surviving item/content rows remain mounted. Reconciliation uses
stable set/item GUID paths and scoped silent focus restoration, preserving surviving expansion,
selection and modal focus. Balance/ownership updates refresh labels and availability in place.
Native scene destruction clears cached references. Preview updates never open another native
layer while a different accessible modal owns focus. No pooled Components are retained.

`script/test-hud.ps1` audits native patches, layout types, localization and installation; exercises
the real F4 binding; and runs `tests/UI/StoreChecks.cs` against the installed managed catalogue
rules and store row. Checks cover labels, affordability/readiness combinations, native prices,
type/aspect intersections, bundles, changed quotes, disabled-bundle inspection and modal focus.
Native visual preview timing, currency refresh and purchase behavior remain live-verification
tasks. Automated checks perform no purchases.
