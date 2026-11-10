using System;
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
using ShinyShoe.Ares.WorldHandle;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;
using Tree = InkboundAccess.UI.Widgets.Tree;

// Isolated game-thread model and native visual fixtures. All submits, sound, and commands are intercepted.
public static class InkboundProbe
{
    static readonly Type Hud = typeof(EquipmentHud);
    static readonly List<GameObject> Objects = new List<GameObject>();
    static readonly Dictionary<GameUIButton, AbilityUI> Abilities = new Dictionary<GameUIButton, AbilityUI>();
    static readonly Dictionary<GameUIButton, InventoryItemUI> Items = new Dictionary<GameUIButton, InventoryItemUI>();
    static readonly EntityHandle Player = new EntityHandle(78001);
    static WorldState World;
    static int Submits, Selected, Used, Dropped, Moved, SelectSounds, HoverSounds, Says;

    public static string Run()
    {
        var harmonyType = typeof(Plugin).GetField("Harmony", BindingFlags.Static | BindingFlags.NonPublic).FieldType;
        var harmony = Activator.CreateInstance(harmonyType, new object[] { "InkboundAccess.Probe.Hud." + Guid.NewGuid() });
        var previous = UIManager.Instance;
        Check(GameViewScreen.Root.Manager == null, "Run only outside gameplay");
        var saved = Hud.GetFields(BindingFlags.Static | BindingFlags.NonPublic).Where(f => !f.IsInitOnly).ToDictionary(f => f, f => f.GetValue(null));
        var originalViewChildren = GameViewScreen.View.Children.ToArray();
        var manager = new UIManager();
        try
        {
            Patch(harmony, typeof(ScreenReader).GetMethod("Say"), "Mute");
            Patch(harmony, typeof(ScreenReader).GetMethod("Silence"), "Skip");
            Patch(harmony, typeof(GameUIBase).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic), "Skip");
            Patch(harmony, typeof(GameUIButton).GetMethod("CanBeActivated"), "CanActivate");
            Patch(harmony, typeof(GameUIButton).GetMethod("PlaySelectAudio"), "SelectSound");
            Patch(harmony, typeof(GameUIButton).GetMethod("PlayHoverAudio"), "HoverSound");
            Patch(harmony, typeof(GameUISelectable).GetMethod("OnSubmitCommon", BindingFlags.Instance | BindingFlags.NonPublic), "Submit");
            Patch(harmony, typeof(WorldClient).GetMethod("BufferWorldCommand"), "Command");
            var model = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.WorldModel");
            Patch(harmony, model.GetProperty("Available").GetGetMethod(), "WorldAvailable");
            Patch(harmony, Hud.GetProperty("World", BindingFlags.Static | BindingFlags.NonPublic).GetGetMethod(true), "GetWorld");
            Patch(harmony, Hud.GetProperty("Player", BindingFlags.Static | BindingFlags.NonPublic).GetGetMethod(true), "GetPlayer");
            var availability = typeof(Plugin).Assembly.GetType("InkboundAccess.Combat.BindingAvailability");
            Patch(harmony, availability.GetMethod("Failure", BindingFlags.Static | BindingFlags.NonPublic), "NoFailure");
            var navigation = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.NavigationCursor");
            Patch(harmony, navigation.GetMethod("PrepareEquipmentActivation", BindingFlags.Static | BindingFlags.NonPublic), "Skip");
            Patch(harmony, typeof(GameText).GetMethod("Key"), "Name");
            Patch(harmony, typeof(GameText).GetMethod("Format"), "Description");
            World = new WorldState(); World.GetAbilityDB().RegisterEntity(Player); World.GetInventoryDB().RegisterEntity(Player);
            var hand = Component<AbilityHandScreenVisual>(); var pile = Component<AbilityPileUI>();
            var bindingData = new ShinyShoe.Ares.SharedSOs.AbilityData(); Set(bindingData, "id", "hud-probe:binding");
            var ability = World.GetAbilityDB().AddAbilityInUse(Player, bindingData, 0);
            var binding = Component<AbilityUI>(); var bindingButton = Button(); Abilities[bindingButton] = binding;
            Set(binding, "<AbilityData>k__BackingField", bindingData); Set(binding, "<AbilityHandle>k__BackingField", ability);
            Set(binding, "<AbilityLocationIndex>k__BackingField", 0); Set(binding, "button", bindingButton);
            Set(binding, "isInteractable", true); Set(binding, "isInCombat", true);
            binding.OnSelfSelected = (ui, selected) => Selected++;
            Set(pile, "abilityUIs", new List<AbilityUI> { binding }); Set(hand, "handPileUI", pile);
            Static("_bindingHand", hand);
            var inventory = Component<InventoryHandScreenVisual>();
            inventory.OnItemSelected = ui => Used++;
            inventory.OnItemGamepadDropped = ui => Dropped++;
            var slots = new List<InventoryItemUI>();
            for (int i = 0; i < 2; i++)
            {
                var ui = Component<InventoryItemUI>(); var button = Button(); Items[button] = ui;
                var data = new ShinyShoe.Ares.SharedSOs.EquipmentData(); Set(data, "id", "hud-probe:item" + i);
                var entity = new EntityHandle(79001 + i);
                var location = new InventoryLocation(InventoryLocationType.Paperdoll,
                    (i == 0 ? PaperdollLocationType.WorldItem1 : PaperdollLocationType.WorldItem2).ToLocationIndex());
                var handle = World.GetInventoryDB().CreateInventoryItem(Player, location, entity, 1);
                Set(ui, "<ItemData>k__BackingField", data); Set(ui, "<ItemEntityHandle>k__BackingField", entity);
                Set(ui, "<InventoryHandle>k__BackingField", handle); Set(ui, "<InventoryLocation>k__BackingField", location);
                Set(ui, "button", button); ui.OnSelfSelected = selected => Call(inventory, "ItemSelected", selected);
                Set(inventory, i == 0 ? "worldItem1" : "worldItem2", ui); slots.Add(ui);
            }
            Static("_inventoryHand", inventory);
            State(GameState.MainMenu); Check(!manager.GetQueue().Contains(GameViewScreen.Root), "Game View present at menu");
            State(GameState.World); Check(manager.GetQueue().Contains(GameViewScreen.Root), "Game View missing in world");
            Refresh();
            var tree = (Tree)Field(Hud, "_tree").GetValue(null);
            Check(tree.Parent == GameViewScreen.Root && tree.Children.Count == 3, "Equipment tree is not a Game View sibling");
            Check(tree.Children.All(c => !((TreeItem)c).Expanded), "HUD categories did not start collapsed");
            Check(tree.Children[0].Children.Count == 5 && tree.Children[1].Children.Count == 7 && tree.Children[2].Children.Count == 2, "HUD slot structure incomplete");
            manager.SetFocus(GameViewScreen.View, announce: false); Key(manager, UnityEngine.InputSystem.Key.Tab);
            Check(tree.HasFocus, "Tab failed to enter HUD");
            var bindings = (TreeItem)tree.Children[0]; bindings.SetExpanded(true, silent: true, announce: false);
            var row = (TreeItem)bindings.Children[0]; manager.SetFocus(row, exact: true);
            int before = SelectSounds; int speech = Says;
            Key(manager, UnityEngine.InputSystem.Key.Enter); Settle(manager);
            Check(Submits == 1 && Selected == 1 && SelectSounds == before + 1, "Binding row bypassed native selection/sound or submitted twice");
            Check(manager.FocusedWidget == GameViewScreen.View && Says == speech, "Binding activation did not silently focus gameplay");
            Key(manager, UnityEngine.InputSystem.Key.Digit1); Settle(manager);
            Check(Submits == 2 && Selected == 2 && SelectSounds == before + 2, "Number key did not share native binding selection");
            var augment = row.Add(new TreeItem("hud-probe:augment")); row.SetExpanded(true, silent: true, announce: false);
            manager.SetFocus(augment, exact: true); Key(manager, UnityEngine.InputSystem.Key.Space); Settle(manager);
            Check(Submits == 3 && Selected == 3 && SelectSounds == before + 3 && manager.FocusedWidget == GameViewScreen.View,
                "Augment child did not bubble activation to its binding");
            Check(GameViewScreen.View.GetBindings().Count(b => b.Id == "AimAbility1") == 1, "Binding shortcut registered twice");
            Key(manager, UnityEngine.InputSystem.Key.Digit6); Key(manager, UnityEngine.InputSystem.Key.Digit7); Settle(manager);
            Check(Used == 2 && SelectSounds == before + 5, "6/7 did not use native consumable slots and sounds");
            var consumables = (TreeItem)tree.Children[2]; consumables.SetExpanded(true, silent: true, announce: false);
            manager.SetFocus(consumables.Children[0], exact: true);
            Key(manager, UnityEngine.InputSystem.Key.Space); Settle(manager);
            Check(Used == 3 && manager.FocusedWidget == GameViewScreen.View, "Consumable Space did not use native handler and return focus");
            manager.SetFocus(consumables.Children[0], exact: true); Key(manager, UnityEngine.InputSystem.Key.Delete);
            Check(Dropped == 1, "Delete did not invoke native drop handler");
            Key(manager, UnityEngine.InputSystem.Key.DownArrow, shift: true); Check(Moved == 1, "Shift+Down did not issue one native slot swap");
            var oldHandle = slots[0].InventoryHandle; var newHandle = slots[1].InventoryHandle;
            var oldEntity = slots[0].ItemEntityHandle; var newEntity = slots[1].ItemEntityHandle;
            var oldData = slots[0].ItemData; var newData = slots[1].ItemData;
            var location0 = slots[0].InventoryLocation; var location1 = slots[1].InventoryLocation;
            World.GetInventoryDB().SetInventoryLocation(Player, oldHandle, location1); World.GetInventoryDB().SetInventoryLocation(Player, newHandle, location0);
            Set(slots[0], "<InventoryHandle>k__BackingField", newHandle); Set(slots[1], "<InventoryHandle>k__BackingField", oldHandle);
            Set(slots[0], "<ItemEntityHandle>k__BackingField", newEntity); Set(slots[1], "<ItemEntityHandle>k__BackingField", oldEntity);
            Set(slots[0], "<ItemData>k__BackingField", newData); Set(slots[1], "<ItemData>k__BackingField", oldData);
            Refresh(); Check(manager.FocusedWidget.Id == "equipment:consumable:1", "Move did not follow the item's new slot");
            Check(bindings.Expanded && consumables.Expanded && ReferenceEquals(bindings.Children[0], row), "Refresh discarded stable rows/expansion");
            Key(manager, UnityEngine.InputSystem.Key.UpArrow, shift: true); Check(Moved == 2, "Shift+Up did not swap back");
            var stale = (TreeItem)consumables.Children[1]; stale.Activate();
            Set(slots[1], "<ItemEntityHandle>k__BackingField", new EntityHandle(99999)); Settle(manager);
            Check(Used == 3, "Deferred stale consumable activation was accepted");
            State(GameState.WorldTransitionOut); State(GameState.WorldTransitionIn);
            Check(GameViewScreen.Root.Manager == manager, "World transition detached Game View");
            State(GameState.MainMenuTransitionIn);
            Check(GameViewScreen.Root.Manager == null && !manager.GetQueue().Contains(GameViewScreen.Root), "Exit left Game View mounted");
            State(GameState.World); Check(originalViewChildren.All(w => Enumerable.Contains(GameViewScreen.View.Children, w)), "Remount lost scanner/navigation widgets");
            State(GameState.EndRunTransitionIn); Check(GameViewScreen.Root.Manager == null, "End run left Game View mounted");
            Check(HoverSounds > 0, "HUD focus never used native hover cues");
            return "PASS: in-game-only Game View lifecycle/remount, HUD slots and Tab, native binding row/1 and consumable rows/6/7 selection and sounds, silent gameplay focus, Delete drop, Shift+Up/Down swaps, moved-item focus, stable expansion, and stale callback rejection. All commands/sound/speech intercepted; no save or desktop input.";
        }
        finally
        {
            State(GameState.MainMenu); foreach (var pair in saved) pair.Key.SetValue(null, pair.Value);
            foreach (var go in Objects) if (go != null) Object.DestroyImmediate(go);
            manager.Clear(); Field(typeof(UIManager), "<Instance>k__BackingField").SetValue(null, previous);
            harmonyType.GetMethod("UnpatchSelf").Invoke(harmony, null);
        }
    }

    public static bool Mute() { Says++; return false; }
    public static bool Skip() => false;
    public static bool WorldAvailable(ref bool __result) { __result = true; return false; }
    public static bool GetWorld(ref WorldState.IReadonly __result) { __result = World; return false; }
    public static bool GetPlayer(ref EntityHandle __result) { __result = Player; return false; }
    public static bool NoFailure(ref string __result) { __result = null; return false; }
    public static bool CanActivate(GameUIButton __instance, ref bool __result) { __result = Abilities.ContainsKey(__instance) || Items.ContainsKey(__instance); return !__result; }
    public static bool SelectSound(GameUIButton __instance) { if (Abilities.ContainsKey(__instance) || Items.ContainsKey(__instance)) SelectSounds++; return false; }
    public static bool HoverSound() { HoverSounds++; return false; }
    public static bool Name(string key, ref string __result) { if (key == null || !key.StartsWith("hud-probe:")) return true; __result = key; return false; }
    public static bool Description(string key, ref string __result) { __result = "Fixture effect"; return false; }
    public static bool Command(WorldCommand addWorldCommand) { Check(addWorldCommand is WorldCommandSwapInventorySlots, "Unexpected fixture world command"); Moved++; return false; }
    public static bool Submit(GameUISelectable __instance)
    {
        var button = __instance as GameUIButton;
        if (button == null || !Abilities.ContainsKey(button) && !Items.ContainsKey(button)) return true;
        Submits++;
        var signal = new InputSignal();
        using (var action = new InputAction())
        {
            signal.Init(GameInputName.Submit, action, button, Vector2.zero, Vector2.zero, null);
            if (Abilities.TryGetValue(button, out var ability)) ability.ApplyScreenInput(signal);
            else Items[button].ApplyScreenInput(signal);
        }
        return false;
    }
    static void State(GameState state) => typeof(GameViewScreen).GetMethod("SetGameState", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { state });
    static void Refresh() { Static("_nextRefresh", 0f); Hud.GetMethod("Tick", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null); }
    static void Static(string name, object value) => Field(Hud, name).SetValue(null, value);
    static void Set(object target, string name, object value) => Field(target.GetType(), name).SetValue(target, value);
    static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);
    static FieldInfo Field(Type type, string name) { for (; type != null; type = type.BaseType) { var f = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly); if (f != null) return f; } throw new MissingFieldException(name); }
    static T Component<T>() where T : Component { var go = new GameObject("hud-probe"); Objects.Add(go); var result = go.AddComponent<T>(); if (result is Behaviour b) b.enabled = false; return result; }
    static GameUIButton Button() => Component<GameUIButton>();
    static void Key(UIManager manager, UnityEngine.InputSystem.Key key, bool shift = false) { foreach (var phase in new[] { InputPhase.Press, InputPhase.Release }) { var input = new InputEvent(); typeof(InputEvent).GetProperty("Key").GetSetMethod(true).Invoke(input, new object[] { key }); typeof(InputEvent).GetProperty("Phase").GetSetMethod(true).Invoke(input, new object[] { phase }); typeof(InputEvent).GetProperty("Shift").GetSetMethod(true).Invoke(input, new object[] { shift }); manager.Dispatch(input); } }
    static void Settle(UIManager manager) { manager.EndTick(); manager.BeginTick(); manager.EndTick(); manager.BeginTick(); }
    static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    static void Patch(object harmony, MethodInfo original, string prefix) { var type = harmony.GetType(); var methodType = type.Assembly.GetType("HarmonyLib.HarmonyMethod"); var patch = type.GetMethods().First(m => m.Name == "Patch" && !m.IsStatic && m.GetParameters().Length >= 2 && m.GetParameters()[1].ParameterType == methodType); var args = new object[patch.GetParameters().Length]; args[0] = original; args[1] = Activator.CreateInstance(methodType, new object[] { typeof(InkboundProbe).GetMethod(prefix) }); patch.Invoke(harmony, args); }
}
