# UI refresh and focus restoration

Screens use Escape for closure without a redundant Close focus stop. Native eligibility and
modal/transaction locks still apply. Confirmation dialogs retain their affirmative and cancel
actions. Enter on a text row bubbles to `Dialog`, which activates its designated default button;
the default is the first affirmative action unless a caller explicitly selects another one.
Escape follows the independent cancellation mapping. Hidden or disabled defaults do not activate.

`Hidden` and `Enabled` are live predicates, not cached availability values. Focus and navigation
read visibility; activation and input dispatch read availability. Disabled controls remain readable.

Screens never disable their containers (panels, lists, trees, dialogs, tab controls and pages).
`Enabled` is inherited, so a disabled container would swallow navigation into it and read every
control as disabled. Each UI instead puts its loading, modal and transaction locks on the individual
activatable controls (buttons, values, tree and table rows, dropdowns, tabs); lock a tab page through
`TabControl.GetTab(index).Enabled`. A disabled control still disables its own children, such as a
vestige's set rows. A disabled tree row cannot be activated (Enter and Space are consumed) but still
expands and collapses, because expansion is inspection rather than activation.
Input dispatch also checks that the current focus path is still valid before delivering input.
There is no periodic scan of widget predicates or text to discover changes.

Native `BaseScreenVisual.Start`, `SetVisible` and `SetInteractable` lifecycle changes notify
`ScreenLifecycle`. First initialization matters even if the Canvas already has the requested value.
`UIManager.RootStateChanged` then reconciles the root queue and announces genuine entry, including
reopening the remaining-Will warning. Content refreshes repair only their own focused subtree;
an unrelated background update cannot silently discover a newly visible dialog. Equivalent focus
restoration does not invalidate an opening/navigation announcement. No dialog-specific refocus
workaround or per-frame visibility comparison is required.

The manager owns focus return across the root queue. Ordinary closure removes the root and
lets the manager descend the next root's remembered focus path and announce once. Screens do
not capture an underlying control on opening or silently restore it on closing, including
Mod Settings popups and tutorial dialogs. Capture/restore is reserved for replacing controls
during an in-place update. Setting an already focused control is a no-op; intentional rereads
use `Refocus` or `FocusOptions.Search` for an exact result. A reread leaves focus handlers alone.

## NodeUI branches

Expandable entries in a vertical list open submenus by default. Trees and horizontal lists
default to inline expansion. Set `ChildExpansion` on the list or `ExpansionMode` on an entry
to override the default. Inline branches join the surrounding visible rows.
Right expands, then enters. Left returns to the parent or collapses. In a submenu Right enters
immediately, Up and Down stay within it, and Left or Escape returns to its owner. An item with no
primary action also opens with Enter. Space toggles a checkbox independently of expansion.
Dropdown options remain private. Checked and expanded states are read separately from the value,
including in the Interface review buffer. The tree retains level navigation and simplified mode.

Tree collapse changes child visibility in one batch. If focus was inside the collapsed branch,
the manager repairs its path to the visible parent and announces that one transition. A collapse
of the focused row only reads the changed expanded/collapsed value. Silent structural updates
repair focus silently. There is no intermediate silent focus move followed by duplicate focus.
Native lock overrides, including the emote wheel's `SetLocked`, also notify lifecycle dispatch.
Emotes retain their modal until native visibility confirms closure; the Cosmetic Vault retains
its outer shell's ownership while its inner catalogue hides. Releasing that owner precedes
returning focus to Game View.

`ScreenUpdates` hooks declared native Set/Refresh/data methods. It schedules only the affected
adapter on Unity's thread, coalescing repeated notifications before the existing ticker flush.
Native button `StateChangedSignal` notifications invalidate only their mirrored widget. Data
events do not rescan root ownership; actual modal/container lifecycle changes do. Mod-owned
changes (chat/event filters, journal entries and speech-backend settings) schedule their own view
updates at the point of change. Neither system uses a timer to rebuild content.
Unity locale initialization and `SelectedLocaleChanged` also update the mod's locale tables and
affected cached item/HUD descriptions through notifications, replacing the per-frame locale poll.

