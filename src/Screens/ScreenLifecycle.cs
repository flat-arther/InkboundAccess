using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using InkboundAccess.UI;
using ShinyShoe;

namespace InkboundAccess.Screens
{
    /// <summary>Coalesces native lifecycle signals on the game thread, without polling predicates.</summary>
    [HarmonyPatch]
    internal static class ScreenLifecycle
    {
        private sealed class Registration
        {
            internal Widget Root;
            internal Action Changed;
        }
        private static readonly ConditionalWeakTable<BaseScreenVisual, List<Registration>> Screens =
            new ConditionalWeakTable<BaseScreenVisual, List<Registration>>();
        private static readonly HashSet<Registration> Pending = new HashSet<Registration>();
        private static readonly HashSet<Widget> Controls = new HashSet<Widget>();
        private static readonly HashSet<Action> Updates = new HashSet<Action>();

        internal static void Schedule(Action update) => Updates.Add(update);

        internal static void Track(BaseScreenVisual visual, Widget root, Action changed = null)
        {
            if (visual == null || root == null) return;
            var registrations = Screens.GetOrCreateValue(visual);
            if (registrations.Exists(r => r.Root == root)) return;
            var registration = new Registration { Root = root, Changed = changed };
            registrations.Add(registration);
            root.Own(() => { registrations.Remove(registration); Pending.Remove(registration); });
            Pending.Add(registration);
        }

        internal static void Refresh(Widget widget)
        {
            if (widget != null && !widget.Destroyed) Controls.Add(widget);
        }

        internal static void ContentChanged(BaseScreenVisual visual)
        {
            if (Screens.TryGetValue(visual, out var registrations))
                foreach (var registration in registrations) Refresh(registration.Root);
        }

        internal static void Shutdown() { Updates.Clear(); Pending.Clear(); Controls.Clear(); }

        internal static void Tick()
        {
            if (Updates.Count == 0 && Pending.Count == 0 && Controls.Count == 0) return;
            var updates = new List<Action>(Updates);
            Updates.Clear();
            foreach (var update in updates)
            {
                try { update(); }
                catch (Exception e) { Plugin.Log.LogError($"[screen-update] {e}"); }
            }
            var changes = new List<Registration>(Pending);
            var controls = new List<Widget>(Controls);
            Pending.Clear(); Controls.Clear();
            foreach (var change in changes)
            {
                if (change.Root.Destroyed) continue;
                try
                {
                    if (ModLog.Tracing) ModLog.Trace($"[ui] Native state changed for {change.Root.Id}");
                    change.Changed?.Invoke();
                    change.Root.Manager?.RootStateChanged(change.Root);
                }
                catch (Exception e) { Plugin.Log.LogError($"[screen-lifecycle] {e}"); }
            }
            foreach (var control in controls)
                if (!control.Destroyed && control.Manager != null) control.Refresh();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(BaseScreenVisual), nameof(BaseScreenVisual.SetVisible))]
        private static void BeforeVisible(BaseScreenVisual __instance, bool visible, out bool __state)
            => __state = __instance.IsVisible() != visible;

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), nameof(BaseScreenVisual.SetVisible))]
        private static void Visible(BaseScreenVisual __instance, bool __state) { if (__state) Notify(__instance); }

        // The first Start initializes the Canvas and registers the resource. Its initial enabled
        // value can already match SetVisible's argument, so initialization is a lifecycle event too.
        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "Start")]
        private static void Started(BaseScreenVisual __instance) => Notify(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(BaseScreenVisual), nameof(BaseScreenVisual.SetInteractable))]
        private static void BeforeInteractable(BaseScreenVisual __instance, bool interactable, out bool __state)
            => __state = __instance.IsInteractable() != interactable;

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), nameof(BaseScreenVisual.SetInteractable))]
        private static void Interactable(BaseScreenVisual __instance, bool __state) { if (__state) Notify(__instance); }

        internal static void Notify(BaseScreenVisual visual)
        {
            try
            {
                ScreenUpdates.NativeChanged(visual);
                if (Screens.TryGetValue(visual, out var registrations))
                    foreach (var registration in registrations) Pending.Add(registration);
            }
            catch (Exception e) { Plugin.Log.LogError($"[screen-lifecycle] {e}"); }
        }
    }
}
