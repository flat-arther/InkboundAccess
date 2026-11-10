using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess;
using InkboundAccess.Input;
using InkboundAccess.Screens;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Components;
using Data = ShinyShoe.Ares.SharedSOs;
using Object = UnityEngine.Object;
using Adapter = InkboundAccess.Screens.SeaBreachScreen;

// Isolated native visual/widget fixture. No world commands, save changes or desktop input.
public static class InkboundQuery
{
    const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly List<GameObject> Objects = new List<GameObject>();
    static readonly Dictionary<LocalizeStringEvent, string> Text = new Dictionary<LocalizeStringEvent, string>();
    static readonly Dictionary<GameUIButton, string> Labels = new Dictionary<GameUIButton, string>();
    static int submits, checks;
    static SeaBreachScreenVisual visual;

    public static object Run()
    {
        var oldManager = UIManager.Instance;
        var harmonyType = typeof(Plugin).GetField("Harmony", S).FieldType;
        var harmony = Activator.CreateInstance(harmonyType, new object[] { "InkboundAccess.Probe.SeaBreach." + Guid.NewGuid() });
        var open = (IDictionary)typeof(Adapter).GetField("Open", S).GetValue(null);
        var saved = open.Cast<DictionaryEntry>().ToArray();
        open.Clear();
        UIManager manager = null;
        try
        {
            Patch(harmony, typeof(ScreenReader).GetMethod("Say"), "Mute");
            Patch(harmony, typeof(ScreenReader).GetMethod("Silence"), "Mute");
            Patch(harmony, typeof(GameText).GetMethod("Of", new[] { typeof(LocalizeStringEvent) }), "ReadText");
            Patch(harmony, typeof(GameText).GetMethod("Label"), "ReadLabel");
            Patch(harmony, typeof(GameUIButton).GetMethod("CanBeActivated"), "CanActivate");
            Patch(harmony, typeof(GameUIButton).GetMethod("PlayHoverAudio"), "Mute");
            Patch(harmony, typeof(GameButtons).GetMethod("Click"), "Click");
            Patch(harmony, typeof(BaseScreenVisual).GetMethod("IsVisible"), "Visible");
            Patch(harmony, typeof(BaseScreenVisual).GetMethod("IsInteractable"), "Visible");
            manager = new UIManager();
            var world = new Panel("fixture:world"); world.Add(new StaticText("fixture:world:text") { Label = "World" });
            manager.Add(world);
            visual = Component<SeaBreachScreenVisual>("event");
            Set(visual, "screenHeaderLabelLocEvent", Localized("Blood and Gold"));
            Set(visual, "screenDescriptionLocEvent", Localized("Story and question"));
            var first = Choice(1, "Feed crimson", "Lose 5 HP\n20% chance", true);
            var second = Choice(2, "Feed gold", "Lose 50 Kwillings\n20% chance", false);
            var third = Choice(3, "Unused", "Unused", true); third.gameObject.SetActive(false);
            var leave = Component<GameUIButton>("leave"); Labels[leave] = "Leave";
            Set(visual, "leaveButton", leave);
            Set(visual, "eventButtons", new List<GameUISeaBreachChoiceButton> { first, second, third });
            Call("Get", visual);
            Tick(); Settle(manager);
            var root = manager.ActiveRoot as Dialog;
            Check(root != null && root.Id == "seabreach", "Event dialog mounted");
            Check(root.Children.Count == 4 && root.Children[0] is StaticText && root.Children[1] is Button
                && root.Children[2] is Button && root.Children[3] == root.ButtonRow, "Story and two choice content rows precede actions");
            Check(root.ButtonRow.Children.Count == 1 && root.ButtonRow.Children[0].Id == "seabreach:leave", "Leave is sole action");
            Check(root.GetContent().Count == 3 && root.GetActionButtons().Count == 1, "Dialog content/action contract");
            Check(manager.FocusedWidget == root.Children[0], "Initial focus reads story");
            Tap(manager, Key.DownArrow); Settle(manager);
            var choice = manager.FocusedWidget;
            Check(choice == root.Children[1] && choice.GetDescription().Contains("20% chance"), "Down reaches choice with tooltip");
            Tap(manager, Key.DownArrow); Settle(manager);
            Check(manager.FocusedWidget == root.Children[2] && !manager.FocusedWidget.IsEnabled(), "Unavailable choice remains reviewable");
            Tap(manager, Key.Enter); Settle(manager); Check(submits == 0, "Unavailable choice cannot submit");
            manager.SetFocus(choice, announce: false);
            ((IActivatable)choice).Activate(); ((IActivatable)choice).Activate(); Settle(manager);
            Check(submits == 1, "Queued repeated activations submit once");
            visual.SetLocked(true); Tap(manager, Key.Escape); Settle(manager); Check(submits == 1, "Locked Escape cannot leave");
            visual.SetLocked(false);
            Text[(LocalizeStringEvent)Get(first, "descriptionLabelLocEvent")] = "Lose 5 HP\n30% chance";
            Call("Description", visual); Tick();
            Check(manager.FocusedWidget == choice && choice.GetDescription().Contains("30% chance"), "Refreshed odds preserve choice focus");
            third.gameObject.SetActive(true); Call("Description", visual); Tick();
            Check(root.GetContent().Count == 4 && manager.FocusedWidget == choice, "Third choice inserted before Leave without focus loss");
            var overlay = new Panel("fixture:reward") { Layer = 60 }; overlay.Add(new StaticText { Label = "Reward" }); manager.Add(overlay);
            Call("Description", visual); Tick(); Check(manager.ActiveRoot == overlay, "Updates do not steal reward focus");
            manager.Remove(overlay.Id, destroy: true);
            Tap(manager, Key.Escape); Settle(manager); Check(submits == 2, "Escape submits native Leave");
            Call("Visibility", visual, false); Check(root.Destroyed && manager.ActiveRoot == world, "Close destroys dialog and restores underlying root");
            Tick(); root = manager.ActiveRoot as Dialog; Check(root != null, "Reopening rebuilds dialog");
            second.gameObject.SetActive(false); Call("Description", visual); Tick();
            Check(root.GetContent().Count == 3, "Disappearing choice removed");
            Call("Destroy", visual); Check(manager.ActiveRoot == world && open.Count == 0, "Native destruction clears retained state");
            return "PASS: " + checks + " Sea Breach fixture checks; hierarchy, tooltips, navigation, locks, duplicate submission, updates, reward layering and teardown. Speech intercepted; no world commands or desktop input.";
        }
        finally
        {
            if (visual != null) Call("Destroy", visual);
            manager?.Destroy();
            open.Clear(); foreach (var entry in saved) open.Add(entry.Key, entry.Value);
            typeof(UIManager).GetField("<Instance>k__BackingField", S).SetValue(null, oldManager);
            foreach (var go in Objects) if (go != null) Object.DestroyImmediate(go);
            harmonyType.GetMethod("UnpatchSelf").Invoke(harmony, null);
        }
    }

