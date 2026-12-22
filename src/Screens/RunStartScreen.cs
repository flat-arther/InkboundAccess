using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using Button = InkboundAccess.UI.Widgets.Button;
using Data = ShinyShoe.Ares.SharedSOs;
using Key = UnityEngine.InputSystem.Key;

namespace InkboundAccess.Screens
{
    /// <summary>The native run introduction, with text rows and its single Close action.</summary>
    [HarmonyPatch]
    internal static class RunStartScreen
    {
        private static RunStartScreenVisual _visual;
        private static Dialog _root;
        private static bool _completed, _closing;
        private static Action _nativeCompletion, _nativeClose, _completionWrapper, _closeWrapper;

        private static bool Usable => _visual != null && !_closing && _visual.IsVisible() && _visual.IsInteractable();

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[RunStartScreen] {e}"); }
        }

        private static void Close()
        {
            if (Usable) GameButtons.Click(_visual.closeButton);
        }

        private static void Show(RunStartScreenVisual visual, IReadOnlyList<Data.HelperData> helpers)
        {
            if (visual != _visual || !visual.IsVisible() || UIManager.Instance == null || _root != null) return;
            GameText.Localization = WorldModel.Application.GetLocalizationRo();
            // Only the input-layer notification depends on intro completion. Complete it once when
            // data is ready; leave the independent fade running until closure or destruction.
            visual.OnIntroAnimationCompleted?.Invoke();
            var rows = new List<Widget>
            {
                new StaticText("run-start:rank")
                {
                    Label = new Dynamic<string>(() => GameText.Of(visual.runRankUI.rankLocEvent)),
                },
            };
            for (int i = 0; i < visual.effectDisplays.Count; i++)
            {
                var effect = visual.effectDisplays[i];
                var helper = i < helpers.Count ? helpers[i] : null;
                rows.Add(new StaticText("run-start:effect:" + i)
                {
                    Label = new Dynamic<string>(() => Message.Join("\n", Message.Raw(GameText.Key(helper?.NameKey)),
                        Message.Raw(GameText.Of(effect.descriptionLocalizeStringEvent))).Resolve()),
                    Hidden = new Dynamic<bool>(() => effect == null || !effect.gameObject.activeSelf),
                });
            }
            var close = new Button("run-start:close", () => Guard(Close))
            {
                Label = new Dynamic<string>(() => { var label = GameText.Label(visual.closeButton); return label.Length > 0 ? label : GameText.DialogOption("Close"); }),
            }.Mirror(visual.closeButton);
            _root = Dialog.Make("run-start", new Dynamic<string>(() => { string title = GameText.Of(visual.titleLocEvent);
                return title.Length > 0 ? title : Loc.T("run_start.title"); }), rows, new[] { close });
            _root.SetActionShortcuts(Key.X);
            _root.Layer = 70;
            _root.Hidden = new Dynamic<bool>(() => !Usable);
            _root.OnCancel.Subscribe(e =>
            {
                if (e.When != EventWhen.Before) return;
                e.Prevent();
                Guard(Close);
            });
            ScreenLifecycle.Track(visual, _root);
            UIManager.Instance.Add(_root);
        }


        internal static void Shutdown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            if (_visual != null)
            {
                if (_visual.OnIntroAnimationCompleted == _completionWrapper) _visual.OnIntroAnimationCompleted = _nativeCompletion;
                if (_visual.OnCloseSelected == _closeWrapper) _visual.OnCloseSelected = _nativeClose;
            }
            _nativeCompletion = _nativeClose = _completionWrapper = _closeWrapper = null;
            _root = null;
            _visual = null;
            _completed = _closing = false;

        }

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.RunStartScreen), nameof(ShinyShoe.RunStartScreen.OnRegisterVisual))]
        internal static void Register(RunStartScreenVisual visual) => Guard(() =>
        {
            Shutdown();
            _visual = visual;
            var completed = _nativeCompletion = visual.OnIntroAnimationCompleted;
            visual.OnIntroAnimationCompleted = _completionWrapper = () => Guard(() =>
            {
                if (visual != _visual || _completed || _closing) return;
                _completed = true;
                completed?.Invoke();
            });
            var close = _nativeClose = visual.OnCloseSelected;
            visual.OnCloseSelected = _closeWrapper = () => Guard(() =>
            {
                if (visual != _visual || _closing) return;
                visual.KillAnimation();
                _closing = true;
                _root?.Refresh();
                close?.Invoke();
            });
        });

        [HarmonyPostfix, HarmonyPatch(typeof(RunStartScreenVisual), nameof(RunStartScreenVisual.SetRankedRun))]
        private static void Ranked(RunStartScreenVisual __instance, Data.DifficultyTierData difficultyTierData,
            Data.ChallengeRunData optionalChallengeRunData) => Guard(() => Show(__instance,
                optionalChallengeRunData?.HelperDatas ?? difficultyTierData.HelperDatas));

        [HarmonyPostfix, HarmonyPatch(typeof(RunStartScreenVisual), nameof(RunStartScreenVisual.SetDailyChallenge))]
        private static void Daily(RunStartScreenVisual __instance, ActiveDailyChallengeWrapper dailyChallengeWrapper) =>
            Guard(() => Show(__instance, dailyChallengeWrapper.StageMutators.Select(modifier => modifier.HelperData).ToArray()));

        [HarmonyPostfix, HarmonyPatch(typeof(RunStartScreenVisual), nameof(RunStartScreenVisual.OnDestroyInternal))]
        private static void Destroy(RunStartScreenVisual __instance) => Guard(() =>
        {
            if (ReferenceEquals(__instance, _visual)) Shutdown();
        });
    }
}