Prefer interaction as soon as authoritative data is ready. Presentation videos, animations and
cosmetic input timers should not gate accessible controls when the native action can safely run
without them. Preserve actual loading, modal ownership, transaction and eligibility restrictions.
For drafts/replacements, `DraftPresentation` leaves intros visible during browsing and retires
unfinished intro state safely before action/closure; completion bookkeeping runs exactly once.

Native menu opening/closing fades are disabled for Logbook, Cosmetics, Cosmetic Vault,
run results, Trinkets, aspect selection and Appearance. These are all native screen overrides
that request a fade; other screens already inherit a no-fade default. Native scene loading,
data initialization and action locks remain unchanged. Logbook separately skips its post-run
reward animation sequence; other screens retain their content animations.

Menu scene unload requests are held until their owning native screens leave the screen registry.
`ScreenSceneCleanup` intercepts only named unloads for these seven menu scenes. The store waits
for Cosmetic Vault, Store, Store Buy Item and its decoration screen together. The ticker then
reissues one coalesced native unload request; no pooled event/components are retained and no
fixed delay or fade is introduced. Other scene transitions retain their existing path.

This addresses the shared ordering hazard: native menu close handlers enqueue scene unload
before screen destruction, allowing queued close events to reach visuals during teardown.
The confirmed store failure was a `NullReferenceException` in `StoreFocusUI.SetVisible`, called
by a separate preview-close request while the parent store was tearing down. The store adapter
now leaves preview destruction to its parent close. The other menu paths share the ordering
pattern, but equivalent crashes there have not been reproduced.

Mounted screens refresh in place. Retain the root and unaffected controls; change labels/state on
existing widgets, reconcile changed rows, or replace only the affected subtree. Root removal is
reserved for actual closure, destruction or a different native visual.

For structural updates, capture focus before mutation, batch the changes, then restore focus.
`Widget.ReplaceChildren` already performs this capture/batch/restore for its subtree.

Restoration announces according to how overt the refresh is. By default (`announce: null`) an
equivalent restore (matching focus key) is silent and a move to a different control is announced,
since event-driven refreshes usually follow the player's own action. Pass `announce: true` to always
announce the landing control (for example after a reroll), and `announce: false` only for background
refreshes the player is not meant to notice (HUD, chat, events, native re-sends). Within one batch,
any announced focus move speaks the final path once; a later silent equivalent restore does not
cancel it. Stable
`FocusKey` values (or stable widget IDs) let `UIManager.RestoreFocus` restore an equivalent control
silently. If it disappeared, restoration follows the captured child positions, clamping and skipping
hidden controls. A collapsed surviving ancestor is the positional fallback boundary. Matching a
descendant key can open its ancestors so it is reachable. A null capture leaves focus elsewhere
alone; restoring a covered root prepares its remembered focus without taking focus from the modal.
Equivalent restoration also preserves the original deadline of a pending focus announcement;
repeated refreshes must not move that deadline forward and prevent speech from running.

This follows the template's `CaptureFocusKey`/`RestoreFocus` in
`D:\games\Accessibility-mod-template\Accessibility-Mod-Template\src\UI\uiManager\CAIUIScreenManager.lua`.
Inkbound's corresponding implementation is `third_party/NodeUI/UIManager.cs`. Keep this policy in `AGENTS.md`
for future screen work.

## Widget identity validation

Mounted mutations validate incoming IDs directly against `UIManager.WidgetsById`, without copying
that registry or scanning existing roots. Detached roots maintain a separate ID dictionary,
updated as children are added, removed or reparented; mounting retires it in favor of the manager's
registry. Validation still walks the incoming subtree, rejects destroyed/owned widgets and cycles,
and detects duplicate IDs both within that subtree and across the target namespace.

Bulk additions validate every incoming subtree before attaching any. Replacements exclude only
the outgoing widget instances when checking existing IDs, so removed IDs can be reused while
conflicts elsewhere still fail before any children are removed. The manager registry continues
to follow actual attach/detach lifecycle changes. This does not alter focus or navigation policy.

`script/test-ui-refresh.ps1` includes duplicate, atomic bulk-add/replacement, detach, reparent and
remount checks in its installed-widget suite. `script/test-typeahead.ps1` independently covers
matching, ranking, provider traversal and search lifecycle behavior.

