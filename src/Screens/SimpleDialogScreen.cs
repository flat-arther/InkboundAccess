using System;
using System.Collections.Generic;
using HarmonyLib;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using Button = InkboundAccess.UI.Widgets.Button;
using Key = UnityEngine.InputSystem.Key;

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
        private static int _nextId;

        private static Key Shortcut(DialogOptionType option)
        {
            switch (option)
            {
                case DialogOptionType.Accept:
                case DialogOptionType.Abandon: return Key.A;
                case DialogOptionType.Cancel: return Key.X;
                case DialogOptionType.Yes: return Key.Y;
                case DialogOptionType.No: return Key.N;
                case DialogOptionType.Submit: return Key.S;
                default: return Key.None;
            }
        }

        private static void BindActions(Dialog dialog, SimpleDialogScreenVisual.OpenParams options)
        {
            dialog.SetActionShortcuts(Shortcut(options.button1Option), Shortcut(options.button2Option),
                Shortcut(options.button3Option));
        }

        private static void Show(SimpleDialogScreenVisual visual, SimpleDialogScreenVisual.OpenParams options)
        {
            var manager = UIManager.Instance;
            if (manager == null) return;
            if (Open.TryGetValue(visual, out var existing))
            {
                manager.Batch(() =>
                {
                    var native = new[] { visual.button1, visual.button2, visual.button3 };
                    int index = Array.FindIndex(native, button => button != null && button.gameObject.activeSelf);
                    existing.SetDefaultActionWidget(index < 0 ? null : existing.Find(w => w.Id == existing.Id + ":button:" + index));
                    BindActions(existing, options);
                    existing.Refresh();
                });
                return;
            }

            int id = ++_nextId;
            var buttons = new List<Button>();
            var game = new[] { visual.button1, visual.button2, visual.button3 };
            for (int i = 0; i < game.Length; i++)
            {
                var gameButton = game[i];
                int index = i;
                var button = new Button($"dialog:{id}:button:{index}", () => Click(visual, gameButton))
                {
                    Label = new Dynamic<string>(() => GameText.Label(gameButton)),
                }.Mirror(gameButton);
                buttons.Add(button);
            }
            int defaultButton = Array.FindIndex(game, button => button != null && button.gameObject.activeSelf);

            var content = new List<Widget>
            {
                new StaticText($"dialog:{id}:text") { Label = new Dynamic<string>(() => GameText.Of(visual.titleLocStringEvent)) },
                new StaticText($"dialog:{id}:timer")
                {
                    Label = new Dynamic<string>(() => GameText.Of(visual.timerLocStringEvent)),
                    Hidden = new Dynamic<bool>(() => visual == null || !visual.timerLocStringEvent.gameObject.activeSelf),
                },
            };
            // The first visible action is the affirmative/default action. Escape has its own mapping.
            var dialog = Dialog.Make($"dialog:{id}", "", content, buttons, buttons.Count > 0 ? Math.Max(0, defaultButton) : (int?)null);
            BindActions(dialog, options);
            dialog.Layer = Layer;
            dialog.Hidden = new Dynamic<bool>(() => !Usable(visual));
            dialog.OnCancel.Subscribe(e =>
            {
                if (e.When != EventWhen.Before) return;
                e.Prevent();
                Escape(visual, (int)visual.escapeHotkeyAction);
            });
            Open[visual] = dialog;

            ScreenLifecycle.Track(visual, dialog);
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

            if (!dialog.Destroyed) dialog.RemoveFromParent(destroy: true);
        }

        private static void Guard(string name, Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[SimpleDialogScreen] {name}: {e}"); }
        }


        [HarmonyPostfix]
        [HarmonyPatch(typeof(SimpleDialogScreenVisual), nameof(SimpleDialogScreenVisual.Set))]
        private static void SetPostfix(SimpleDialogScreenVisual __instance, IScreenOpenParams screenParams)
        {
            if (screenParams is SimpleDialogScreenVisual.OpenParams options)
                Guard("Set", () => Show(__instance, options));
        }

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

    }
}
