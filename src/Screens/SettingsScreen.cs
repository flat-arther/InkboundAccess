using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.EcsEventSystem;
using Button = InkboundAccess.UI.Widgets.Button;

namespace InkboundAccess.Screens
{
    /// <summary>Settings: panel, tab control, and one settings list per supported page.</summary>
    [HarmonyPatch]
    public static class SettingsScreen
    {
        public const float Layer = 60;

        private static SettingsScreenVisual _visual;
        private static ShinyShoe.SettingsScreen.Components _comps;
        private static Panel _root;
        private static TabControl _tabs;
        private static readonly List<SettingsScreenVisual.ButtonToPageEntry> Pages = new List<SettingsScreenVisual.ButtonToPageEntry>();
        private static readonly List<SettingsControls.Choice> Choices = new List<SettingsControls.Choice>();
        private static readonly Dictionary<Widget, (bool Hidden, bool Enabled)> States = new Dictionary<Widget, (bool, bool)>();
        private static bool _syncing;
        private static bool _visible;

        private static void Build(SettingsScreenVisual visual, ShinyShoe.SettingsScreen.Components comps)
        {
            if (UIManager.Instance == null) return;
            Teardown();
            _visual = visual;
            _comps = comps;
            _root = new Panel("settings")
            {
                Label = SettingsControls.Label("title"), Layer = Layer,
                Hidden = new Dynamic<bool>(() => !SettingsControls.Usable(visual)),
            };
            _tabs = _root.Add(new TabControl("settings:tabs"));
            foreach (var entry in visual.buttonToPageEntries)
            {
                string id;
                if (entry.Page is DisplaySettingsPage) id = "display";
                else if (entry.Page is VolumeSettingsPage) id = "volume";
                else if (entry.Page is OtherSettingsPage) id = "other";
                else continue; // Native key bindings will be handled by the mod separately.

                Pages.Add(entry);
                var page = _tabs.AddPage(new TabPage("settings:" + id)
                {
                    Label = new Dynamic<string>(() => GameText.Label(entry.Button)),
                    // A page is inactive precisely when another tab is selected. Only the tab button's
                    // visibility belongs here, or every inactive page would disappear from the tab strip.
                    Hidden = new Dynamic<bool>(() => entry.Button == null || !entry.Button.gameObject.activeInHierarchy),
                    Enabled = new Dynamic<bool>(() => entry.Button != null && entry.Button.Button.IsInteractable()
                        && (entry.Button.State == GameUIButton.StateType.Enabled || entry.Button.State == GameUIButton.StateType.Activated)),
                });
                var list = page.Add(new ListWidget(page.Id + ":list"));
                // A tab selects its page on focus. Play the native hover before selection changes its
                // button state to Activated, exactly as hovering then clicking a different game tab does.
                var tab = _tabs.TabStrip.Children[_tabs.PageCount - 1];
                tab.Listen(tab.OnFocus, e =>
                {
                    if (e.When == EventWhen.Before && e.Direction == FocusDirection.Enter)
                        Run(() => { if (entry.Button.CanBeActivated()) entry.Button.PlayHoverAudio(); });
                }, priority: 1);
                if (entry.Page is DisplaySettingsPage display) BuildDisplay(list, display);
                else if (entry.Page is VolumeSettingsPage volume) BuildVolume(list, volume);
                else if (entry.Page is OtherSettingsPage other) BuildOther(list, other);
            }
            _tabs.Listen(_tabs.OnSelectionChanged, e =>
            {
                if (_syncing) return;
                Run(() =>
                {
                    // Run the same visual selection as the game's queued tab callback, synchronously so
                    // the new list's hidden/enabled predicates are valid before focus enters it.
                    var entry = Pages[e.Index];
                    entry.Button.PlaySelectAudio();
                    visual.SelectButtonPage(entry, comps);
                });
            });
            var close = _root.Add(new Button("settings:close", Close)
            {
                Label = SettingsControls.Label("close"),
            }.Mirror(visual.xButton));
            SettingsControls.BindClose(_root, close);
            Sync();
            UIManager.Instance.Add(_root);
        }

