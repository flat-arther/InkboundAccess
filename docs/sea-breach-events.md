# Sea Breach events

## First-encounter tutorial

The first time the character enters an unlocked room containing a native Sea
Breach event interaction, a tutorial explains the story/choice concept, possible
costs and consequences, scanner approach, choice controls and Leave. It opens
when ordinary gameplay focus and native movement/modal locks permit, before the
event dialog is required. Choices remain optional; Continue completes the lesson.

`Screens/RoomTutorials.cs` matches the character's current navigation room to
the event interaction's native chunk ownership. Generated destinations, adjacent
rooms and scanner selection cannot trigger it. An unfinished introduction waits
for another Sea Breach room; it cannot appear during unrelated combat or block
other pending concepts. Completion and pending state use the existing per-profile
explanation store. See [Tutorials](tutorials.md).

Outside the event dialog, scanner and cursor readouts name choice objects from the current
native event choice states when their ordinary hover names are blank. Native instance matching
keeps repeated choice prefabs associated with the correct choice title. Unnamed narrator-only
characters use an accessibility label, "Sea Breach character"; see [World scanner](scanner.md).

## Implementation and investigation

Investigated and implemented on 2026-10-29. `src/Screens/SeaBreachScreen.cs` adapts
the native event screen through the shared widget system.

The investigation used decompiled screen/controller code, the reconstructed World
scene, background prefabs, an extracted illustration, and all 11 decoded event
definitions with their English localization. A hidden Steam session exercised isolated
native visual/widget and event fixtures. Layout below is reconstructed from assets;
no live event screenshot or real Sea Breach encounter was captured.

## Native layout and controls

`SeaBreachScreenVisual` is embedded in `Scenes/World.unity`. Its reference canvas is
1920 by 1080. A centered header sits at the top. The main area contains an icon and
a narrow story-text column on the left, a horizontal row of choice cards in the
middle, and a separate Leave button on the right. The scene has three choice slots;
the shipped definitions use two or three. Unused slots are hidden.

Each card contains a title, a decorative horizontal rule, and multiline consequence
text. Disabled choices remain visible under an unavailable overlay. There are no
sliders, text fields, checkboxes, tabs or scrolling controls in this screen's own
control model. Event-specific illustrated backgrounds load behind the UI and fade
in; the screen also starts an opening sound and ambient audio. The inspected
`SeaBreach_01.png` illustration depicts a seated craftswoman above a candlelit pile
of curiosities; the full live composition was not rendered.

| Control/content | Native source | Behavior |
| --- | --- | --- |
| Event title | `screenHeaderLabelLocEvent` | Localized event name |
| Story and question | `screenDescriptionLocEvent` / `screenDescription` | Localized narrative, potentially updated after a choice |
| Choice title | `GameUISeaBreachChoiceButton.TryGetLabel` | Localized action name |
| Choice consequences | `descriptionLabelLocEvent` | Costs, rewards, penalties and chance text |
| Availability | `EventChoiceState.IsAvailableInCurrentState`, native button state | Visible but disabled when unavailable |
| Leave | `leaveButton` | Requests the native close event |
| Result feedback | `ShowFeedback(interactableHandle, message)` | Floating localized message above the matching choice |

Native gamepad navigation is horizontal across choices and Leave. Default native
focus is the first available choice, falling back to Leave. Submit activates a
choice; EscapeScreen and BGeneric request Leave. Input is ignored while locked.

## Content and updates

The 11 shipped event titles are The Wandering Binder, A Lost Kwill, The Gilded Egg,
Blood and Gold, The Everburning Boiler, Light in the Darkness, Shrouded Miser,
Karmic Blessing, Opposites Attract, Glyph Shaper and Mirror of Glamours.

Examples demonstrate why full consequence text belongs in each choice readout:

- The Wandering Binder can cost health and impose a recurring health penalty in
  exchange for a Legendary Vestige; another option duplicates a Vestige.
- Glyph Shaper offers Glyph gains or spends Glyphs to select/copy Vestiges.
- A Lost Kwill offers temporary penalties lasting three Combats for rewards.
- Blood and Gold offers health- or Kwilling-funded attempts at a valuable reward.
  Its definition has a base chance of 20 and failure adjustment of 10. The visual
  supplies `totalChance` from base chance plus the player's current native modifier.
  Read the localized prepared text, rather than calculating or hard-coding odds.

The screen stays synchronized through native open/close, interaction-state changes,
player-record updates and Sea Breach feedback events. Availability is determined
by native interaction state and transition validation. The supplied choice-state
object contains a boolean availability flag, not a human-readable rejection reason.
Do not infer an affordability or other rejection explanation from the displayed cost.

Selecting a choice queues a controller callback that locks the screen, optionally
updates the narrative and buffers `WorldCommandSeaBreachEventTriggered`. Preserve
that path. A choice must not be assumed to close the screen. The controller supports
`UpdatedEventDescriptionKey`, although none of the 11 extracted definitions supplies
a nonempty replacement. Result feedback and changes to odds still need handling.

## Accessible dialog

The adapter uses one modal dialog above Game View with:

1. Native event title as the dialog label.
2. A focusable narrative row, initially focused so the player hears the situation
   before activating a choice.
3. All visible choice buttons as separate content rows, in native order. Each button's
   description is its native consequence tooltip, including current chance text.
4. An action row containing only Leave. Shared button-row transparency is preserved.

There is no result row. The shared Events log owns currency gains/losses, health
damage and supported rewards. The two shipped floating cost messages (`-5 HP` and
`-50 Kwillings`) duplicate those native outcomes and are not announced separately.

