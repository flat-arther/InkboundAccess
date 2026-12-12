using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine.InputSystem;

// Open native Trinkets screen required. Changes only transient visual entries and
// intercepts native action delegates; no inventory command, purchase or equipment change.
public static class InkboundQuery
{
    private const BindingFlags Fields = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private const BindingFlags Statics = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
    private static int checks;
    private static int sounds;
    private static void Sound() { sounds++; }
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
    public static object Run()
    {
        var manager = UIManager.Instance;
        var adapter = typeof(UIManager).Assembly.GetType("InkboundAccess.Screens.TrinketsScreen", true);
        var visual = UnityEngine.Object.FindObjectOfType<TrinketsScreenVisual>();
        var root = manager.Get("trinkets");
        Check(visual != null && root != null && manager.GetTop() == root, "Trinkets must be open and ready");
        T Read<T>(string name) => (T)typeof(TrinketsScreenVisual).GetField(name, Fields).GetValue(visual);
        var entries = Read<List<TrinketVisualEntry>>("originalTrinketVisualEntries");
        var snapshot = entries.Select(e => new[] { e.isUnlocked, e.isEquipped, e.isFavorite }).ToArray();
        var oldFocus = manager.FocusedWidget.Id;
        var oldAction = visual.OnActionButtonPressed;
        var oldFavorite = visual.OnFavoriteButtonSelected;
        var oldClose = visual.OnCloseButtonPressed;
        // The diagnostic compiler also references the game's older Harmony shim.
        // Select the exact runtime assembly used by the plugin instead of an ambiguous type.
        var harmonyType = typeof(InkboundAccess.Plugin).GetField("Harmony", Statics).GetValue(null).GetType();
        var harmony = Activator.CreateInstance(harmonyType, new object[] { "InkboundAccess.TrinketsProbe." + Guid.NewGuid().ToString("N") });
        var harmonyMethod = Activator.CreateInstance(harmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod"),
            new object[] { typeof(InkboundQuery).GetMethod("Sound", Statics) });
        var patch = harmonyType.GetMethods().Single(m => m.Name == "Patch" && !m.IsStatic
            && m.GetParameters().Length == 5 && m.GetParameters()[0].ParameterType == typeof(MethodBase));
        var patchArgs = patch.GetParameters().Select(p => p.Name == "original" ? (object)typeof(ShinyShoe.EcsEventSystem.EventPlaySound).GetMethod("Create")
            : p.Name == "postfix" ? harmonyMethod : null).ToArray();
        patch.Invoke(harmony, patchArgs);
        long oldCurrency = Read<long>("lastCurrencyAmount");
        var actionButton = Read<GameUIButton>("unlockButton");
        string actionGuid = null, favoriteGuid = null;
        visual.OnActionButtonPressed = data => actionGuid = data.Guid;
        visual.OnFavoriteButtonSelected = data => favoriteGuid = data.Guid;
        void Tick() => adapter.GetMethod("Tick", Statics).Invoke(null, null);
        void Build() => adapter.GetMethod("Build", Statics).Invoke(null, null);
        string Id(int i, bool favorite = false) => "trinkets:" + (favorite ? "favorite:" : "item:") + entries[i].trinketData.Guid;
        void Focus(int i, bool favorite = false) => manager.SetFocus(manager.Get(Id(i, favorite)));
        void Enter(bool ctrl)
        {
            manager.Dispatch(Input(ctrl, InputPhase.Press));
            manager.Dispatch(Input(ctrl, InputPhase.Release));
            manager.BeginTick(); manager.EndTick();
        }
        try
        {
            Check(entries.Count == 21, "Native catalogue changed");
            var tree = (Tree)manager.Get("trinkets:all");
            Check(root.Children.Select(w => w.Id).SequenceEqual(new[] { "trinkets:all", "trinkets:favorites" }), "Wrong focus order/filter or Close remains");
            Check(root.GetLabel().Length > 0 && !tree.GetLabel().Contains(root.GetLabel()), "Repeated trinket title");
            Check(tree.GetLabel().Contains(oldCurrency.ToString()) && tree.GetLabel().Contains("Trinket"), "Balance/help label missing");
            foreach (var entry in entries)
            {
                string id = "trinkets:item:" + entry.trinketData.Guid;
                var row = manager.Get(id);
                Check(row != null && !string.IsNullOrWhiteSpace(row.GetLabel()), "Missing trinket row");
                Check(!string.IsNullOrWhiteSpace(row.GetDescription()), "Empty tooltip");
                Check(row.FocusSound != null, "Missing hover sound");
                Check(row.GetBindings().Any(b => b.Id == "Favorite" && b.Ctrl && b.Key == Key.Enter), "Favorite shortcut missing");
                Check(row.GetBindings().Where(b => b.MatchesChord(Input(false))).Count() == 1, "Plain Enter ambiguous");
                Check(row.GetBindings().Where(b => b.MatchesChord(Input(true))).Count() == 1, "Ctrl+Enter ambiguous");
                manager.SetFocus(row);
                Check(Read<TrinketVisualEntry>("lastTrinketEntry").trinketData.Guid == entry.trinketData.Guid, "Preview uses wrong row");
                var page = Read<PaginationHelper>("paginationHelper");
                Check(page.CurrentPage == entries.IndexOf(entry) / page.ItemsPerPage, "Preview page not synchronized");
                using (TrinketDataLocalizationContext.GetFromPool(AppPlayer(), entry.trinketData, DamagePreviewType.TrinketData,
                    DevContext.App.GetWorldClientRo().GetWorldStateRo(), DevContext.App.GetAssetLibrary(), out var context))
                    foreach (var helper in entry.trinketData.AdditionalHelperDatas)
                    {
                        string expected = Loc.T("format.keyword", new { name = GameText.Format(helper.NameKey, context), description = GameText.Format(helper.DescriptionKey, context) });
                        Check(row.GetDescription().Contains(expected), "Native helper missing");
                    }
            }
            Check(sounds > 0, "Browsing queued no native hover sounds");
            // Controlled UI-only states test every membership/focus transition without touching inventory.
            foreach (var e in entries) { e.isUnlocked = false; e.isEquipped = false; e.isFavorite = false; }
            entries[0].isUnlocked = entries[1].isUnlocked = true;
            entries[0].isEquipped = true;
            entries[1].isFavorite = entries[2].isFavorite = true;
            Tick();
            tree = (Tree)manager.Get("trinkets:all");
            Check(tree.Children.Select(w => w.Id).SequenceEqual(new[] { Id(0), "trinkets:unequipped", "trinkets:locked" }), "Tree group order wrong");
            Check(manager.Get(Id(0)).GetLabel().EndsWith("Equipped"), "Equipped suffix missing");
            Check(manager.Get(Id(1)).GetLabel() == GameText.Key(entries[1].trinketData.NameKey), "Unlocked unequipped suffix unexpected");
            Check(manager.Get(Id(2)).GetLabel().EndsWith("Locked"), "Locked suffix missing");
            Check(manager.Get("trinkets:favorites").Children.Count == 2, "Favorite membership wrong");
            Check(!(bool)typeof(Widget).GetProperty("HasActivationSubscribers", Fields).GetValue(manager.Get("trinkets:locked"), null), "Category activates trinket");
            // A leaf moving from a category to the top must retain focus by GUID.
            Focus(1);
            entries[0].isEquipped = false; entries[1].isEquipped = true; Tick();
            Check(manager.FocusedWidget.Id == Id(1) && manager.FocusedWidget.Parent.Id == "trinkets:all", "Equip lost focus");
            entries[1].isEquipped = false; Tick();
            Check(manager.FocusedWidget.Id == Id(1) && ((TreeItem)manager.Get("trinkets:unequipped")).Expanded, "Unequip lost/reconcealed focus");
            Focus(2); entries[2].isUnlocked = true; Tick();
            Check(manager.FocusedWidget.Id == Id(2) && manager.FocusedWidget.Parent.Id == "trinkets:unequipped", "Unlock lost focus");
            // Repeat refreshes retain category expansion and exact focus, including behind a modal.
            var modal = new Panel("trinkets-probe:modal") { Layer = 100 }; modal.Add(new StaticText("trinkets-probe:modal:row") { Label = "probe" });
            manager.Add(modal, announce: false);
            try { entries[2].isEquipped = true; Tick(); Check(manager.GetTop() == modal, "Rebuild stole modal focus"); }
            finally { manager.Remove(modal.Id, destroy: true, announce: false); }
            Check(manager.FocusedWidget.Id == Id(2), "Modal return lost moved row");
            Focus(1, true); entries[1].isFavorite = false; Tick();
            Check(manager.FocusedWidget.Id == Id(2, true), "Favorite removal did not choose neighbor");
            entries[2].isFavorite = false; Tick();
            Check(manager.FocusedWidget.Root.Id == "trinkets" && !manager.FocusedWidget.Id.StartsWith("trinkets:favorite:"), "Last favorite did not return to tree");
            // Default actions dispatch the explicitly focused trinket; no real callbacks execute.
            Focus(0);
            int previousSounds = sounds;
            Enter(false);
            Check(actionGuid == entries[0].trinketData.Guid && favoriteGuid == null, "Enter action wrong");
            Check(sounds > previousSounds, "Enter queued no native select sound");
            actionGuid = null;
            previousSounds = sounds;
            Enter(true);
            Check(favoriteGuid == entries[0].trinketData.Guid && actionGuid == null, "Favorite also performed default action");
            Check(sounds > previousSounds, "Favorite queued no native select sound");
            int paid = entries.FindIndex(e => e.trinketData.TrinketCurrencyCost > 0);
            entries[paid].isUnlocked = false;
            typeof(TrinketsScreenVisual).GetField("lastCurrencyAmount", Fields).SetValue(visual, 0L);
            Focus(paid);
            actionGuid = null;
            Enter(false);
            Check(!actionButton.CanBeActivated() && actionGuid == null, "Unaffordable Unlock dispatched");
            var lockedCategory = (TreeItem)manager.Get("trinkets:locked");
            manager.SetFocus(lockedCategory);
            previousSounds = sounds;
            lockedCategory.Collapse(); lockedCategory.Expand();
            Check(sounds >= previousSounds + 2, "Category sounds depend on disabled Unlock button");
            // Initial focus preference with and without Favorites, using the actual Build path.
            foreach (var e in entries) e.isFavorite = false;
            Reopen();
            Check(!manager.FocusedWidget.Id.StartsWith("trinkets:favorite:"), "Empty Favorites got initial focus");
            entries[4].isFavorite = true;
            Reopen();
            Check(manager.FocusedWidget.Id == Id(4, true), "Nonempty Favorites did not get initial focus");
            return DevContext.Object("checks", checks, "trinkets", entries.Count, "initialFocus", oldFocus,
                "inventoryMutated", false, "actionsIntercepted", true, "nativeSoundEvents", sounds);

            void Reopen()
            {
                manager.Remove("trinkets", destroy: true, announce: false);
                adapter.GetField("_root", Statics).SetValue(null, null);
                adapter.GetField("_lastFocus", Statics).SetValue(null, null);
                Build();
            }
        }
        finally
        {
            harmonyType.GetMethod("UnpatchSelf").Invoke(harmony, null);
            visual.OnActionButtonPressed = oldAction; visual.OnFavoriteButtonSelected = oldFavorite; visual.OnCloseButtonPressed = oldClose;
            for (int i = 0; i < entries.Count; i++)
            { entries[i].isUnlocked = snapshot[i][0]; entries[i].isEquipped = snapshot[i][1]; entries[i].isFavorite = snapshot[i][2]; }
            typeof(TrinketsScreenVisual).GetField("lastCurrencyAmount", Fields).SetValue(visual, oldCurrency);
            // Restore native entry flags, UI grouping, and original focus even on assertion failure.
            Build(); Tick();
            if (manager.Get(oldFocus) != null) manager.SetFocus(oldFocus, announce: false);
        }
    }

    private static EntityHandle AppPlayer() => DevContext.App.GetNetworkRo().LocalEntityHandleInWorld;
    private static InputEvent Input(bool ctrl, InputPhase phase = InputPhase.Release)
    {
        var input = new InputEvent();
        typeof(InputEvent).GetProperty("Key").GetSetMethod(true).Invoke(input, new object[] { Key.Enter });
        typeof(InputEvent).GetProperty("Ctrl").GetSetMethod(true).Invoke(input, new object[] { ctrl });
        typeof(InputEvent).GetProperty("Phase").GetSetMethod(true).Invoke(input, new object[] { phase });
        return input;
    }
}