    static T Component<T>(string name) where T : Component
    {
        var go = new GameObject(name); Objects.Add(go); var c = go.AddComponent<T>();
        if (c is Behaviour b) b.enabled = false;
        return c;
    }
    static LocalizeStringEvent Localized(string text) { var c = Component<LocalizeStringEvent>("text"); Text[c] = text; return c; }
    static GameUISeaBreachChoiceButton Choice(int id, string name, string description, bool available)
    {
        var c = Component<GameUISeaBreachChoiceButton>(name); Labels[c] = name;
        Set(c, "descriptionLabelLocEvent", Localized(description));
        Set(c, "<EventChoiceState>k__BackingField", Data.SeaBreachEventChoiceState.Create(new Data.SeaBreachEventChoice(), new EntityHandle(id), available));
        return c;
    }
    static FieldInfo Field(Type t, string name) { for (; t != null; t = t.BaseType) { var f = t.GetField(name, I | BindingFlags.DeclaredOnly); if (f != null) return f; } throw new MissingFieldException(name); }
    static object Get(object o, string name) => Field(o.GetType(), name).GetValue(o);
    static void Set(object o, string name, object value) => Field(o.GetType(), name).SetValue(o, value);
    static object Call(string name, params object[] args) => typeof(Adapter).GetMethod(name, S).Invoke(null, args);
    static void Tick() => Call("Tick");
    static void Settle(UIManager m) { m.EndTick(); m.BeginTick(); m.EndTick(); m.BeginTick(); }
    static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
    static void Tap(UIManager m, Key key) { foreach (var phase in new[] { InputPhase.Press, InputPhase.Release }) { var e = new InputEvent(); typeof(InputEvent).GetProperty("Key").GetSetMethod(true).Invoke(e, new object[] { key }); typeof(InputEvent).GetProperty("Phase").GetSetMethod(true).Invoke(e, new object[] { phase }); m.Dispatch(e); } }
    public static bool Mute() => false;
    public static bool Visible(BaseScreenVisual __instance, ref bool __result) { if (__instance != visual) return true; __result = true; return false; }
    public static bool ReadText(LocalizeStringEvent locEvent, ref string __result) { if (locEvent == null || !Text.TryGetValue(locEvent, out __result)) return true; return false; }
    public static bool ReadLabel(GameUIButton button, ref string __result) { if (button == null || !Labels.TryGetValue(button, out __result)) return true; return false; }
    public static bool CanActivate(GameUIButton __instance, ref bool __result) { if (!Labels.ContainsKey(__instance)) return true; __result = !(__instance is GameUISeaBreachChoiceButton c) || c.EventChoiceState.IsAvailableInCurrentState; return false; }
    public static bool Click(GameUIButton button, ref bool __result) { if (!Labels.ContainsKey(button)) return true; submits++; __result = true; return false; }
    static void Patch(object harmony, MethodInfo original, string prefix)
    {
        var type = harmony.GetType(); var methodType = type.Assembly.GetType("HarmonyLib.HarmonyMethod");
        var patch = type.GetMethods().First(m => m.Name == "Patch" && !m.IsStatic && m.GetParameters().Length >= 2 && m.GetParameters()[1].ParameterType == methodType);
        var args = new object[patch.GetParameters().Length]; args[0] = original; args[1] = Activator.CreateInstance(methodType, new object[] { typeof(InkboundQuery).GetMethod(prefix) }); patch.Invoke(harmony, args);
    }
}