        private static void BuildDisplay(ListWidget list, DisplaySettingsPage page)
        {
            Choice(list, "mode", page.windowModeDropdown, i => page.OnWindowModeOptionChanged?.Invoke(page.fullscreenOptionsList[i].value));
            Choice(list, "resolution", page.windowResolutionDropdown, i => page.OnWindowResolutionChanged?.Invoke(page.currentResolutionsList[i]));
            Check(list, "vsync", page.vsyncCheckbox);
            var fps = Choice(list, "framerate", page.framerateDropdown, i => page.OnFramerateChanged?.Invoke(page.frameratesList[i]));
            fps.Description = new Dynamic<string>(() => SettingsControls.TextUnder(page.framerateDropdown.transform.parent.Find("Sub-Label")));
            Choice(list, "msaa", page.msaaDropdown, i => page.OnMsaaOptionChanged?.Invoke(page.msaaOptionsList[i].value));
        }

        private static void BuildVolume(ListWidget list, VolumeSettingsPage page)
        {
            Volume(list, "master", page.masterVolumeUI, VolumeSettingsPage.VolumeType.Master,
                () => _comps.preferences.GlobalVolumeRaw, () => _comps.preferences.GlobalVolumeEnabled);
            Volume(list, "music", page.bgmVolumeUI, VolumeSettingsPage.VolumeType.Bgm,
                () => _comps.preferences.BgmVolumeRaw, () => _comps.preferences.BgmVolumeEnabled);
            Volume(list, "effects", page.sfxVolumeUI, VolumeSettingsPage.VolumeType.Sfx,
                () => _comps.preferences.SfxVolumeRaw, () => _comps.preferences.SfxVolumeEnabled);
            Volume(list, "voice", page.voiceVolumeUI, VolumeSettingsPage.VolumeType.Voice,
                () => _comps.preferences.VoiceVolumeRaw, () => _comps.preferences.VoiceVolumeEnabled);
            Check(list, "mute_background", page.muteInBackgroundCheckbox);
        }

        private static void BuildOther(ListWidget list, OtherSettingsPage page)
        {
            Check(list, "screen_shake", page.screenShakeCheckbox);
            var details = Check(list, "combat_details", page.combatDetailsModeCheckbox);
            details.Description = new Dynamic<string>(() => GameText.Of(page.combatDetailsSubLabelLocEvent));
            Check(list, "proximity", page.keyboardProximityInteractionsCheckbox);
            var stats = Check(list, "stats_overlay", page.statsHudOverlayCheckbox);
            stats.Description = new Dynamic<string>(() => SettingsControls.TextUnder(page.statsHudOverlayCheckbox.transform.parent.Find("Sub-Label")));
            Check(list, "mana_warning", page.endTurnManaWarningCheckbox);
            list.Add(new Button("settings:online", () => Run(() => GameButtons.Click(page.onlineModeButton)))
            {
                Label = SettingsControls.Label("online_mode"),
                Value = new Dynamic<string>(() => GameText.Of(page.onlineModeLocEvent)),
            }.Mirror(page.onlineModeButton));
            var language = Choice(list, "language", page.languageDropdown,
                i => page.OnLanguageOptionChanged?.Invoke(_comps.localizationRo.AvailableLanguages[i].Identifier.Code));
            language.Description = new Dynamic<string>(() => page.languageDropdown.CanBeActivated()
                ? "" : GameText.UI("UI_Settings_Language_Locked"));
            list.Add(new Button("settings:delete", () => Run(() => GameButtons.Click(page.deleteButton)))
            {
                Label = new Dynamic<string>(() => GameText.Label(page.deleteButton)),
                Description = new Dynamic<string>(() => SettingsControls.TextUnder(page.deleteWhyDisabled)),
            }.Mirror(page.deleteButton));
        }

        private static Dropdown Choice(ListWidget list, string id, ArtemisDropdown game, Action<int> select)
        {
            var choice = new SettingsControls.Choice("settings:" + id, id, game, select,
                () => SettingsControls.Usable(_visual));
            Choices.Add(choice);
            return list.Add(choice.Widget);
        }

        private static Checkbox Check(ListWidget list, string id, CheckboxUI game) => list.Add(new Checkbox("settings:" + id)
        {
            Label = SettingsControls.Label(id), ValueGetter = () => game.IsChecked,
            ValueSetter = value => Run(() =>
            {
                if (!game.Button.CanBeActivated()) return;
                game.Button.PlaySelectAudio();
                game.Set(value);
                game.OnToggled?.Invoke(value);
            }),
        }.Mirror(game.Button));

