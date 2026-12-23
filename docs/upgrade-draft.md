# Upgrade drafts and binding replacement

Alt+R presses Reroll once when available. The normal cost and pending request checks apply.

Focused item details use [custom review buffers](buffers.md) through the
existing Alt review controls. Artwork is included there; F2 retains its stats action.

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

Binding replacement labels its first static row `Incoming binding`, inside the choices list.
The equipped binding choices follow it. See [item replacement](item-swap.md) for the corresponding
vestige tree and consumable list.

`Screens/UpgradeDraftScreen.cs` adapts the game's shared draft visual. It covers augmenting a binding,
inscribing new power, drafting a binding, calling forth a vestige/items, and ascending a binding.
The title is read directly from the game's localized screen title.

Native draft and replacement submits remain usable during intro playback. Only the input
handler's video gate changes to block outros; playback and all other native checks remain.
Draft actions first retire the intro waiter and complete required native layer bookkeeping.
If that layer transition is still pending, `DraftSubmission` holds one action until the native
wait flag clears, then revalidates the root, draft generation and eligibility before submitting.
Closure, replacement data, loss of modal ownership and shutdown discard pending actions.

## Layout and controls

The accessible screen is one panel containing a choices list (a tree for vestige/item drafts),
followed by the game's action buttons.
Composed labels and descriptions separate their parts with newlines (`\n`), including action costs,
set names, thresholds and earned markers. Punctuation within native game text is preserved.
It uses the shared widget defaults.

- The list contains a button for each active choice, in the game's left-to-right order.
- Ascensions put the Current Binding comparison first as static text. Initial focus starts on the
  first enabled choice when there is one; the comparison stays available above it.
- Labels contain the game title/name, rarity, price/Free, visible banner wording, quest marker,
  and the associated binding's name for an augment.
- Descriptions contain the game's Will cost, cooldown and prepared effect description, including
  equipment stat rows where present. Supplemental keyword explanations are deferred.
  Will cost and positive cooldown are explicitly labeled; Restoration reads
  `1 Will\n5-turn cooldown\nRestore 4 HP to yourself or an Ally.`
- Reroll follows the list when offered, labeled with its native cost and currency text.
- Pass follows when offered, labeled with its native healing amount.
- Leave is last. An empty draft contains the game's no-choices message as static text in the list.

| Key | Action |
| --- | --- |
| Tab / Shift+Tab | Move between the list and action buttons |
| Up / Down | Read the previous/next list entry |
| Home / End | First/last list entry |
| Page Up / Page Down | Move by the shared list page size |
| Enter / Space, on key-down | Select the focused choice or action |
| Escape, on key-down | Leave through the game button |

Vestige/item drafts use the shared tree widget. Each outer row selects its native card with Enter
or Space on key-down; its description lists any set names under **Sets:** after the effect text.
Expand the choice to find one child row per visible native set icon. Each set row is named after
the set and describes its earned set count and threshold bonuses. The review buffer gives each
threshold its own entry and marks reached thresholds **Earned**. Counts reflect the current build.
Choices without sets are leaf rows. Enter and Space on a set row bubble to its parent choice and
select that vestige, just as on the choice itself.

| Tree key | Action |
| --- | --- |
| Right Arrow | Expand a choice; when expanded, move into its first set |
| Left Arrow | Return from a set to its choice; on an expanded choice, collapse it |
| Up / Down | Move through visible choices and set rows |
| Home / End | First/last row at the current level |
| Ctrl+Home / Ctrl+End | First/last visible row in the entire tree |
| Page Up / Page Down | Move through visible rows by the shared page size |

Tab and Shift+Tab move between the tree and action buttons. The reroll waiting entry uses the same
tree container and returns to collapsed choice rows after refresh.

Moving focus only reads a choice. There is no added confirmation step. Disabled choices and buttons
remain readable. Their `Enabled` predicates prevent activation through the shared input/UI machinery.
A disabled vestige (for example one you cannot afford) still expands to show its sets, which read
as disabled with it.
Prices and effects use game text and localization contexts; text icons use the shared
[icon formatter](text-formatting.md). New mod text follows the game's vocabulary.

## Readiness and state

The panel is pushed once the native cards are ready, the visual is visible/interactable and its
transaction lock is clear. Intro videos, the opening-complete flag and presentation lock timer
do not delay interaction. Artwork loading also does not gate prepared choice data. Browsing leaves
the intro running. Before a selection, reroll, Pass or
Leave, the adapter cancels the intro waiter/scheduled intro, completes required native gamepad
bookkeeping exactly once, and revalidates the action before native submission. Closing or new
draft data also cancels old intro callbacks. Outgoing/closing states still block interaction.
World bindings are disabled during any genuine loading gap through the game
view's `Enabled` predicate; held navigation also checks that state.

After mounting, temporary native locks disable the panel's actions while retaining its widgets
and focus. Activations resolve the current card identity and go through `GameButtons.Click`, keeping
the game's input gates, callbacks, commands, validation and analytics in charge.

Ordinary native Set updates also retain the panel and action controls. Changed choices replace only
the choices subtree, preserving expansion and restoring logical focus silently. A change between
binding lists and item trees replaces just that container. Temporary invisibility retains the
mounted panel with actions disabled. See [UI refresh](ui-refresh.md) for the shared policy.

An item purchase can keep the screen open. Native purchase updates refresh cached label/description
text and dynamic availability without rebuilding the choices. A focused card announces a changed
label, such as its purchased banner. Identity includes item handles, or data/binding identity plus
card occurrence for duplicate choices. A new draft/reroll invalidates the old generation and removes
old callbacks. Close/destruction removes the root and clears references.

