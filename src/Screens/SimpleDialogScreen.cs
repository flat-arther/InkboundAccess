using System;
using System.Collections.Generic;
using HarmonyLib;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using Button = InkboundAccess.UI.Widgets.Button;

namespace InkboundAccess.Screens
{
    /// <summary>
    /// The game's shared message dialog (<see cref="SimpleDialogScreenVisual"/>), used by GeneralDialog,
    /// ErrorDialog and GeneralDialogAboveLoading: a text, an optional timer, and up to three buttons that close
    /// it. Content rows come first, then the buttons; Escape fires whichever button the dialog maps Escape to.
    /// </summary>
    [HarmonyPatch]
    public static class SimpleDialogScreen
    {
        public const float Layer = 100;

        private static readonly Dictionary<SimpleDialogScreenVisual, Dialog> Open = new Dictionary<SimpleDialogScreenVisual, Dialog>();
        private static readonly Dictionary<SimpleDialogScreenVisual, bool> Visible = new Dictionary<SimpleDialogScreenVisual, bool>();
        private static int _nextId;

        private static void Show(SimpleDialogScreenVisual visual)
        {
            var manager = UIManager.Instance;
            if (manager == null) return;
            if (Open.TryGetValue(visual, out var existing))
            {
                var focus = manager.CaptureFocus(existing);
                manager.Batch(() =>
                {
                    var native = new[] { visual.button1, visual.button2, visual.button3 };
                    int index = (int)visual.escapeHotkeyAction;
                    existing.SetDefaultActionWidget(index >= 0 && index < native.Length && native[index].gameObject.activeSelf
                        ? existing.Find(w => w.Id == existing.Id + ":button:" + index)
                        : existing.GetActionButtons().Find(w => !w.IsHidden()));
                    foreach (var widget in existing.Walk()) widget.Refresh();
                    if (focus != null) manager.RestoreFocus(existing, focus, announce: false);
                });
                return;
            }

            int id = ++_nextId;
            var buttons = new List<Button>();
            var game = new[] { visual.button1, visual.button2, visual.button3 };
            var escape = (int)visual.escapeHotkeyAction;
            int defaultButton = -1;
            for (int i = 0; i < game.Length; i++)
            {
                var gameButton = game[i];
                int index = i;
                var button = new Button($"dialog:{id}:button:{index}", () => Click(visual, gameButton))
                {
                    Label = new Dynamic<string>(() => GameText.Label(gameButton)),
                }.Mirror(gameButton);
                if (index == escape && gameButton.gameObject.activeSelf) defaultButton = buttons.Count;
                buttons.Add(button);
            }
            if (defaultButton < 0) defaultButton = buttons.FindIndex(w => !w.IsLocallyHidden());

            var content = new List<Widget>
            {
                new StaticText($"dialog:{id}:text") { Label = new Dynamic<string>(() => GameText.Of(visual.titleLocStringEvent)) },
                new StaticText($"dialog:{id}:timer")
                {
                    Label = new Dynamic<string>(() => GameText.Of(visual.timerLocStringEvent)),
                    Hidden = new Dynamic<bool>(() => visual == null || !visual.timerLocStringEvent.gameObject.activeSelf),
                },
            };
            // Enter fires the button the game focuses first: the Escape button, so a destructive button 1
            // (Abandon, Delete) never becomes the default.
            var dialog = Dialog.Make($"dialog:{id}", "", content, buttons, buttons.Count > 0 ? Math.Max(0, defaultButton) : (int?)null);
            dialog.Layer = Layer;
            dialog.Hidden = new Dynamic<bool>(() => !Usable(visual));
            dialog.OnCancel.Subscribe(e =>
            {
                if (e.When != EventWhen.Before) return;
                e.Prevent();
                Escape(visual, (int)visual.escapeHotkeyAction);
            });
            Open[visual] = dialog;
            Visible[visual] = Usable(visual);
            manager.Add(dialog);
        }

        /// <summary>Shown and taking input; the game ignores a screen another blocking screen covers.</summary>
        private static bool Usable(SimpleDialogScreenVisual visual) => visual != null && visual.IsVisible() && visual.IsInteractable();

        private static bool CanAct(SimpleDialogScreenVisual visual) =>
            visual != null && !visual.isClosing && Open.ContainsKey(visual);

        private static void Click(SimpleDialogScreenVisual visual, GameUIButton button)
        {
            if (CanAct(visual)) GameButtons.Click(button);
        }

        /// <summary>
        /// Escape presses the button the dialog maps it to. The game's Escape fires that mapping even when the
        /// button can't be pressed, so fall back to that: the outro plays, then the callback runs.
        /// </summary>
        private static void Escape(SimpleDialogScreenVisual visual, int index)
        {
            if (!CanAct(visual)) return;
            var button = index == 0 ? visual.button1 : index == 1 ? visual.button2 : visual.button3;
            if (GameButtons.Click(button)) return;
            var callback = index == 0 ? visual.button1Callback : index == 1 ? visual.button2Callback : visual.button3Callback;
            visual.PreFireCloseCallback(callback);
        }

        private static void Close(SimpleDialogScreenVisual visual)
        {
            if (!Open.TryGetValue(visual, out var dialog)) return;
            Open.Remove(visual);
            Visible.Remove(visual);
            if (!dialog.Destroyed) dialog.RemoveFromParent(destroy: true);
        }

        private static void Guard(string name, Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[SimpleDialogScreen] {name}: {e}"); }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(SimpleDialogScreenVisual), nameof(SimpleDialogScreenVisual.Set))]
        private static void SetPostfix(SimpleDialogScreenVisual __instance) => Guard("Set", () => Show(__instance));

        // Closing starts the outro; the dialog takes no more input from here on.
        [HarmonyPostfix]
        [HarmonyPatch(typeof(SimpleDialogScreenVisual), nameof(SimpleDialogScreenVisual.PreFireCloseCallback))]
        private static void ClosePostfix(SimpleDialogScreenVisual __instance) => Guard("Close", () => Close(__instance));

        [HarmonyPostfix]
        [HarmonyPatch(typeof(SimpleDialogScreenVisual), nameof(SimpleDialogScreenVisual.ClearInternal))]
        private static void ClearPostfix(SimpleDialogScreenVisual __instance) => Guard("Clear", () => Close(__instance));

        [HarmonyPostfix]
        [HarmonyPatch(typeof(SimpleDialogScreenVisual), nameof(SimpleDialogScreenVisual.OnDestroyInternal))]
        private static void DestroyPostfix(SimpleDialogScreenVisual __instance) => Guard("Destroy", () => Close(__instance));

        /// <summary>The visual is created hidden and shown when the screen opens, and can be blocked by another screen; refresh focus when that flips.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(typeof(SimpleDialogScreenVisual), "Update")]
        private static void UpdatePostfix(SimpleDialogScreenVisual __instance) => Guard("Update", () =>
        {
            if (!Open.TryGetValue(__instance, out var dialog)) return;
            bool visible = Usable(__instance);
            if (Visible[__instance] == visible) return;
            Visible[__instance] = visible;
            dialog.Refresh();
        });
    }
}
