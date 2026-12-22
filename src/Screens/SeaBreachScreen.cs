using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using Button = InkboundAccess.UI.Widgets.Button;
using GameScreen = ShinyShoe.SeaBreachScreen;
using Key = UnityEngine.InputSystem.Key;

namespace InkboundAccess.Screens
{
    /// <summary>Story and choice buttons are content; Leave is the sole dialog action.</summary>
    [HarmonyPatch]
    public static class SeaBreachScreen
    {
        private sealed class State
        {
            internal GameScreen Screen;
            internal Dialog Root;
            internal bool Dirty = true, Pending;
            internal readonly Dictionary<int, Button> Choices = new Dictionary<int, Button>();
        }

        private static readonly Dictionary<SeaBreachScreenVisual, State> Open = new Dictionary<SeaBreachScreenVisual, State>();

        internal static bool BlocksWorldInput => Open.Any(p => p.Key != null && p.Key.IsVisible());

        private static bool Ready(SeaBreachScreenVisual visual, State state) => visual != null
            && visual.IsVisible() && visual.IsInteractable() && !visual.isLocked && !state.Pending
            && (state.Screen == null || !state.Screen.IsClosing);

        private static GameUISeaBreachChoiceButton Resolve(SeaBreachScreenVisual visual, int handle) =>
            visual.eventButtons.FirstOrDefault(b => b != null && b.gameObject.activeInHierarchy
                && b.EventChoiceState?.EventChoiceInteractableHandle.Handle == handle);

        private static void Activate(SeaBreachScreenVisual visual, State state, int handle)
        {
            if (!Ready(visual, state)) return;
            var button = Resolve(visual, handle);
            if (button?.EventChoiceState?.IsAvailableInCurrentState == true)
                state.Pending = GameButtons.Click(button);
        }

        private static void Leave(SeaBreachScreenVisual visual, State state)
        {
            if (Ready(visual, state)) state.Pending = GameButtons.Click(visual.leaveButton);
        }

        private static void Build(SeaBreachScreenVisual visual, State state)
        {
            var story = new StaticText("seabreach:story")
            {
                Label = new Dynamic<string>(() => GameText.Of(visual.screenDescriptionLocEvent)),
            };
            var leave = new Button("seabreach:leave", () => Guard(() => Leave(visual, state)))
            {
                Label = new Dynamic<string>(() => GameText.Label(visual.leaveButton)),
            }.Mirror(visual.leaveButton);
            leave.Enabled = new Dynamic<bool>(() => Ready(visual, state) && visual.leaveButton.CanBeActivated());
            state.Root = Dialog.Make("seabreach",
                new Dynamic<string>(() => GameText.Of(visual.screenHeaderLabelLocEvent)),
                new Widget[] { story }, new[] { leave });
            state.Root.SetActionShortcuts(Key.L);
            state.Root.Layer = 50;
            state.Root.OnCancel.Subscribe(e =>
            {
                if (e.When != EventWhen.Before) return;
                e.Prevent();
                Guard(() => Leave(visual, state));
            });
            Sync(visual, state);
            ScreenLifecycle.Track(visual, state.Root);
            UIManager.Instance.Add(state.Root);
        }

        private static void Sync(SeaBreachScreenVisual visual, State state)
        {
            var manager = UIManager.Instance;
            var focus = manager?.CaptureFocus(state.Root);
            var handles = new HashSet<int>();
            int index = 1;
            foreach (var native in visual.eventButtons)
            {
                if (native == null || !native.gameObject.activeInHierarchy || native.EventChoiceState == null) continue;
                int handle = native.EventChoiceState.EventChoiceInteractableHandle.Handle;
                handles.Add(handle);
                if (!state.Choices.TryGetValue(handle, out var button))
                {
                    button = new Button("seabreach:choice:" + handle, () => Guard(() => Activate(visual, state, handle)))
                    {
                        Label = new Dynamic<string>(() => GameText.Label(Resolve(visual, handle))),
                        Description = new Dynamic<string>(() => GameText.Of(Resolve(visual, handle)?.descriptionLabelLocEvent)),
                        Enabled = new Dynamic<bool>(() => Ready(visual, state)
                            && Resolve(visual, handle)?.EventChoiceState?.IsAvailableInCurrentState == true
                            && Resolve(visual, handle).CanBeActivated()),
                    };
                    button.SetFocusSound(() => Resolve(visual, handle)?.PlayHoverAudio());
                    state.Choices.Add(handle, button);
                    state.Root.Add(button, index);
                }
                if (button.IndexInParent != index) state.Root.ReorderChild(button, index);
                index++;
            }
            foreach (int handle in state.Choices.Keys.Where(h => !handles.Contains(h)).ToArray())
            {
                state.Root.Remove(state.Choices[handle], destroy: true);
                state.Choices.Remove(handle);
            }
            state.Root.Refresh();
            if (focus != null) manager.RestoreFocus(state.Root, focus, announce: false);
            state.Dirty = false;
        }

        internal static void Tick()
        {
            foreach (var pair in Open.ToArray()) Guard(() =>
            {
                var visual = pair.Key;
                var state = pair.Value;
                if (visual == null) { Remove(state); Open.Remove(visual); return; }
                if (!visual.IsVisible() || state.Screen?.IsClosing == true) { Remove(state); return; }
                if (UIManager.Instance == null) return;
                if (state.Root == null) Build(visual, state);
                else if (state.Dirty) UIManager.Instance.Batch(() => Sync(visual, state));
            });
        }

        private static void Remove(State state)
        {
            if (state.Root != null && !state.Root.Destroyed) state.Root.RemoveFromParent(destroy: true);
            state.Root = null;
            state.Choices.Clear();
            state.Pending = false;
            state.Dirty = true;
        }

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError("[SeaBreachScreen] " + e); }
        }

        private static State Get(SeaBreachScreenVisual visual)
        {
            if (!Open.TryGetValue(visual, out var state)) Open.Add(visual, state = new State());
            return state;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), "OnRegisterVisual")]
        internal static void Register(GameScreen __instance, SeaBreachScreenVisual visual, GameScreen.Components comps) => Guard(() =>
        {
            Get(visual).Screen = __instance;
            GameText.Localization = comps.localizationRo;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(SeaBreachScreenVisual), nameof(SeaBreachScreenVisual.Set))]
        private static void Set(SeaBreachScreenVisual __instance, bool isFirstTimeOpened) => Guard(() =>
        {
            var state = Get(__instance);
            if (isFirstTimeOpened) state.Pending = false;
            state.Dirty = true;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(SeaBreachScreenVisual), nameof(SeaBreachScreenVisual.UpdateDescription))]
        private static void Description(SeaBreachScreenVisual __instance) => Guard(() => Get(__instance).Dirty = true);

        [HarmonyPostfix, HarmonyPatch(typeof(SeaBreachScreenVisual), nameof(SeaBreachScreenVisual.SetLocked))]
        private static void Lock(SeaBreachScreenVisual __instance, bool setLocked) => Guard(() =>
        {
            var state = Get(__instance);
            if (!setLocked) state.Pending = false;
            state.Dirty = true;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(SeaBreachScreenVisual), nameof(SeaBreachScreenVisual.SetContainerActive))]
        private static void Visibility(SeaBreachScreenVisual __instance, bool setActive) => Guard(() =>
        {
            var state = Get(__instance);
            if (!setActive) Remove(state);
            else state.Dirty = true;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        {
            if (__instance is SeaBreachScreenVisual visual && Open.TryGetValue(visual, out var state))
            {
                Remove(state);
                Open.Remove(visual);
            }
        });
    }
}
