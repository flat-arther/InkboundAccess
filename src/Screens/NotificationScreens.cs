using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using InkboundAccess.Events;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using Button = InkboundAccess.UI.Widgets.Button;

namespace InkboundAccess.Screens
{
    /// <summary>Observe native presentation, after suppression, merging and screen blockers.</summary>
    [HarmonyPatch]
    internal static class NotificationScreens
    {
        private sealed class Presentation
        {
            internal NotificationScreenVisual Banner;
            internal UnlockNotificationScreenVisual Reward;
            internal bool Top, Intro, Finished;
            internal NotificationType Type;
            internal string Equipment;
        }

        // A season-reward vestige is shown by both the unlock reveal and the unlock banner; other
        // vestige sources only by the banner. Announce whichever arrives first, once per vestige.
        private const float DuplicateWindow = 10f;
        private static readonly Dictionary<string, float> AnnouncedEquipment = new Dictionary<string, float>();
        private static bool FirstAnnouncement(string equipment)
        {
            if (string.IsNullOrEmpty(equipment)) return true;
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (AnnouncedEquipment.TryGetValue(equipment, out var at) && now - at < DuplicateWindow) return false;
            AnnouncedEquipment[equipment] = now;
            return true;
        }

        private sealed class RewardState
        {
            internal Dialog Root;
            internal bool Active, Dirty;
        }

