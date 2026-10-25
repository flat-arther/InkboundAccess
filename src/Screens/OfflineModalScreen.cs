using HarmonyLib;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using Button = InkboundAccess.UI.Widgets.Button;

namespace InkboundAccess.Screens
{
    /// <summary>The mode/region window opened by Settings and the main menu.</summary>
    [HarmonyPatch]
    public static class OfflineModalScreen
    {
        private static OfflineModalScreenVisual _visual;
        private static Panel _root;
        private static SettingsControls.Choice _regions;

        private static void Build(OfflineModalScreenVisual visual)
        {
            if (UIManager.Instance == null) return;
            Teardown();
            _visual = visual;
            _root = new Panel("offline")
            {
                Label = SettingsControls.Label("online_mode"), Layer = 70,
                Hidden = new Dynamic<bool>(() => !SettingsControls.Usable(visual)),
            };
            _root.Add(new Button("offline:online", () => Click(visual.onlineButton))
            {
                Label = new Dynamic<string>(() => GameText.Label(visual.onlineButton)),
                Description = new Dynamic<string>(() => GameText.Of(visual.onlineDescLocEvent)),
            }.Mirror(visual.onlineButton));
            _regions = new SettingsControls.Choice("offline:region", "region", visual.regionsDropdown,
                i => visual.OnRegionOverrideSelected?.Invoke(visual.availableRegionKeys[i]),
                () => SettingsControls.Usable(visual));
            _root.Add(_regions.Widget);
            _root.Add(new Button("offline:offline", () => Click(visual.offlineButton))
            {
                Label = new Dynamic<string>(() => GameText.Label(visual.offlineButton)),
            }.Mirror(visual.offlineButton));
            var close = _root.Add(new Button("offline:close", Close)
            {
                Label = SettingsControls.Label("close"),
            }.Mirror(visual.xButton));
            SettingsControls.BindClose(_root, close);
            UIManager.Instance.Add(_root);
        }

        private static void Click(GameUIButton button)
        {
            if (SettingsControls.Usable(_visual)) SettingsControls.Guard("Mode action", () => GameButtons.Click(button));
        }

        private static void Close() => Click(_visual?.xButton);

        private static void Sync()
        {
            var manager = UIManager.Instance;
            if (_visual == null || _root == null || _root.Destroyed || manager == null) return;
            manager.Batch(() =>
            {
                _regions.Sync();
                // This small window may change availability when the game opens or blocks it.
                foreach (var widget in _root.Walk()) widget.Refresh();
            });
        }

        private static void Teardown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
            _regions = null;
            _visual = null;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ShinyShoe.OfflineModalScreen), nameof(ShinyShoe.OfflineModalScreen.OnRegisterVisual))]
        private static void RegisterPostfix(OfflineModalScreenVisual visual) =>
            SettingsControls.Guard("Mode register", () => Build(visual));

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ShinyShoe.OfflineModalScreen), nameof(ShinyShoe.OfflineModalScreen.UpdateInternalWithVisual))]
        private static void UpdatePostfix(OfflineModalScreenVisual visual) => SettingsControls.Guard("Mode update", () =>
        {
            if (visual == _visual) Sync();
        });

        internal static void VisualDestroyed(BaseScreenVisual visual)
        {
            if (ReferenceEquals(visual, _visual)) Teardown();
        }
    }
}