The native screen sets the reroll button and all prices only when a draft opens, and purchases
refresh the cards but not Reroll. The adapter therefore also checks the game's current rules
(`CanReroll` for each mode, `CanDraftItem` for items) in `Enabled`, on activation and again before a
deferred submit. These checks can only disable a control, so the native state is kept current too.
After a purchase, or when the native inventory area resets (its hash covers currency, inventory and
status effects), the adapter recalculates item and reroll prices, refreshes the cards through
`UpdatePurchasedState` if a price or affordability changed, and updates the reroll button's state and
color. This also re-enables Reroll when it becomes affordable and corrects the visible screen.
Free drafts keep their native -1 price.

Reroll closes the old native draft and requests new choices through the game's mode-specific reroll
handler. The accessible panel, list and action widgets stay mounted. An accepted reroll invalidates
old choice callbacks, clears the list and focuses (and announces) a localized `Rerolling` entry in
the choices. The Reroll button reads `Rerolling` while waiting. The panel and choices stay enabled
and navigable; the individual buttons' `Enabled` predicates and Escape are locked while waiting.
The native refresh supplies the replacement choices; once data and interaction gates are ready, the
same list replaces the waiting entry with those choices, restores action availability and, if focus
is still in the choices, focuses and announces the first enabled choice. Focus moved elsewhere
while waiting stays there.
Pass and heal consumes a passive/stat draft through the game's handler. Leave queues the native close
route; it does not perform Pass and heal. Reopening a reward depends on the interactable's game state.

## Binding replacement

When a new binding has no free allowed slot, the game opens its separate replacement screen.
`Screens/BindingSwapScreen.cs` supplies a panel with one list and Cancel. The incoming binding is
static text at the top. Allowed occupied slots follow as binding buttons. Selection uses the native
binding-hand button, allowing the game to emit and validate its slot-selection event.

The same list/navigation/activation keys apply. Escape or Cancel uses the game's close callback,
subject to its readiness and cancellation rules. The replacement panel is usable once the incoming
card and native hand are ready, even during intro playback, and blocks world input during opening.
An action clears presentation-only opening state before invoking the normal native handler.
Item/vestige inventory swap and
modification screens are outside this binding replacement adapter.

After mounting, temporary native invisibility disables actions without removing the binding
replacement panel. The native close event removes it immediately; a closing screen cannot mount
it again. This keeps animation visibility changes from producing a second opening announcement.

## Implementation and verification

The adapters use Harmony postfixes on methods declared by the actual target type. Per-frame readiness
and pending updates run in `Core/Ticker.cs` before deferred UI announcements. Startup order is unchanged.
Game APIs are used on the game thread, and adapter failures are caught and logged.

`DraftReadContext` independently retains the needed read-only/service references. Native screen
`Components` are pooled; their world/database fields are cleared when the callback returns. Each
local draft/reroll or binding replacement opening refreshes the retained references, including when
the same visual is reused in a later run. Augment binding resolution must not use the released wrapper.
Panels are committed only after complete construction and successful mounting; a failed first
readout cannot leave a detached root that prevents retry. Temporary opening invisibility retains
the pending draft while waiting for readiness.

`script/probes/VerifyUpgradeDraft.cs` exercises isolated Unity fixtures through the opt-in debug bridge.
It intercepts screen-reader output and native submits, restores the previous UI manager and adapter
state, and destroys its fixtures. It sends no desktop input or world commands and changes no save.
It covers readiness/timer gates, list/button structure, readable disabled states, normal submit,
lock/unlock, purchase refresh, conditional actions, stale activation rejection, static ascension
comparison, empty drafts, and shared icon formatting. It is not an end-to-end purchase or replacement test.
Reroll fixtures check retained panel/list/action identity, waiting-text focus, disabled buttons and
Escape, queued stale-choice rejection, native close/open retention and refresh only after readiness.
Vestige fixtures cover multiple set children, collapsed initial choices, description set names,
current counts, thresholds and earned markers, expansion/parent navigation, set-row Enter/Space bubbling,
native card selection, disabled choices and retained tree/set structure through reroll. Set names
and effect localization are stubbed only for these synthetic definitions; production uses native
keys and the same unit localization context as the game's set tooltip.
The companion replacement fixtures also check allowed-slot filtering, changed binding identity,
native hand-button submit and cancellation. Slot eligibility is stubbed for those isolated checks;
the game's real eligibility calculation is retained in the adapter.
The lifetime regression calls native pool release before mounting an augment panel, using a valid
but absent binding handle against an isolated empty ability database. It also verifies replacement
context retention, a failed first build followed by successful retry, and temporary opening invisibility.

`script/test-draft-submission.ps1` checks the production pending-action lifecycle, including
duplicate suppression, eligibility/data changes, modal changes, unmount, destruction and shutdown.
`script/test-draft-input.ps1` checks the transpilers against real installed native method bodies
and constructs Harmony's lifecycle class processor to catch reserved-hook discovery failures.
The helper is named `PrepareForAction`: Harmony treats `Prepare` as a special patch hook.

`script/probes/VerifyLiveDraft.cs` observes real openings and completion/native-action counts.
Installing it only observes. Explicitly setting `DevContext.Values["liveDraftAction"]` to `leave`,
`reroll` or `choice` arms one real accessible activation; setting `liveDraftDuringVideo` to true
waits for actual playback. These actions spend native currency and change the saved run.

On 2026-11-05, real vault and augment drafts verified early Leave, reroll and selection,
retained reroll roots, exactly-once intro completion, and actual equipped rewards. Real full-inventory
replacement completion, localized stat mapping, visual appearance, audible pacing and physical
keyboard input still require gameplay verification. The development log records individual runs.
