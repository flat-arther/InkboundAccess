using HarmonyLib;
using System.Collections.Generic;
using InkboundAccess.Input;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    /// <summary>The mode/region window opened by Settings and the main menu.</summary>
    [HarmonyPatch]
    public static class OfflineModalScreen
    {
        private static OfflineModalScreenVisual _visual;
        private static ListWidget _root;
        private static Dropdown _mode;
        private static SettingsControls.Choice _regions;
        private static bool _offline;
        private static readonly Dictionary<Widget, (bool Hidden, bool Enabled, string Label, string Value)> States =
            new Dictionary<Widget, (bool, bool, string, string)>();

        private static void Build(OfflineModalScreenVisual visual, bool offline)
        {
            if (UIManager.Instance == null) return;
            Teardown();
            _visual = visual;
            _offline = offline;
            _root = new ListWidget("offline")
            {
                Label = SettingsControls.Label("online_mode"), Layer = 70,
                TrapInput = true,
                Hidden = new Dynamic<bool>(() => !SettingsControls.Usable(visual)),
            };
            _mode = _root.Add(new Dropdown("offline:mode", new[]
            {
                new DropdownOption
                {
                    Id = "online", Value = false,
                    Label = new Dynamic<string>(() => GameText.Label(visual.onlineButton)),
                    Description = new Dynamic<string>(() => GameText.Of(visual.onlineDescLocEvent)),
                    Enabled = new Dynamic<bool>(() => !_offline || visual.onlineButton.CanBeActivated()),
                },
                new DropdownOption
                {
                    Id = "offline", Value = true,
                    Label = new Dynamic<string>(() => GameText.Label(visual.offlineButton)),
                    Enabled = new Dynamic<bool>(() => _offline || visual.offlineButton.CanBeActivated()),
                },
            })
            {
                Label = SettingsControls.Label("connection_mode"),
                Value = new Dynamic<string>(() => GameText.Label(_offline ? visual.offlineButton : visual.onlineButton)),
                ValueSetter = value =>
                {
                    if ((bool)value != _offline) Click((bool)value ? visual.offlineButton : visual.onlineButton);
                },
            });
            _mode.SetValue(_offline, silent: true);
            _regions = new SettingsControls.Choice("offline:region", "region", visual.regionsDropdown,
                i => visual.OnRegionOverrideSelected?.Invoke(visual.availableRegionKeys[i]),
                () => SettingsControls.Usable(visual));
            // Keep the requested two-control layout offline, where the native region selector is hidden.
            _regions.Widget.Hidden = false;
            _regions.Widget.Enabled = new Dynamic<bool>(() => !_offline && visual.regionsDropdown.CanBeActivated());
            _root.Add(_regions.Widget);
            _root.Bind(new InputBinding
            {
                Id = "Cancel", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
                Action = e => { e.Prevent(); Close(); },
            });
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
                if (!_mode.IsOpen) _mode.SetValue(_offline, silent: true);
                _regions.Sync();
                foreach (var widget in _root.Walk())
                {
                    var state = (widget.IsHidden(), widget.IsEnabled(), widget.GetLabel(), widget.GetValue());
                    if (States.TryGetValue(widget, out var previous) && previous == state) continue;
                    States[widget] = state;
                    widget.Refresh();
                }
                // Like Settings, state-only updates leave focus to the widgets. Restoring a
                // captured dropdown here silently enters options on Open, or reopens on Close.
            });
        }

        private static void Teardown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
            _mode = null;
            _regions = null;
            _visual = null;
            States.Clear();
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ShinyShoe.OfflineModalScreen), nameof(ShinyShoe.OfflineModalScreen.OnRegisterVisual))]
        private static void RegisterPostfix(OfflineModalScreenVisual visual, ShinyShoe.OfflineModalScreen.Components comps) =>
            SettingsControls.Guard("Mode register", () => Build(visual, comps.offline.IsOfflineMode()));

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ShinyShoe.OfflineModalScreen), nameof(ShinyShoe.OfflineModalScreen.UpdateInternalWithVisual))]
        private static void UpdatePostfix(OfflineModalScreenVisual visual, ShinyShoe.OfflineModalScreen.Components comps) => SettingsControls.Guard("Mode update", () =>
        {
            if (visual == _visual)
            {
                _offline = comps.offline.IsOfflineMode();
                Sync();
            }
        });

        internal static void VisualDestroyed(BaseScreenVisual visual)
        {
            if (ReferenceEquals(visual, _visual)) Teardown();
        }
    }
}