        // Set only during a native enumerator step, never across its yields.
        private static Presentation _advancing;
        private static readonly Dictionary<UnlockNotificationScreenVisual, RewardState> Rewards =
            new Dictionary<UnlockNotificationScreenVisual, RewardState>();
        private static int _nextId;

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError("[notifications] " + e); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(NotificationScreenVisual), "LoopingNotificationCoroutine")]
        private static void BannerCoroutine(NotificationScreenVisual __instance, bool isTopNotif, ref IEnumerator __result)
            => __result = Observe(__result, new Presentation { Banner = __instance, Top = isTopNotif });

        [HarmonyPostfix, HarmonyPatch(typeof(UnlockNotificationScreenVisual), "LoopingNotificationCoroutine")]
        private static void RewardCoroutine(UnlockNotificationScreenVisual __instance, ref IEnumerator __result)
            => __result = Observe(__result, new Presentation { Reward = __instance });

        private static IEnumerator Observe(IEnumerator native, Presentation presentation)
        {
            try
            {
                while (true)
                {
                    // Copy the head's original type before native code dequeues and later normalizes
                    // it to its animation type. Never retain a pooled NotificationInfo across yields.
                    var queue = presentation.Banner == null ? null : presentation.Top
                        ? presentation.Banner.notifInfosTop : presentation.Banner.notifInfosBottom;
                    int count = queue?.Count ?? 0;
                    var nextType = count > 0 ? queue[0].NotificationType : NotificationType.NONE;
                    string nextEquipment = count > 0 ? queue[0].EquipmentData?.Guid : null;
                    var rewardQueue = presentation.Reward?.notifQueue;
                    int rewardCount = rewardQueue?.Count ?? 0;
                    string nextRewardEquipment = rewardCount > 0 && rewardQueue[0].NotificationType == UnlockNotificationType.EquipmentData
                        ? rewardQueue[0].EquipmentData?.Guid : null;
                    presentation.Intro = presentation.Finished = false;
                    var previous = _advancing;
                    bool more;
                    try
                    {
                        _advancing = presentation;
                        more = native.MoveNext();
                    }
                    finally { _advancing = previous; }
                    if (queue != null && queue.Count < count) { presentation.Type = nextType; presentation.Equipment = nextEquipment; }
                    if (rewardQueue != null && rewardQueue.Count < rewardCount) presentation.Equipment = nextRewardEquipment;
                    Guard(() =>
                    {
                        if (presentation.Banner != null && presentation.Intro) Record(presentation);
                        if (presentation.Reward != null)
                        {
                            if (presentation.Intro)
                            {
                                var visual = presentation.Reward;
                                // Native text and skip policy are populated before this step yields.
                                if (visual.canSkipCurrentNotification)
                                {
                                    if (FirstAnnouncement(presentation.Equipment)) GameEventLog.Notification(Message.Join("\n",
                                        Message.Raw(GameText.Of(visual.titleLocEvent)),
                                        Message.Raw(GameText.Of(visual.descriptionLocEvent))).Resolve(), LogCategory.Progression);
                                }
                                else
                                {
                                    if (!Rewards.TryGetValue(visual, out var state))
                                        Rewards[visual] = state = new RewardState();
                                    state.Active = state.Dirty = true; ScreenLifecycle.Schedule(Tick);
                                }
                            }
                            if (presentation.Finished) Close(presentation.Reward);
                        }
                    });
                    if (!more) yield break;
                    yield return native.Current;
                }
            }
            finally { (native as IDisposable)?.Dispose(); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(VideoPlayerHelper), nameof(VideoPlayerHelper.PlayVideo))]
        private static void VideoStarted(VideoPlayerHelper __instance, string animName)
        {
            Guard(() =>
            {
                var current = _advancing;
                if (current == null || string.IsNullOrEmpty(animName)) return;
                var helper = current.Banner != null ? (current.Top ? current.Banner.videoPlayerHelperTop
                    : current.Banner.videoPlayerHelperBottom) : current.Reward.videoPlayerHelper;
                if (__instance != helper) return;
                if (animName.EndsWith("_Intro", StringComparison.Ordinal))
                {
                    current.Intro = true; current.Finished = false;
                }
                else if (animName.EndsWith("_Outro", StringComparison.Ordinal))
                {
                    current.Intro = false; current.Finished = true;
                }
            });
        }

        [HarmonyPostfix, HarmonyPatch(typeof(VideoPlayerHelper), nameof(VideoPlayerHelper.StopAndClearVideo))]
        private static void VideoStopped(VideoPlayerHelper __instance)
        {
            Guard(() =>
            {
                if (_advancing?.Reward != null && __instance == _advancing.Reward.videoPlayerHelper)
                {
                    _advancing.Intro = false; _advancing.Finished = true;
                }
            });
        }

        private static void Record(Presentation presentation)
        {
            var visual = presentation.Banner;
            string title, primary = "", secondary = "";
            var category = LogCategory.Progression;
            switch (presentation.Type)
            {
                case NotificationType.LevelUp:
                    category = LogCategory.Progression; title = GameText.UI("UI_NotificationScreen_LevelUp"); break;
                case NotificationType.Victory:
                    category = LogCategory.Progression; title = GameText.UI("UI_NotificationScreen_Victory");
                    primary = GameText.Of(visual.xpLabelLocEvent); break;
                case NotificationType.ObjectiveComplete:
                    title = GameText.UI("UI_NotificationScreen_ObjectiveComplete");
                    primary = GameText.Of(visual.toastPrimaryLabel); secondary = GameText.Of(visual.toastSecondaryLabel); break;
                case NotificationType.QuestComplete:
                    title = GameText.UI("UI_NotificationScreen_QuestComplete"); primary = GameText.Of(visual.toastPrimaryLabel); break;
                case NotificationType.Toast:
                case NotificationType.NewQuests:
                    title = GameText.Of(visual.toastPrimaryLabel); break;
                case NotificationType.ToastCount:
                    title = GameText.Of(visual.toastPrimaryLabel); primary = GameText.Of(visual.toastSecondaryLabel); break;
                case NotificationType.AbilityUnlocked:
                case NotificationType.CharacterClassUnlocked:
                case NotificationType.VestigeUnlocked:
                case NotificationType.EquipmentUnlocked:
                    // Only equipment unlocks carry an item; bindings and aspects always pass.
                    if (!FirstAnnouncement(presentation.Equipment)) return;
                    category = LogCategory.Progression; title = GameText.Of(visual.unlockTypeLabel);
                    primary = GameText.Of(visual.unlockItemNameLabel); break;
                default: return;
            }
            string text = Message.Join("\n", Message.Raw(title), Message.Raw(primary), Message.Raw(secondary)).Resolve();
            if (presentation.Type == NotificationType.Toast || presentation.Type == NotificationType.ToastCount)
                text = Loc.T("notification.quest_progress", new { text });
            GameEventLog.Notification(text, category);
        }

        private static bool Usable(UnlockNotificationScreenVisual visual, RewardState state) => visual != null
            && state.Active && !visual.canSkipCurrentNotification
            && visual.IsBlockingImageActive() && visual.IsVisible() && visual.IsInteractable();

        private static void Build(UnlockNotificationScreenVisual visual, RewardState state)
        {
            if (state.Root != null)
            {
                state.Root.Refresh();
                return;
            }
            string id = "reward:" + ++_nextId;
            var confirm = new Button(id + ":confirm", () => Guard(() =>
            {
                if (Usable(visual, state) && !visual.canSkipCurrentNotification) GameButtons.Click(visual.confirmButton);
            })) { Label = new Dynamic<string>(() => GameText.Label(visual.confirmButton)) }.Mirror(visual.confirmButton);
            state.Root = Dialog.Make(id, new Dynamic<string>(() => GameText.Of(visual.titleLocEvent)),
                new Widget[] { new StaticText(id + ":description")
                    { Label = new Dynamic<string>(() => GameText.Of(visual.descriptionLocEvent)) } },
                new[] { confirm }, 0);
            state.Root.Layer = SimpleDialogScreen.Layer;
            state.Root.Hidden = new Dynamic<bool>(() => !Usable(visual, state));
            state.Root.OnCancel.Subscribe(e =>
            {
                if (e.When != EventWhen.Before) return;
                e.Prevent();
            });
            ScreenLifecycle.Track(visual, state.Root);
            UIManager.Instance.Add(state.Root);
        }

        internal static void Tick()
        {
            foreach (var pair in new List<KeyValuePair<UnlockNotificationScreenVisual, RewardState>>(Rewards))
            {
                var visual = pair.Key; var state = pair.Value;
                if (visual == null) { Close(visual); continue; }
                if (state.Dirty)
                {
                    state.Dirty = false;
                    UIManager.Instance.Batch(() => Build(visual, state));
                }

            }
        }

        private static void Close(UnlockNotificationScreenVisual visual)
        {
            if (!Rewards.TryGetValue(visual, out var state)) return;
            Rewards.Remove(visual);
            if (state.Root != null && !state.Root.Destroyed) state.Root.RemoveFromParent(destroy: true);
        }

        // A timed reveal (skippable, no confirm) stays visual only: it neither blocks the screens
        // beneath it nor consumes click/confirm/back to skip itself. It still plays out on its own
        // timer and is announced above. The confirm-gated reveal keeps native blocking.
        private static bool Timed(UnlockNotificationScreenVisual visual) =>
            visual != null && visual.canSkipCurrentNotification && visual.IsBlockingImageActive();

        [HarmonyPostfix, HarmonyPatch(typeof(UnlockNotificationScreen), nameof(UnlockNotificationScreen.DoesBlockInteractions))]
        private static void TimedRevealDoesNotBlock(UnlockNotificationScreen __instance, ref bool __result)
        {
            if (!__result) return;
            try { if (Timed(__instance.GetVisualSpecific())) __result = false; }
            catch (Exception e) { Plugin.Log.LogError("[notifications] " + e); }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UnlockNotificationScreenVisual), nameof(UnlockNotificationScreenVisual.ApplyScreenInput))]
        private static bool TimedRevealIgnoresInput(UnlockNotificationScreenVisual __instance, ref bool __result)
        {
            try
            {
                if (!Timed(__instance)) return true;
                __result = false;
                return false;
            }
            catch (Exception e) { Plugin.Log.LogError("[notifications] " + e); return true; }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UnlockNotificationScreenVisual), nameof(UnlockNotificationScreenVisual.StopNotificationCoroutines))]
        private static void Stopped(UnlockNotificationScreenVisual __instance) => Guard(() => Close(__instance));

        [HarmonyPostfix, HarmonyPatch(typeof(UnlockNotificationScreenVisual), "OnDestroy")]
        private static void Destroyed(UnlockNotificationScreenVisual __instance) => Guard(() => Close(__instance));

        internal static void Shutdown()
        {
            foreach (var visual in new List<UnlockNotificationScreenVisual>(Rewards.Keys)) Close(visual);
        }
    }
}