## Screen audit (2026-11-15)

| Screens | Refresh behavior |
| --- | --- |
| Main menu, resume/name dialogs, offline mode, name change | Native registration creates the UI; sync changes state/text on existing controls. Dialog dismissal removes the corresponding root. |
| Settings, appearance/colors, aspect selection, pause, code redemption, player stats | Retain roots and controls; native values and visibility refresh in place. Native visual replacement/destruction owns teardown. |
| Game View, equipment HUD, Party HUD, teammate builds, tracked quests | Retain gameplay roots; reconcile changed rows with captured/restored focus. Party member reordering moves existing rows directly. A world/session reset clears obsolete content. |
| NPC conversations | Retain one vertical list across line/mode changes; quest pages focus the quest name, voiced ordinary lines focus Advance, and unvoiced lines focus text. Same-page refreshes preserve focus. |
| Shared dialogs and tutorials | Repeated native Set calls refresh existing controls. Shared dialogs retain all three native action slots and update their visibility and default action. |
| Reward notifications | Timed rewards and passive banners have no accessible root; they go to Events. Retain confirmation dialogs while their presentation is active; refresh text and visibility. Native presentation completion closes them. |
| Upgrade drafts | Retain panel/action controls across choice updates and rerolls. Refresh the choices subtree, preserving logical focus and expansion. A change between list and tree replaces only that container. Temporary invisibility disables actions without removing the panel. |
| Binding and item replacement/modification | Retain panel/Cancel and refresh choices with focus restoration, including repeated local opening updates. A change in choices container type replaces only that container. Native closure removes the root. |
| Logbook and its pages | Retain root/tabs; rebuild affected page content with focus restoration, including language updates. Collection/leaderboard filters remain mounted while their results change. |
| Trinkets | Retain panel, catalogue tree and favorites list; refresh their rows and preserve stable item focus and expanded categories. |
| Run results | Retain panels, trees and action controls during Set updates; refresh content and restore focus/expansion. Party player rows are retained across preview updates. |
| Sea Breach choices | Reconcile choice buttons in the existing dialog and restore focus; story/state changes refresh existing widgets. Native container closure removes it. |
| Events log | Reconcile event rows and restore focus in its mounted list; closing returns to the previously captured UI. |
| HUD menu, emotes, Cosmetics and Cosmetic Vault | Retain menu buttons, emote list, cosmetic categories/dropdowns and store catalogue tree/filters. Reconcile changed slot/GUID rows/options with scoped silent focus restoration; store focus updates one native visual preview without an accessible details root. Native closure/destruction removes roots. |
| Cinematics | Refresh the active cinematic reference in the existing skip panel; cinematic completion removes it. |

The refresh sources below replace timer-driven predicate/text comparisons. All native roots also
use the shared lifecycle notifications; mod-owned roots open and close through explicit actions.

