using System;
using System.Collections.Generic;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using Button = InkboundAccess.UI.Widgets.Button;

namespace InkboundAccess.Screens
{
    /// <summary>Native redemption input, submission and error handling with shared dialog navigation.</summary>
    [HarmonyPatch]
    internal static class CodeRedeemScreen
    {
        private static CodeRedeemScreenVisual _visual;
        private static Dialog _root;
        private static EditBox _code;
        private static bool _pending, _visible;
        private static readonly Dictionary<Widget, (bool Hidden, bool Enabled)> States = new Dictionary<Widget, (bool, bool)>();
        private static bool Usable => _visual != null && _visual.IsVisible() && _visual.IsInteractable();

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[CodeRedeemScreen] {e}"); }
        }

        private static void Close()
        {
            if (Usable && !_pending) _pending = GameButtons.Click(_visual.xButton);
        }

        private static void Submit()
        {
            if (!Usable || _pending) return;
            // Let the native field apply its uppercase/filter/length rules before its submit handler.
            _visual.inputFieldContainer.Text = _code.Buffer;
            _visual.OnRedeemCodeChanged(_code.Buffer);
            _code.SetText(_visual.inputFieldContainer.Text);
            _pending = GameButtons.Click(_visual.redeemButton);
        }

        private static void Build(CodeRedeemScreenVisual visual)
        {
            Shutdown();
            if (UIManager.Instance == null) return;
            _visual = visual;
            _code = new EditBox("redeem:code")
            {
                Label = new Dynamic<string>(() => GameText.UI("UI_CodeRedeem_RedeemCode")),
                Multiline = false, AlwaysEdit = true, EnterToCommit = false,
            };
            _code.SetFocusSound(() => Guard(() =>
            {
                if (Usable) visual.inputFieldContainer.Button.PlayHoverAudio();
            }));
            var redeem = new Button("redeem:submit", () => Guard(Submit))
            {
                Label = new Dynamic<string>(() => GameText.Label(visual.redeemButton)),
            }.Mirror(visual.redeemButton);
            var close = new Button("redeem:close", () => Guard(Close))
            {
                Label = new Dynamic<string>(() => GameText.DialogOption("Close")),
            }.Mirror(visual.xButton);
            _root = Dialog.Make("redeem", new Dynamic<string>(() => GameText.UI("UI_CodeRedeem_RedeemCode")),
                new Widget[] { _code }, new[] { redeem, close });
            _root.Layer = 70;
            _root.Hidden = new Dynamic<bool>(() => !Usable);
            _root.OnCancel.Subscribe(e =>
            {
                if (e.When != EventWhen.Before) return;
                e.Prevent();
                Guard(Close);
            });
            UIManager.Instance.Add(_root);
        }

        internal static void Tick() => Guard(() =>
        {
            if (_root == null || _root.Destroyed) return;
            if (_visual == null) { Shutdown(); return; }
            if (!Usable) _pending = false;
            UIManager.Instance?.Batch(() =>
            {
                foreach (var widget in _root.Walk())
                {
                    var state = (widget.IsHidden(), widget.IsEnabled());
                    if (States.TryGetValue(widget, out var previous) && previous == state) continue;
                    States[widget] = state;
                    widget.Refresh();
                }
            });
        });

        internal static void Shutdown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _visual = null;
            _root = null;
            _code = null;
            _pending = _visible = false;
            States.Clear();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.CodeRedeemScreen), nameof(ShinyShoe.CodeRedeemScreen.OnRegisterVisual))]
        private static void Register(CodeRedeemScreenVisual visual) => Guard(() => Build(visual));

        [HarmonyPostfix, HarmonyPatch(typeof(CodeRedeemScreenVisual), nameof(CodeRedeemScreenVisual.SetVisible))]
        private static void Visibility(CodeRedeemScreenVisual __instance, bool visible) => Guard(() =>
        {
            if (__instance != _visual) return;
            if (visible && !_visible) { _code.SetText(""); _pending = false; }
            _visible = visible;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        {
            if (ReferenceEquals(__instance, _visual)) Shutdown();
        });
    }
}
