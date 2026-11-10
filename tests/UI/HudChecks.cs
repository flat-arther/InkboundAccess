using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine.InputSystem;
using Data = ShinyShoe.Ares.SharedSOs;

// Uses the installed adapter/widget code and managed native cosmetic data. No Unity session,
// desktop input, speech backend, assignments, emote plays or purchases are performed.
public static class HudChecks
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int checks;
    private static Type Adapter(string name) => typeof(UIManager).Assembly.GetType("InkboundAccess.Screens." + name, true);
    private static object Call(string type, string name, params object[] args) => Adapter(type).GetMethod(name, Static).Invoke(null, args);
    private static T Field<T>(string type, string name) => (T)Adapter(type).GetField(name, Static).GetValue(null);
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
    private static void Quiet(UIManager manager)
    { manager.Speech.Label = manager.Speech.Role = manager.Speech.State = manager.Speech.Value = manager.Speech.Description = manager.Speech.Position = false; }
    private static void Tick(UIManager manager) { manager.BeginTick(); manager.EndTick(); }

    private static Data.CosmeticData Cosmetic(string id, CosmeticSlotType slot, params CharacterClassType[] aspects)
    {
        // SharedSOs are ordinary managed assets. Avoid constructor GUID-generation dependencies.
        var data = (Data.CosmeticData)FormatterServices.GetUninitializedObject(typeof(Data.CosmeticData));
        typeof(Data.BaseData).GetField("id", Instance).SetValue(data, id);
        typeof(Data.CosmeticData).GetField("slot", Instance).SetValue(data, slot);
        typeof(Data.CosmeticData).GetField("characterClassFilter", Instance).SetValue(data, aspects.ToList());
        return data;
    }
    private static string[] Choices(IEnumerable<PlayerCosmeticWrapper> items, CosmeticSlotType slot, CharacterClassType aspect)
        => ((IEnumerable<PlayerCosmeticWrapper>)Call("CosmeticsScreen", "ValidChoices", items, slot, aspect)).Select(w => w.CosmeticData.Guid).ToArray();

    public static string Run()
    {
        Message.LocalizationResolver = (table, key) => key == "emotes.slot" ? "Emote {number}" : key;
        var rootField = typeof(GameViewScreen).GetField("<Root>k__BackingField", Static);
        var gameplay = new Panel("hud-test-gameplay");
        gameplay.Add(new GameView("hud-test-view"));
        gameplay.Add(new Tree("hud-test-equipment"));
        gameplay.Add(new Tree("hud-test-party"));
        rootField.SetValue(null, gameplay);
        var manager = new UIManager(); Quiet(manager);
        try
        {
            Call("HudMenu", "RegisterShortcut");
            var binding = ModInput.GetGameBindings().Single(b => b.Id == "OpenEmotes");
            Check(binding.Key == Key.F3 && !binding.Ctrl && !binding.Shift && !binding.Alt && binding.Phase == InputPhase.Press && !binding.AllowRepeat, "Emote shortcut must be plain F3");
            var storeBinding = ModInput.GetGameBindings().Single(b => b.Id == "OpenStore");
            Check(storeBinding.Key == Key.F4 && !storeBinding.Ctrl && !storeBinding.Shift && !storeBinding.Alt && storeBinding.Phase == InputPhase.Press && !storeBinding.AllowRepeat, "Store shortcut must be plain F4");
            // Slot captions now come from native localization, unavailable in this engine-free host.
            // test-native-ui-text.ps1 checks every serialized native slot mapping against the game tables.

            var wave = Cosmetic("wave", CosmeticSlotType.Emote1);
            var aspectWave = Cosmetic("aspect-wave", CosmeticSlotType.Emote1, CharacterClassType.C01);
            var otherWave = Cosmetic("other-wave", CosmeticSlotType.Emote1, CharacterClassType.C02);
            var hat = Cosmetic("hat", CosmeticSlotType.Helmet);
            var body = Cosmetic("body", CosmeticSlotType.Body, CharacterClassType.C01);
            var wrappers = new[] { wave, aspectWave, otherWave, hat, body }.Select(c => new PlayerCosmeticWrapper(c, CosmeticSlotType.None)).ToArray();
            foreach (var slot in CosmeticSlotTypeHelper.GetEmoteSlots())
                Check(Choices(wrappers, slot, CharacterClassType.C01).SequenceEqual(new[] { "wave", "aspect-wave" }), "Emote choices/aspect compatibility: " + slot);
            Check(Choices(wrappers, CosmeticSlotType.Helmet, CharacterClassType.C02).SequenceEqual(new[] { "hat" }), "Appearance slot filtering");
            Check(Choices(wrappers, CosmeticSlotType.Body, CharacterClassType.C02).Length == 0, "Wrong-aspect appearance must be excluded");
            var required = new[] { CosmeticSlotType.Body, CosmeticSlotType.Weapon, CosmeticSlotType.Kwill };
            foreach (CosmeticSlotType slot in Enum.GetValues(typeof(CosmeticSlotType)))
                if (slot != CosmeticSlotType.None) Check(slot.DoesRequireDefaultAttached() == required.Any(s => s == slot), "Native None eligibility: " + slot);

            // Exercise the shared mixed tree/dropdown interaction without native visual predicates,
            // whose Unity internal calls cannot execute in a standalone managed process.
            var cosmetics = new Panel("cosmetics");
            var tree = cosmetics.Add(new Tree("cosmetics:slots"));
            var appearance = tree.Add(new TreeItem("cosmetics:appearance"));
            var emoteCategory = tree.Add(new TreeItem("cosmetics:emotes"));
            cosmetics.Add(new Button("cosmetics:confirm")); cosmetics.Add(new Button("cosmetics:close"));
            int assignments = 0;
            var dropdown = emoteCategory.Add(new Dropdown("hud-test-slot", new[] {
                new DropdownOption { Id = "none", Value = "none", Label = "None" },
                new DropdownOption { Id = "wave", Value = "wave", Label = "Wave" },
            }) { Label = "Slot", ValueSetter = value => assignments++ });
            dropdown.SetValue("wave", silent: true);
            manager.Add(cosmetics, announce: false, focusTarget: dropdown);
            Check(emoteCategory.Expanded && !appearance.Expanded && manager.FocusedWidget == dropdown, "Direct emote link must expand ancestors and focus the dropdown");
            Check(dropdown.Open(), "Dropdown opens inside tree"); Tick(manager);
            Check(manager.FocusedWidget == dropdown.List.Children[1] && assignments == 0, "Opening must focus assignment without equipping");
            Check(dropdown.List.Navigate(-1) && assignments == 0, "Browsing must not equip"); Tick(manager);
            Check(dropdown.Close(), "Escape-equivalent cancellation"); Tick(manager);
            Check(dropdown.SelectedId == "wave" && assignments == 0 && manager.FocusedWidget == dropdown, "Cancel must retain assignment and restore slot focus");
            dropdown.Open(); Tick(manager);
            dropdown.SetSelected("none"); Tick(manager); Tick(manager);
            Check(dropdown.SelectedId == "none" && assignments == 1 && manager.FocusedWidget == dropdown, "Explicit selection commits once and returns to slot");
            var modal = new Panel("hud-test-modal") { Layer = 100 };
            var modalButton = modal.Add(new Button("hud-test-modal:button"));
            manager.Add(modal, announce: false);
            dropdown.SetOptions(new[] { new DropdownOption { Id = "none", Value = "none", Label = "None" }, new DropdownOption { Id = "wave", Value = "wave", Label = "Wave updated" } });
            Check(manager.FocusedWidget == modalButton, "Cosmetic option refresh must not steal modal focus");
            Check((string)Call("StoreCatalog", "Key", new StoreItemEntry { cosmeticData = wave }) == "wave", "Store identity must use cosmetic GUID");
            Check((string)Call("StoreCatalog", "Key", new StoreItemEntry()) == "", "Empty store identity");
        }
        finally
        {
            rootField.SetValue(null, null); manager.Destroy(); gameplay.Destroy(); ModInput.UnregisterGameAction("OpenEmotes"); ModInput.UnregisterGameAction("OpenStore");
        }
        return "PASS: " + checks + " installed F3, emote naming, cosmetic eligibility and shared tree/dropdown focus checks; native visuals were not run.";
    }
}