| Key | Action |
| --- | --- |
| Up/Down | Move through story, choice buttons and Leave |
| Tab/Shift+Tab | Shared dialog navigation through the same controls |
| Home/End, Page Up/Page Down | Shared list navigation |
| Enter/Space on a choice | Activate that choice through its native button |
| Enter/Space on Leave | Activate native Leave |
| Enter on story text | Activate the dialog's default action, Leave |
| Escape | Activate native Leave |

Only Leave is a dialog action/default. Choice buttons handle their own activation;
Enter on a choice never triggers Leave as well. Native locks and the adapter's
pending-submission guard block both choice and Leave activation while resolving.
Disabled choices stay focusable for reading their tooltip.

Each choice reads its native title, enabled/disabled state and full consequence
text, including costs and current chance. Preserve unavailable choices for review;
the shared focus model can focus disabled widgets while activation remains blocked.
Use `GameText.Label` and `GameText.Of` on native localization events, with the shared
icon/text formatter. Preserve native wording and line breaks. Any adapter-authored
labels must use `Loc.T` and the UI locale table.

Activation uses `GameButtons.Click` on the current native button. Before submitting,
revalidate the current screen/visual, visibility, interactability, `isLocked`, pending
submission and the choice's current entity handle and availability. Keep a pending
guard until the native callback/update cycle resolves; repeated input must not queue
multiple paid attempts. Leave must respect the same lock.

Keep widgets stable across refreshes and preserve focus by choice entity handle,
scoped to the event instance. Resolve the current native slot again before activation;
never rely on a captured button index alone. If an entry disappears, repair focus to
a remaining choice or Leave. An unavailable choice can retain focus for review.

Harmony postfixes on methods declared on `SeaBreachScreenVisual` (`Set`,
`UpdateDescription`, `SetContainerActive` and `SetLocked`) mark state dirty and
synchronize lifecycle. Registration captures the controller and localization service,
without retaining Components. Destruction targets the actual base declaration,
`BaseScreenVisual.OnDestroy`. Patch failures are contained and logged through `Plugin.Log`.

Synchronization runs on the game thread in `Core/Ticker.cs`, before deferred widget
announcements. The adapter does not retain pooled `Components`, events or lists.
Capture stable handles and copied strings; read current visual state when synchronizing.
Hidden/closing/destroyed screens must release the modal root, restoring the existing
focus stack and Game View underneath. Native reward screens must retain their own
focus when they open; event synchronization must not pull focus back over them.

Changed odds/consequences are read from the current native localization event, without
rebuilding existing choice widgets or moving focus unnecessarily. Native locking and
visibility changes synchronize with the dialog; event log announcements retain the
shared no-interruption policy. The dialog uses layer 50 so later reward screens can
take focus without being covered by subsequent content refreshes.

## Verification and remaining encounter checks

- Direct build/install passed with zero warnings/errors.
- All 68 standalone Events aggregation checks passed.
- Hidden Steam fixtures passed 18 Sea Breach checks for content/action hierarchy,
  initial focus, tooltips, navigation, unavailable choices, repeated activation,
  lock/Leave behavior, changed odds, third-choice insertion, reward layering,
  close/reopen, disappearing choices and destruction.
- All 35 Events capture/UI checks passed, including real-versus-predicted currency,
  both currency types, 64-bit amounts, zero/enemy/premium exclusions, popup duplicate
  avoidance and event self-damage outside combat.
- Fixture speech was intercepted; no world commands or desktop input were sent.
  The game remained hidden (`windowFocused=true`). Bridge logs contained only the
  existing FMOD listener warning. The test process was stopped and development
  startup markers disabled afterward.

The following remain encounter checks; the fixtures do not establish actual paid
event/reward sequencing, audible pacing or the rendered composition:

- Check opening, narrative-first focus, every choice and Leave, disabled-choice
  review, and Escape using the native close path.
- Check two- and three-choice layouts, hidden unused slots, localization/icon
  formatting and prepared chance substitution.
- Exercise a repeatable Blood and Gold attempt: one activation, one native result,
  changed odds read correctly, resources charged once and no duplicate submission.
- Exercise a choice that opens a reward/selection screen and verify focus restoration.
- Check state refresh, unavailable/disappearing choices, locking/unlocking, closing,
  reopening and scene teardown without stale handles or retained pooled state.
- Build/install directly with `scripts/deploy.ps1` while the game is closed. Live
  testing must use Steam and the opt-in hidden bridge after a user handoff; inspect
  logs and background window visibility/focus. Audible pacing and visual composition
  remain live checks.

## Source entry points

- `decompiled/Assembly-CSharp/ShinyShoe/SeaBreachScreen.cs`
- `decompiled/Assembly-CSharp/ShinyShoe/SeaBreachScreenVisual.cs`
- `decompiled/Assembly-CSharp/ShinyShoe/GameUISeaBreachChoiceButton.cs`
- `decompiled/Assembly-CSharp/ShinyShoe/Ares/SeaBreachHelper.cs`
- `decompiled/Assembly-CSharp/ShinyShoe/Ares/SharedSOs/SeaBreachEventData.cs`
- `decompiled/Assembly-CSharp/ShinyShoe/Ares/SharedSOs/SeaBreachEventChoiceState.cs`
- `decompiled/assets/definitions/SeaBreachEventData/`
- `decompiled/assets/unity/ExportedProject/Assets/Scenes/World.unity`
- `decompiled/assets/unity/ExportedProject/Assets/Prefabs/UI/SeaBreach/SeaBreachBackgrounds/`
- `decompiled/assets/unity/ExportedProject/Assets/Data/Localization/Tables/ScriptableObjects/SoMiscStringTable_en-US.asset`
