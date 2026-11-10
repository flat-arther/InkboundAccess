using System;
using System.Collections.Generic;
using HarmonyLib;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using Button = InkboundAccess.UI.Widgets.Button;

namespace InkboundAccess.Screens
{
    /// <summary>Modal tutorial popups. Action prompts without an OK button remain in the game view.</summary>
    [HarmonyPatch]
    public static class TutorialScreen
    {
        private static readonly Dictionary<TutorialScreenVisual, Dialog> Open = new Dictionary<TutorialScreenVisual, Dialog>();
        private static readonly Dictionary<TutorialScreenVisual, bool> Visible = new Dictionary<TutorialScreenVisual, bool>();
        private static int _nextId;

        private static void Show(TutorialScreenVisual visual)
        {
            var manager = UIManager.Instance;
            if (manager == null) return;
            if (!visual.IsDisplayActive() || !visual.IsBlockingInput()) { Close(visual); return; }
            if (Open.TryGetValue(visual, out var existing))
            {
                var focus = manager.CaptureFocus(existing);
                manager.Batch(() =>
                {
                    foreach (var widget in existing.Walk()) widget.Refresh();
                    if (focus != null) manager.RestoreFocus(existing, focus, announce: false);
                });
                return;
            }

            int id = ++_nextId;
            var display = visual.dialogDisplay;
            var button = new Button($"tutorial:{id}:ok", () =>
            {
                if (Open.ContainsKey(visual) && Usable(visual)) GameButtons.Click(display.Button);
            })
            {
                Label = new Dynamic<string>(() => GameText.Label(display.Button)),
            }.Mirror(display.Button);
            var dialog = Dialog.Make($"tutorial:{id}",
                new Dynamic<string>(() => GameText.Of(display.titleLabelLocEvent)),
                new Widget[]
                {
                    new StaticText($"tutorial:{id}:text")
                    {
                        Label = new Dynamic<string>(() => GameText.Of(display.bodyLabelLocEvent)),
                    },
                }, new[] { button });
            dialog.Layer = 80;
            dialog.Hidden = new Dynamic<bool>(() => !Usable(visual));
            // The game offers confirmation only; Escape must not dismiss or advance the tutorial.
            dialog.OnCancel.Subscribe(e => { if (e.When == EventWhen.Before) e.Prevent(); });
            Open[visual] = dialog;
            Visible[visual] = Usable(visual);
            manager.Add(dialog);
        }

        private static bool Usable(TutorialScreenVisual visual) =>
            visual != null && visual.IsVisible() && visual.IsInteractable()
            && visual.IsDisplayActive() && visual.IsBlockingInput();

        private static void Close(TutorialScreenVisual visual)
        {
            if (!Open.TryGetValue(visual, out var dialog)) return;
            Open.Remove(visual);
            Visible.Remove(visual);
            if (!dialog.Destroyed) dialog.RemoveFromParent(destroy: true);
        }

        private static void Guard(string name, Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[TutorialScreen] {name}: {e}"); }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(TutorialScreenVisual), nameof(TutorialScreenVisual.Set))]
        private static void SetPostfix(TutorialScreenVisual __instance) => Guard("Set", () => Show(__instance));

        [HarmonyPostfix]
        [HarmonyPatch(typeof(TutorialScreenVisual), nameof(TutorialScreenVisual.Clear))]
        private static void ClearPostfix(TutorialScreenVisual __instance) => Guard("Clear", () => Close(__instance));

        [HarmonyPostfix]
        [HarmonyPatch(typeof(TutorialScreenVisual), nameof(TutorialScreenVisual.ApplyScreenInput))]
        private static void InputPostfix(TutorialScreenVisual __instance, bool __result) => Guard("Confirm", () =>
        {
            // Remove the accessible popup once the game accepts OK, before it processes the next step.
            if (__result) Close(__instance);
        });

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void DestroyPostfix(BaseScreenVisual __instance) => Guard("Destroy", () =>
        {
            if (__instance is TutorialScreenVisual visual) Close(visual);
        });

        [HarmonyPostfix]
        [HarmonyPatch(typeof(TutorialScreenVisual), "Update")]
        private static void UpdatePostfix(TutorialScreenVisual __instance) => Guard("Update", () =>
        {
            if (!Open.TryGetValue(__instance, out var dialog)) return;
            bool visible = Usable(__instance);
            if (Visible[__instance] == visible) return;
            Visible[__instance] = visible;
            dialog.Refresh();
        });
    }
}