        private static void Volume(ListWidget list, string id, VolumeRowUI game, VolumeSettingsPage.VolumeType type,
            Func<float> raw, Func<bool> enabled)
        {
            var slider = list.Add(new Slider("settings:" + id)
            {
                Label = SettingsControls.Label(id), Min = 0, Max = 100, Step = 1, PageStep = 10,
                ValueGetter = () => enabled() ? Math.Round(raw() * 100) : 0,
                FormatValue = value => Loc.T("settings.percent", new { value }),
                ValueSetter = value => Run(() =>
                {
                    if (!game.Slider.CanBeActivated()) return;
                    var prefs = _comps.preferences;
                    float volume = (float)(value / 100);
                    // Cache the visual value too: VolumeSettingsPage.Update must not send stale values back.
                    game.Slider.Slider.value = volume;
                    game.UpdateVolumeSlider();
                    // Use the game's slider event on every mod adjustment, then advance its audio
                    // baseline so GameUISlider.Update cannot play a second, threshold-based tick.
                    game.Slider.lastNormalizedValue = game.Slider.Slider.normalizedValue;
                    game.Slider._appBinding?.SendEvent(EventPlaySound.Create(game.Slider.sliderIncrementOneshot));
                    _visual.Volume_OnVolumeChanged?.Invoke(
                        type == VolumeSettingsPage.VolumeType.Master ? volume : prefs.GlobalVolumeRaw,
                        type == VolumeSettingsPage.VolumeType.Bgm ? volume : prefs.BgmVolumeRaw,
                        type == VolumeSettingsPage.VolumeType.Sfx ? volume : prefs.SfxVolumeRaw,
                        type == VolumeSettingsPage.VolumeType.Voice ? volume : prefs.VoiceVolumeRaw);
                    // A saved native mute must not make End (or increasing the slider) ineffective.
                    if (value > 0 && !enabled()) _visual.Volume_OnToggleMute?.Invoke(type);
                }),
            }.Mirror(game.Slider));
            // Native slider focus is silent; adjustment sounds are emitted by the setter above.
            slider.SetFocusSound(null);
        }

        private static void Close() => Run(() => GameButtons.Click(_visual.xButton));
        private static void Run(Action action)
        {
            if (SettingsControls.Usable(_visual)) SettingsControls.Guard("Settings action", action);
        }

        private static void Sync()
        {
            var manager = UIManager.Instance;
            if (_visual == null || _root == null || _root.Destroyed || _syncing || manager == null) return;
            _syncing = true;
            try
            {
                manager.Batch(() =>
                {
                    bool visible = _visual.IsVisible();
                    if (visible && !_visible) SettingsControls.ResetFocus(_root, _tabs);
                    _visible = visible;
                    for (int i = 0; i < Pages.Count; i++)
                        if (Pages[i].Page.gameObject.activeSelf && _tabs.ActiveIndex != i) _tabs.SetActivePage(i, focus: false);
                    foreach (var choice in Choices) choice.Sync();
                    foreach (var stale in States.Keys.Where(w => w.Destroyed).ToArray()) States.Remove(stale);
                    foreach (var widget in _root.Walk())
                    {
                        var state = (widget.IsHidden(), widget.IsEnabled());
                        if (!States.TryGetValue(widget, out var old) || old != state)
                        {
                            States[widget] = state;
                            widget.Refresh();
                        }
                    }
                });
            }
            finally { _syncing = false; }
        }

        private static void Teardown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
            _tabs = null;
            _visual = null;
            _comps = null;
            _visible = false;
            Pages.Clear();
            Choices.Clear();
            States.Clear();
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ShinyShoe.SettingsScreen), nameof(ShinyShoe.SettingsScreen.OnRegisterVisual))]
        private static void RegisterPostfix(SettingsScreenVisual visual, ShinyShoe.SettingsScreen.Components comps) =>
            SettingsControls.Guard("Register", () => Build(visual, comps));

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ShinyShoe.SettingsScreen), nameof(ShinyShoe.SettingsScreen.UpdateInternalWithVisual))]
        private static void UpdatePostfix(SettingsScreenVisual visual) => SettingsControls.Guard("Update", () =>
        {
            if (visual == _visual) Sync();
        });

        [HarmonyPostfix]
        [HarmonyPatch(typeof(SettingsScreenVisual), nameof(SettingsScreenVisual.SelectButtonPage))]
        private static void SelectPostfix(SettingsScreenVisual __instance) => SettingsControls.Guard("Select page", () =>
        {
            if (__instance == _visual) Sync();
        });

        internal static void VisualDestroyed(BaseScreenVisual visual)
        {
            if (ReferenceEquals(visual, _visual)) Teardown();
        }

        internal static void VisualVisibilityChanged(BaseScreenVisual visual)
        {
            if (ReferenceEquals(visual, _visual)) Sync();
        }
    }
}