| UI | Authoritative update source |
| --- | --- |
| Main menu and resume/name dialogs | Native initialization, Play, Resume Run `Set`, Show Name Field, input deactivation and both resume closure callbacks. |
| Native Settings and offline mode | `RefreshCurrentPage`, `SelectButtonPage`, opening and `PopulateAvailableRegionsDropdown`. |
| Appearance | Native color/hair/decal/panel/name setters and completion of the player's edit action. Initial data readiness can defer a build; it does not trigger recurring refreshes after initialization. Independent services replace the retained pooled Components reference. |
| Aspects | Native `Redraw` updates the existing tree. |
| Pause, code redemption, display-name editor, Player Stats, login queue, run-start summary | Lifecycle events replace availability scans. Text and values are read live. Desync additionally follows native `SetMode` for its default action. |
| Equipment and Party HUD, teammate builds and tracked quests | Native hand `UpdatePile`/`SetItem`/swap updates, Party `SetPartyMemberData` and GameFsm world changes. `UpdatePile` runs inside the native content-change gate; the every-frame `UpdateAbilities` wrapper must not schedule accessible refreshes. Native button state signals update mirrored controls. |
| Chat and feedback | Native chat mode/message/availability changes, chat output-setting events, feedback lifecycle and editor events. |
| Conversations, shared dialogs and native tutorials | Native `Set` and lifecycle callbacks; conversation-list Enter activates the current stage's button, while shared dialogs retain their designated default action. |
| Notifications | Existing native coroutine/presentation hooks schedule confirmation data changes and close on native completion. |
| Drafts and binding/item replacement | Native Set/lock/container/purchase changes and existing local opening/closure events. Draft submission retains its real deferred transaction bookkeeping. |
| Logbook | Native page-wrapper, tab and leaderboard result/error updates; existing dirty-page callbacks schedule affected content. |
| Trinkets | Native `SetSrcList`, `Set` and filter changes update both retained projections. |
| Run results | Native Set/SetPlayerPreview operations and lifecycle events. |
| Run configuration and daily challenge | Native rank/choice/daily data setters and existing request-completion callbacks. |
| Sea Breach | Native Set/description/lock/container changes. |
| Cosmetics and Cosmetic Vault | Native Set/display-item/catalogue/currency/preview updates and explicit filter actions. No periodic store reconciliation remains. |
| Events and Mod Settings | Journal changes, output-filter changes and speech-settings notifications. Ordinary setting widgets already update from their own change events. |
| Cinematics | Native skippable-flag setter and cinematic-playing event. Independent services are resolved during these events; there is no input-update UI observer. |
| Mod tutorials and startup notice | Actual lesson/context progression and one-time startup readiness; they do not scan widget availability. |

Continuous gameplay observation, review-buffer context selection, audio-preview expiry, tutorial
progress and pending transaction/move deadlines still run on the game thread. These are separate
from UI availability: they neither snapshot predicates nor periodically rebuild screen content.

## Verification

`script/test-ui-refresh.ps1` compiles and runs managed checks against the installed widget
implementation without Unity, input, or speech. It covers root/container retention, stable-key and
positional restoration, nested tree focus, modal/sibling focus protection, and dialog button refresh
and reordering. Continuous modal refresh checks capture speech log output without initializing
a speech backend and verify opening/navigation readouts run once. It does not establish native
screen timing or audible output.

The same checks cover silent background updates before repeated dialog openings, live hidden and
disabled predicates without a refresh, input-time focus repair, preservation of pending speech,
coalescing native updates and shutdown cleanup. `script/test-screen-updates.ps1` validates every
configured native refresh method and lifecycle target against the installed game, verifies callback
methods in the mod and checks the installed DLL. This validates binding coverage, not runtime
Harmony execution or audible output.

`script/probes/VerifyUpgradeDraft.cs` additionally includes isolated Unity fixtures for repeated draft
Set updates, replacement inventory refresh, temporary invisibility, stale callbacks and closing.
These fixtures require a live development session. The development log records what actually ran.

`script/test-ui-transitions-live.ps1` requires an authorized hidden development game at Game View
with default menu hotkeys and English speech. It checks simplified-tree Left speech and three
open/close cycles for Emotes, Mod Settings, Chat, Events and Cosmetic Vault, including enabled
Game View readouts and unchanged reported focus. It also checks the remembered settings row
after closing a confirmation and binding capture, with exactly one return readout.
It uses game-thread input, not desktop input.

Replacement screens retain the mounted panel, Cancel control and choices container while
repopulating the changed choices through `ReplaceChildren`. Only a list/tree mode change replaces
the choices container, using scoped focus capture/restoration. No temporary panel is constructed
for a content refresh. Background inventory updates restore silently.

## Collection pagination

Lists, trees, Item branches, grids and data tables default to continuous navigation.
Set Pagination to a PaginationOptions instance to opt in. Automatic mode follows focus
across pages. Manual mode keeps row navigation on the current page and requires a screen
action for explicit page changes. Page Up and Page Down keep their existing stride.
In-memory typeahead searches across pages. Search positions count matches, and page
changes use a separate localized announcement. Use PageChanging for a veto and
PageChanged for completed navigation. Existing screens keep continuous navigation.

For large lists and trees, SetPageSource accepts an indexed widget factory or a deferred
page request. Complete requests on the game thread. Keep persistent state keyed by the
model ID, as rows leave the widget tree when their page is replaced. Supply SearchIndices
for cross-page search when only one page is mounted.
