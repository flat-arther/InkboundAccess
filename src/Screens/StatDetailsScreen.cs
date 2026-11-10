using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Events;
using InkboundAccess.Exploration;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;
using NativeScreen = ShinyShoe.StatDetailsScreen;
using Button = InkboundAccess.UI.Widgets.Button;

namespace InkboundAccess.Screens
{
    /// <summary>Native functional stats and explanations, grouped in the game's category order.</summary>
    [HarmonyPatch]
    internal static class StatDetailsScreen
    {
        private static NativeScreen _screen;
        private static StatDetailsScreenVisual _visual;
        private static MenuBarScreenVisual _menu;
        private static Panel _root;
        private static bool _pending;
        private static readonly Dictionary<Widget, (bool Hidden, bool Enabled)> States = new Dictionary<Widget, (bool, bool)>();

        internal static bool BlocksWorldInput => _screen != null && _screen.IsOpen()
            && _visual != null && _visual.IsVisible();
        private static bool Ready => BlocksWorldInput && _visual.IsInteractable();

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception error) { Plugin.Log.LogError($"[StatDetailsScreen] {error}"); }
        }

        internal static void Initialize()
        {
            ModInput.RegisterGameAction(new InputBinding
            {
                Id = "OpenPlayerStats", Key = Key.F2, Phase = InputPhase.Press, AllowRepeat = false, Description = "stats.open",
                When = e => _menu != null && _menu.IsVisible() && _menu.canReadInputs
                    && _menu.statDetailsButton.CanBeActivated(),
                Action = e => { e.Prevent(); Guard(() => GameButtons.Click(_menu.statDetailsButton)); },
            });
            GameViewScreen.Root.BindGameAction("OpenPlayerStats");
        }

        private static StatEntryUI Resolve(string guid) => _visual != null
            && _visual.guidToEntryMap.TryGetValue(guid, out var row) && row != null ? row : null;

        private static string Description(string guid)
        {
            var app = WorldModel.Application;
            if (app == null || !app.AssetLibrary.TryGetData<ShinyShoe.Ares.SharedSOs.StatData>(guid, out var data)) return "";
            var player = app.GetNetworkRo().LocalEntityHandleInWorld;
            var world = app.WorldClient.GetPredictedWorldStateRo();
            if (world == null || !world.GetUnitCombatDBRo().TryGetStatsRo(player, out var stats)) return "";
            using (UnitEntityLocalizationContext.GetFromPool(player, player, DamagePreviewType.None,
                app.AssetLibrary, world, out var context))
                return GameText.Format(data.DescriptionKey, context);
        }

        private static void Close()
        {
            if (Ready && !_pending && UIManager.Instance?.GetTop() == _root)
                _pending = GameButtons.Click(_visual.xButton);
        }

        private static void Build(NativeScreen screen, StatDetailsScreenVisual visual, NativeScreen.Components comps)
        {
            Shutdown();
            if (UIManager.Instance == null || visual.prefabPoolingHelper == null) return;
            _screen = screen;
            _visual = visual;
            GameText.Localization = comps.localizationRo;
            _root = new Panel("stats")
            {
                Layer = 50, Label = new Dynamic<string>(() => GameText.UI("UI_StatDetailsScreen_Stats")),
                Hidden = new Dynamic<bool>(() => !Ready),
            };
            var tree = _root.Add(new Tree("stats:tree"));
            foreach (var nativeCategory in visual.prefabPoolingHelper.GetCategoryInstancesRo())
            {
                var categoryData = nativeCategory.StatCategoryEntryData;
                if (categoryData == null || categoryData.OnlyShowInHud) continue;
                var category = tree.Add(new TreeItem("stats:category:" + categoryData.CategoryName)
                {
                    Label = new Dynamic<string>(() => TextUtil.StripRichText(categoryData.CategoryDisplayNameLocString.GetLocalizedString())),
                    Hidden = new Dynamic<bool>(() => nativeCategory == null || !nativeCategory.gameObject.activeSelf),
                });
                foreach (var stat in categoryData.GetStatDatas())
                {
                    string guid = stat.Guid;
                    var row = category.Add(new TreeItem("stats:stat:" + guid)
                    {
                        Label = new Dynamic<string>(() => Message.Join("\n", Message.Raw(GameText.Key(stat.NameKey)),
                            Message.Raw(GameText.Of(Resolve(guid)?.statValueLabelLocEvent))).Resolve()),
                        Description = new Dynamic<string>(() => Description(guid)),
                        Hidden = new Dynamic<bool>(() => Resolve(guid) == null || !Resolve(guid).gameObject.activeSelf),
                    });
                    row.SetFocusSound(() => { if (Ready) Resolve(guid)?.Button.PlayHoverAudio(); });
                    row.OnFocus.Subscribe(e =>
                    {
                        if (e.When != EventWhen.Before || !Ready) return;
                        Guard(() =>
                        {
                            if (e.Direction == FocusDirection.Enter && Resolve(guid) != null)
                                visual.OnStatHovered?.Invoke(guid, nativeCategory.TooltipPos);
                            else visual.OnStatUnhovered?.Invoke();
                        });
                    });
                }
                category.SetExpanded(true, silent: true);
            }
            var close = _root.Add(new Button("stats:close", () => Guard(Close))
            { Label = new Dynamic<string>(() => GameText.DialogOption("Close")) }.Mirror(visual.xButton));
            SettingsControls.BindClose(_root, close);
            // Use the remapped opening chord for toggling as well.
            _root.BindGameAction("OpenPlayerStats", e => { e.Prevent(); Guard(Close); }, "stats.close");
            UIManager.Instance.Add(_root);
        }

        internal static void Tick() => Guard(() =>
        {
            if (_root == null) return;
            if (_visual == null) { Shutdown(); return; }
            if (!Ready) _pending = false;
            // Dynamic labels read native updates without rebuilding or announcing background changes.
            UIManager.Instance?.Batch(() =>
            {
                foreach (var widget in _root.Walk())
                {
                    var state = (widget.IsHidden(), widget.IsEnabled());
                    if (States.TryGetValue(widget, out var old) && old == state) continue;
                    States[widget] = state;
                    widget.Refresh();
                }
            });
        });

        internal static void Shutdown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null; _screen = null; _visual = null; _pending = false;
            States.Clear();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(NativeScreen), nameof(NativeScreen.OnRegisterVisual))]
        private static void Register(NativeScreen __instance, StatDetailsScreenVisual visual, NativeScreen.Components comps)
            => Guard(() => Build(__instance, visual, comps));

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.MenuBarScreen), nameof(ShinyShoe.MenuBarScreen.OnRegisterVisual))]
        private static void RegisterMenu(MenuBarScreenVisual visual) => _menu = visual;

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        { if (ReferenceEquals(__instance, _visual)) Shutdown(); if (ReferenceEquals(__instance, _menu)) _menu = null; });
    }
}
