# Notifications

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

Passive native banners are collected in the existing Events log when their intro starts.
Stage-name banners also announce their native localized label when `StageNameScreenVisual.Set`
starts the presentation. They use the Progression/You filters and automatic Events speech setting.
The game retains its loading and resumed-run suppression; the mod does not replay hidden banners.
The game remains responsible for eligibility, quest progress thresholds, completion suppression,
queued duplicate merging, and waiting for blocking screens or loading transitions. The two
banner lanes retain their own queues. Each presentation produces one copied text entry;
later presentations with the same text remain separate history entries.

The Events log adds two filters, both enabled by default:

- **Quests:** quest progress toasts, objective completion, quest completion, and new-quest banners.
- **Progression:** level-ups, victories with XP, and binding, aspect, vestige or equipment unlocks.

These filters persist and apply to the panel, Events review buffer and automatic speech.
Passive notifications belong to You for participant filtering. Text follows native localized
labels, with localized headings for titles supplied visually by video clips. Progress counts
and separate label parts use newlines. Existing combat text collection is unchanged.
Quest progress toasts (with or without counts) start with the explicitly requested Quest progress:
context line, followed by native text and counts on separate lines.
Level-up, victory, objective-complete and quest-complete headings use their native localized captions.

`Screens/NotificationScreens.cs` wraps the native banner enumerators without changing their
yields. It copies the dequeued type before the game normalizes unlock types for shared
animations, and observes the intro after native text has been populated. A presentation
flushes pending Events entries before and after its own entry to preserve ordering.
No pooled notification data survives an enumerator step.

Hotload recreates idle native banner/reward coroutine streams under the new module's patches.
Otherwise those scene-long enumerators retain the previous module's observer while video hooks
belong to the replacement module, silently losing both announcements and Events entries.
Reload waits until dequeued notifications and native presentations finish, including banners
waiting for screen blockers, so restarting the streams cannot discard a pending reward.
Stopped streams remain stopped and native queues remain intact.

## Reward popups

Alt+C presses Confirm on a reward popup that requires acknowledgement.

Reward popups use `UnlockNotificationScreenVisual`. Timed rewards create one Events entry
under **Progression** when their intro starts, with the native unlock heading followed by the item
name (for example, "Vestige unlocked: name"). Unlock banners use the same format.
Vestige and cosmetic entries also snapshot the item's usual description into the Events row's
description, including shared keyword/artwork text. This detail is available in the Events UI;
automatic announcements and the Events review buffer retain the short heading/name text.
They follow the Events filters and automatic speech settings, create no
accessible dialog and do not move accessible focus. The game retains its timer and queue behavior.

Rewards that require confirmation and have no automatic timeout remain accessible dialogs:
the native unlock heading as the dialog title, an item-name text row, then a shared dialog button
row with the native confirmation button. The item row carries the normal vestige tooltip/review
buffers or native cosmetic/bundle description and shared artwork description.
Native visibility and interaction blocking remain authoritative. The adapter follows each
queued confirmation reward, closes at the native outro, and cleans up on stopped coroutines,
destruction and shutdown. The shared UI manager restores underlying focus. Confirmation rewards
are not also added to Events.

| Control | Action |
| --- | --- |
| Up/Down | Navigate dialog content and actions |
| Left/Right in the action row | Navigate available actions |
| Enter | Activate the native confirmation button |
| Ctrl+Enter on a vestige row | Use the native item ping action when available (`PingEquipment`) |
| Escape | Cannot skip a reward requiring confirmation |

These controls apply only to confirmation dialogs. Timed rewards have no mod dialog controls.
Mandatory confirmation mirrors and submits the native button; it never forces the notification's
skip flags. Shared widget defaults and input speech policy apply.

The native reveal's field names describe its visual layout: `titleLocEvent` contains the item
name and `descriptionLocEvent` contains the unlock heading. The adapter maps these to their
accessible roles explicitly. It copies the reward's data references and owner identity before
advancing the native enumerator, retaining no pooled notification info. Queued rewards update
the existing item row and its description renderer in place.

## Verification

`script/test-events.ps1` checks notification text, category, ordering and independent history IDs
alongside existing combat aggregation. `script/test-notifications.ps1` validates declared native
Harmony targets, injected parameter types, localized keys and installed artifact identity.
These offline checks do not establish runtime animation timing or focus behavior.
While the game is running, `script/test-notifications.ps1 -SourceOnly` checks source patch
targets, required native fields and localization without building or checking installation.
