# UI refresh and focus restoration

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
`Widget.ReplaceChildren` already performs this capture/batch/restore for its subtree. Stable
`FocusKey` values (or stable widget IDs) let `UIManager.RestoreFocus` restore an equivalent control
silently. If it disappeared, restoration follows the captured child positions, clamping and skipping
hidden controls. A collapsed surviving ancestor is the positional fallback boundary. Matching a
descendant key can open its ancestors so it is reachable. A null capture leaves focus elsewhere
alone; restoring a covered root prepares its remembered focus without taking focus from the modal.
Equivalent restoration also preserves the original deadline of a pending focus announcement;
repeated refreshes must not move that deadline forward and prevent speech from running.

This follows the template's `CaptureFocusKey`/`RestoreFocus` in
`D:\games\Accessibility-mod-template\Accessibility-Mod-Template\src\UI\uiManager\CAIUIScreenManager.lua`.
Inkbound's corresponding implementation is `src/UI/UIManager.cs`. Keep this policy in `AGENTS.md`
for future screen work.

## Screen audit (2026-11-04)

| Screens | Refresh behavior |
| --- | --- |
| Main menu, resume/name dialogs, offline mode, name change | Native registration creates the UI; sync changes state/text on existing controls. Dialog dismissal removes the corresponding root. |
| Settings, appearance/colors, aspect selection, pause, code redemption, player stats | Retain roots and controls; native values and visibility refresh in place. Native visual replacement/destruction owns teardown. |
| Game View, equipment HUD, Party HUD, teammate builds, tracked quests | Retain gameplay roots; reconcile changed rows with captured/restored focus. Party member reordering moves existing rows directly. A world/session reset clears obsolete content. |
| NPC conversations | Retain the conversation list and quest dialog across line/mode changes; update text and the intended readout focus. |
| Shared dialogs and tutorials | Repeated native Set calls refresh existing controls. Shared dialogs retain all three native action slots and update their visibility and default action. |
| Reward notifications | Timed rewards and passive banners have no accessible root; they go to Events. Retain confirmation dialogs while their presentation is active; refresh text and visibility. Native presentation completion closes them. |
| Upgrade drafts | Retain panel/action controls across choice updates and rerolls. Refresh the choices subtree, preserving logical focus and expansion. A change between list and tree replaces only that container. Temporary invisibility disables actions without removing the panel. |
| Binding and item replacement/modification | Retain panel/Cancel and refresh choices with focus restoration, including repeated local opening updates. A change in choices container type replaces only that container. Native closure removes the root. |
| Logbook and its pages | Retain root/tabs; rebuild affected page content with focus restoration, including language updates. Collection/leaderboard filters remain mounted while their results change. |
| Trinkets | Retain panel, catalogue tree, favorites list and Close; refresh their rows and preserve stable item focus and expanded categories. |
| Run results, party details, emotes and explicit cards | Retain panels, trees and action controls during Set updates; refresh content and restore focus/expansion. Party member updates retain their outer row. Native party Clear starts repopulation rather than removing the root. |
| Sea Breach choices | Reconcile choice buttons in the existing dialog and restore focus; story/state changes refresh existing widgets. Native container closure removes it. |
| Events log | Reconcile event rows and restore focus in its mounted list; closing returns to the previously captured UI. |
| HUD menu, emotes, Cosmetics and Cosmetic Vault | Retain menu buttons, emote list, cosmetic categories/dropdowns and store catalogue tree/filters. Reconcile changed slot/GUID rows/options with scoped silent focus restoration; store focus updates one native visual preview without an accessible details root. Native closure/destruction removes roots. |
| Cinematics | Refresh the active cinematic reference in the existing skip panel; cinematic completion removes it. |

## Verification

`scripts/test-ui-refresh.ps1` compiles and runs managed checks against the installed widget
implementation without Unity, input, or speech. It covers root/container retention, stable-key and
positional restoration, nested tree focus, modal/sibling focus protection, and dialog button refresh
and reordering. Continuous modal refresh checks capture speech log output without initializing
a speech backend and verify opening/navigation readouts run once. It does not establish native
screen timing or audible output.

`scripts/probes/VerifyUpgradeDraft.cs` additionally includes isolated Unity fixtures for repeated draft
Set updates, replacement inventory refresh, temporary invisibility, stale callbacks and closing.
These fixtures require a live development session. The development log records what actually ran.
