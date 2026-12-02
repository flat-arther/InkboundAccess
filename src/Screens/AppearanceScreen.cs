using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.Networking;
using ShinyShoe.EcsEventSystem;
using UnityEngine;
using UnityEngine.InputSystem;
using Button = InkboundAccess.UI.Widgets.Button;
using Slider = InkboundAccess.UI.Widgets.Slider;
using Tree = InkboundAccess.UI.Widgets.Tree;
using InputBinding = InkboundAccess.Input.InputBinding;
using EquipmentData = ShinyShoe.Ares.SharedSOs.EquipmentData;
using DecalData = ShinyShoe.Ares.SharedSOs.CharacterFaceDecalData;
using PanelType = ShinyShoe.CharacterCustomizationScreenVisual.PanelType;

namespace InkboundAccess.Screens
{
    [HarmonyPatch]
    internal static class AppearanceScreen
    {
        private static CharacterCustomizationScreen _screen;
        private static CharacterCustomizationScreenVisual _visual;
        private static ShinyShoe.SharedDataLoader.AssetLibrary _assets;
        private static ShinyShoe.Ares.SharedSOs.GlobalGameData _global;
        private static Panel _root;
        private static TabControl _tabs;
        private static Dropdown _presets, _skin, _hair, _layers, _design;
        private static readonly List<Action> SyncControls = new List<Action>();
        private static readonly List<Preset> Presets = new List<Preset>();
        private static bool _syncing;
        private static int _presetHash;
        private static string _presetId;
        private static CharacterDecalsPanel Paint => _visual.decalsPanel;
        private static bool Usable => _visual != null && _visual.IsVisible() && _visual.IsInteractable();
        private static bool HasPaint => Current?.decalData != null;
        private static CharacterDecalsPanel.DecalSetting Current => _visual != null && Paint.currentNavIndex >= 0 && Paint.currentNavIndex < Paint.decalSettings.Count ? Paint.decalSettings[Paint.currentNavIndex] : null;
        private static bool Eyes => Current?.decalData?.DecalType == ShinyShoe.Ares.SharedSOs.CharacterFaceDecalType.Eyes;
        private static readonly Dictionary<string, string> NativeLabels = new Dictionary<string, string>
        {
            ["preset"] = "UI_CharacterCustomizationScreen_PresetsHeader",
            ["skin"] = "UI_CharacterCustomizationScreen_SkinOption",
            ["skin_tone"] = "UI_CharacterCustomizationScreen_SkinHeader",
            ["hair"] = "UI_CharacterCustomizationScreen_HairOption",
            ["hairstyle"] = "UI_CharacterCustomizationScreen_HairStyleHeader",
            ["primary"] = "UI_CharacterCustomizationScreen_PrimaryColor",
            ["accent"] = "UI_CharacterCustomizationScreen_AccentColor",
            ["paint"] = "UI_CharacterCustomizationScreen_FacePaint",
        };
        private static Dynamic<string> Label(string key) => new Dynamic<string>(() =>
            key == "close" ? GameText.DialogOption("Close") : NativeLabels.TryGetValue(key, out var native) ? GameText.UI(native) : Loc.T("appearance." + key));

        private static void Guard(string name, Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[Appearance] {name}: {e}"); }
        }

        // Native getters cache their values in Update. Flush before selecting another layer, checking dirty
        // state or saving, and after a write, so two actions in one frame cannot lose an edit.
        private static void Flush() { if (_visual != null) _visual.Update(); }
        private static void Run(Action action) => Guard("action", () =>
        {
            if (!Usable) return;
            Flush();
            action();
            Flush();
            Sync();
            _root?.Refresh();
        });

        private static void FocusSound(Widget widget, Func<GameUIButton> button) => widget.SetFocusSound(() =>
        {
            Guard("focus sound", () => { if (Usable && widget.IsEnabled()) button()?.PlayHoverAudio(); });
        });

        private static void SelectSound(Func<GameUIButton> button) => Guard("select sound", () =>
        {
            if (Usable) button()?.PlaySelectAudio();
        });

        private static Dropdown Choice(string id, string label, IEnumerable<DropdownOption> options, Action<object> setter,
            Func<GameUIButton> button, Func<object, GameUIButton> optionButton)
        {
            var choice = new Dropdown("appearance:" + id, options) { Label = Label(label), ValueSetter = value => Run(() => setter(value)) };
            FocusSound(choice, button);
            choice.OnOpened.Subscribe(e => { if (e.When == EventWhen.Before) SelectSound(button); });
            for (int i = 0; i < choice.List.Children.Count; i++)
            {
                var value = choice.Options[i].Value;
                var row = choice.List.Children[i];
                FocusSound(row, () => optionButton(value));
                row.OnActivation.Subscribe(e => { if (e.When == EventWhen.Before) SelectSound(() => optionButton(value)); }, priority: 1);
            }
            return choice;
        }

        private static DropdownOption Option(string id, Func<string> label, object value) => new DropdownOption
        {
            Id = id, Label = new Dynamic<string>(label), Value = value,
        };

        private static void Build()
        {
            var v = _visual;
            _root = new Panel("appearance") { Label = Label("title"), Layer = 50, Hidden = new Dynamic<bool>(() => !Usable) };
            ReadPresets();
            _presets = Choice("presets", "preset", Presets.Select((p, i) =>
            {
                var option = Option(i.ToString(), () => p.Label(), i);
                option.Description = new Dynamic<string>(() => p.PaintDescription());
                return option;
            }), value =>
            {
                int i = (int)value;
                ApplyPreset(Presets[i]);
                Flush();
                _presetId = i.ToString();
                _presetHash = v.GetVerifyHash();
            }, () => v.presetsButton.GetGameUIButton(), value => v.presetsPanel.presetDefinitions[(int)value].GetInventoryItemUI().GetGameUIButton());
            _presets.Value = new Dynamic<string>(() => _presetId == null ? Loc.T("appearance.custom") : Presets[int.Parse(_presetId)].Label());
            _presets.Description = Label("preset_help");
            _root.Add(_presets);
            _tabs = new TabControl("appearance:tabs");
            var skin = _tabs.AddPage(Label("skin"));
            var skinList = skin.Add(new Tree("appearance:skin:options"));
            var tones = v.skinPanel.skinToneButtons;
            _skin = Choice("skin:tones", "skin_tone", tones.Select((t, i) => Option(i.ToString(), () => Loc.T("appearance.swatch", new
            {
                color = AppearanceColors.Describe(t.GetColor()), number = tones.IndexOf(t) + 1,
                group = Loc.T(tones.IndexOf(t) < v.skinPanel.skinToneVisualData.NaturalSkinTones.Count ? "appearance.natural" : "appearance.fantasy"),
            }), i)), value => v.SetSkinColor(tones[(int)value].GetColor()), () => v.skinButton.GetGameUIButton(), value => tones[(int)value].GetButton());
            _skin.Value = new Dynamic<string>(() => tones.Any(t => AppearanceColors.Hex(t.GetColor()) == AppearanceColors.Hex(v.GetSkinColor()))
                ? AppearanceColors.Describe(v.GetSkinColor()) : Loc.T("appearance.custom_color", new { color = AppearanceColors.Describe(v.GetSkinColor()) }));
            skinList.Add(_skin);
            AddColor(skinList, "skin:color", v.skinPanel.colorPreviewArea);

            var hair = _tabs.AddPage(Label("hair"));
            var hairList = hair.Add(new Tree("appearance:hair:options"));
            var hairButtons = v.hairPanel.hairButtons.Where(b => b.gameObject.activeSelf).ToList();
            _hair = Choice("hair:style", "hairstyle", hairButtons.Select((b, i) =>
            {
                var option = Option(i.ToString(), () => HairName(b.ItemData as EquipmentData), i);
                option.Description = new Dynamic<string>(() => AppearanceDescription.HairStyle(b.ItemData as EquipmentData));
                return option;
            }), value =>
                v.OnHairButtonSelected(hairButtons[(int)value]), () => v.hairButton.GetGameUIButton(), value => hairButtons[(int)value].GetGameUIButton());
            _hair.Description = new Dynamic<string>(() => AppearanceDescription.HairStyle(v.GetHair()));
            hairList.Add(_hair);
            ColorMenu(hairList, "hair:primary", "primary", v.hairPanel.hairColorPreviewArea);
            ColorMenu(hairList, "hair:accent", "accent", v.hairPanel.accentColorPreviewArea);

            var decals = _tabs.AddPage(Label("paint"));
            var paintList = decals.Add(new Tree("appearance:paint:options"));
            _layers = Choice("paint:layer", "layer", Paint.decalSettings.Select((s, i) => Option(i.ToString(), () => LayerLabel(i), i)), value => Paint.OnDecalNavButtonSelected((int)value),
                () => Paint.decalNavButtons[Paint.currentNavIndex].Autoplay_MainButton, value => Paint.decalNavButtons[(int)value].Autoplay_MainButton);
            _layers.Description = Label("layer_help");
            paintList.Add(_layers);
            var designs = Paint.decalDesignButtons.Where(b => b.gameObject.activeSelf).ToList();
            _design = Choice("paint:design", "design", designs.Select((b, i) =>
            {
                var option = Option(i.ToString(), () => DesignName(b.DecalData), i);
                option.Description = new Dynamic<string>(() => DesignDescription(b.DecalData));
                return option;
            }), value => Paint.SetDecalDataForActiveSelection(designs[(int)value].DecalData),
                () => (Paint.activeDecalButton ?? designs[0]).GetGameUIButton(), value => designs[(int)value].GetGameUIButton());
            _design.Description = new Dynamic<string>(() => DesignDescription(Current?.decalData));
            paintList.Add(_design);
            var colorMenu = ColorMenu(paintList, "paint:color", "paint_color", Paint.colorPreviewArea);
            // The menu stays expandable; its editors are unavailable without paint.
            foreach (var editor in colorMenu.Children) editor.Enabled = new Dynamic<bool>(() => HasPaint);
            AddPaintSlider(paintList, "horizontal", () => Eyes ? Loc.T("appearance.eye_spacing") : Loc.T("appearance.horizontal"), Paint.widthSlider,
                Percent,
                () => Loc.T(Eyes ? "appearance.spacing_help" : "appearance.horizontal_help"));
            AddPaintSlider(paintList, "vertical", () => Loc.T("appearance.vertical"), Paint.heightSlider,
                Percent, () => Loc.T("appearance.vertical_help"));
            AddPaintSlider(paintList, "size", () => Loc.T("appearance.size"), Paint.scaleSlider,
                value => Loc.T(value == 100 ? "appearance.size_default" : "appearance.percent", new { value }), () => Loc.T("appearance.size_help"));
            AddPaintSlider(paintList, "rotation", () => Loc.T("appearance.rotation"), Paint.rotationSlider,
                Rotation, () => Loc.T("appearance.rotation_help"));
            AddMove(paintList, 1);
            AddMove(paintList, -1);

            var tabButtons = new[] { v.skinButton.GetGameUIButton(), v.hairButton.GetGameUIButton(), v.decalsButton.GetGameUIButton() };
            for (int i = 0; i < tabButtons.Length; i++)
            {
                var native = tabButtons[i];
                var tab = _tabs.TabStrip.Children[i];
                tab.OnFocus.Subscribe(e =>
                {
                    if (e.When == EventWhen.Before && e.Direction == FocusDirection.Enter)
                        Guard("tab focus sound", native.PlayHoverAudio);
                }, priority: 1);
            }
            _tabs.OnSelectionChanged.Subscribe(e =>
            {
                Run(() =>
                {
                    int layer = Paint.currentNavIndex;
                    tabButtons[e.Index].PlaySelectAudio();
                    v.SetPanel((PanelType)(e.Index + 1));
                    if (e.Index == 2 && layer >= 0) Paint.OnDecalNavButtonSelected(layer);
                });
            });
            _root.Add(_tabs);
            _root.Add(new Button("appearance:confirm", () => Run(() => GameButtons.Click(v.confirmButton))) { Label = new Dynamic<string>(() => GameText.Label(v.confirmButton)) }.Mirror(v.confirmButton));
            _root.Add(new Button("appearance:change-name", () => Run(() => GameButtons.Click(v.nameChangeButton))) { Label = new Dynamic<string>(() => GameText.Label(v.nameChangeButton)) }.Mirror(v.nameChangeButton));
            _root.Add(new StaticText("appearance:summary") { Label = Label("summary"), Value = new Dynamic<string>(Summary) });
            _root.Bind(new InputBinding
            {
                Id = "Cancel", Key = Key.Escape, Phase = Input.InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
                Action = e => { e.Prevent(); Run(() => GameButtons.Click(v.xButton)); },
            });
            SyncControls.Add(() =>
            {
                if (!_presets.IsOpen) { if (_presetId == null) _presets.ClearSelection(true); else _presets.SetSelected(_presetId, true); }
                if (!_skin.IsOpen)
                {
                    int index = tones.FindIndex(t => AppearanceColors.Hex(t.GetColor()) == AppearanceColors.Hex(v.GetSkinColor()));
                    if (index < 0) _skin.ClearSelection(true); else _skin.SetSelectedIndex(index, true);
                }
                if (!_hair.IsOpen) _hair.SetSelectedIndex(Math.Max(0, hairButtons.FindIndex(b => b.ItemData == v.GetHair())), true);
                if (!_layers.IsOpen) _layers.SetSelectedIndex(Paint.currentNavIndex, true);
                if (!_design.IsOpen) _design.SetSelectedIndex(Math.Max(0, designs.FindIndex(b => b.DecalData == Current?.decalData)), true);
            });
            v.SetPanel(PanelType.Skin);
            Flush();
            ScreenLifecycle.Track(v, _root);
            UIManager.Instance.Add(_root);
            Sync();
        }

        private static TreeItem ColorMenu(Tree parent, string id, string label, ColorPreviewArea area)
        {
            var menu = new TreeItem("appearance:" + id)
            {
                Label = Label(label),
                Description = new Dynamic<string>(() => Loc.T("appearance.color_tooltip", new { color = AppearanceColors.Describe(ReadColor(area)) })),
            };
            FocusSound(menu, () => area.RSlider);
            menu.OnExpanded.Subscribe(e => SelectSound(() => area.RSlider));
            menu.OnCollapsed.Subscribe(e => SelectSound(() => area.RSlider));
            AddColor(menu, id, area);
            parent.Add(menu);
            return menu;
        }

        private static void AddColor(Container parent, string id, ColorPreviewArea area)
        {
            var channels = new[] { area.RSlider, area.GSlider, area.BSlider };
            var names = new[] { "red", "green", "blue" };
            for (int i = 0; i < channels.Length; i++)
            {
                var native = channels[i];
                var slider = new Slider("appearance:" + id + ":" + names[i])
                {
                    Label = Label(names[i]), Min = 0, Max = 255, Step = 1, PageStep = 10,
                    ValueGetter = () => native.Slider.value,
                    ValueSetter = value => Run(() => SetSlider(native, value)),
                    FormatValue = value => Loc.T("appearance.channel_value", new { value }),
                    Description = new Dynamic<string>(() => Loc.T("appearance.current_color", new { color = AppearanceColors.Describe(ReadColor(area)) })),
                };
                FocusSound(slider, () => native);
                parent.Add(slider);
            }
            int limit = area.HexInputField.inputField.InputField.characterLimit;
            var hex = new EditBox("appearance:" + id + ":hex")
            {
                Label = Label("hex"), Multiline = false, Description = Label("hex_help"),
                MaxCharacters = limit > 0 ? (int?)limit : null,
            };
            hex.CommitValidator = text => AppearanceColors.TryHex(text, out _) ? null : Loc.T("appearance.hex_invalid");
            FocusSound(hex, () => area.HexInputField.Button);
            hex.OnInput.Subscribe(e =>
            {
                if (e.Phase == Input.InputPhase.Press && !e.IsRepeat && ((e.Key == Key.Enter && !hex.IsEditing) || (e.Key == Key.Escape && hex.IsEditing)))
                    SelectSound(() => area.HexInputField.Button);
            });
            hex.OnValueChange.Subscribe(e =>
            {
                if (e.When == EventWhen.Before) SelectSound(() => area.HexInputField.Button);
                if (e.When != EventWhen.After) return;
                Run(() => { if (AppearanceColors.TryHex((string)e.Value, out var color)) area.SetColor(color); });
                hex.Announce(SpeechElement.Description);
            });
            hex.Description = new Dynamic<string>(() => Loc.T("appearance.hex_description", new { color = AppearanceColors.Describe(ReadColor(area)) }));
            parent.Add(hex);
            SyncControls.Add(() =>
            {
                string value = AppearanceColors.Hex(ReadColor(area));
                if (!hex.IsEditing && hex.Text != value) hex.SetText(value);
            });
        }

        private static Color ReadColor(ColorPreviewArea area) => new Color(
            area.RSlider.Slider.value / 255f, area.GSlider.Slider.value / 255f, area.BSlider.Slider.value / 255f);

        private static void AddPaintSlider(Tree list, string id, Func<string> label, GameUISlider native, Func<double, string> format, Func<string> help)
        {
            var slider = list.Add(new Slider("appearance:paint:" + id)
            {
                Label = new Dynamic<string>(label), Description = new Dynamic<string>(help),
                Enabled = new Dynamic<bool>(() => HasPaint),
                RangeGetter = () => (native.Slider.minValue, native.Slider.maxValue),
                Step = 1, PageStep = 10, ValueGetter = () => native.Slider.value,
                ValueSetter = value => Run(() => SetSlider(native, value)), FormatValue = format,
            });
            FocusSound(slider, () => native);
        }

        private static void SetSlider(GameUISlider native, double value)
        {
            native.Slider.value = (float)value;
            native.lastNormalizedValue = native.Slider.normalizedValue;
            native._appBinding?.SendEvent(EventPlaySound.Create(native.sliderIncrementOneshot));
        }

        private static void AddMove(Tree list, int delta)
        {
            var button = new Button("appearance:paint:move:" + delta)
            {
                Label = Label(delta > 0 ? "bring_forward" : "send_backward"),
                Enabled = new Dynamic<bool>(() => HasPaint && Paint.currentNavIndex + delta >= 0 && Paint.currentNavIndex + delta < Paint.decalSettings.Count),
                Description = new Dynamic<string>(() => MoveDescription(delta)),
            };
            Func<GameUIButton> native = () => delta > 0 ? Paint.decalNavButtons[Paint.currentNavIndex].leftNavButton : Paint.decalNavButtons[Paint.currentNavIndex].rightNavButton;
            FocusSound(button, native);
            button.OnActivation.Subscribe(e =>
            {
                if (e.When != EventWhen.After) return;
                Run(() => { native()?.PlaySelectAudio(); Paint.MoveCurrentDecal(delta); });
                _layers.Announce(SpeechElement.Value);
            });
            list.Add(button);
        }

        private static string MoveDescription(int delta)
        {
            int index = Paint.currentNavIndex + delta;
            if (index < 0 || index >= Paint.decalSettings.Count) return Loc.T(delta > 0 ? "appearance.at_front" : "appearance.at_back");
            return Loc.T("appearance.move_help", new
            {
                design = DesignName(Current?.decalData), direction = Loc.T(delta > 0 ? "appearance.in_front" : "appearance.behind"),
                other = DesignName(Paint.decalSettings[index].decalData),
            });
        }

        private static string LayerLabel(int index)
        {
            var layers = Paint.decalSettings;
            var label = Loc.T("appearance.layer_value", new { number = index + 1, count = layers.Count, design = DesignName(layers[index].decalData) });
            return index == 0 || index == layers.Count - 1 ? Loc.T("appearance.layer_edge", new { layer = label,
                order = Loc.T(index == 0 ? "appearance.backmost" : "appearance.frontmost") }) : label;
        }

        private static string HairName(EquipmentData data) => data == null ? Loc.T("appearance.bald") : GameText.Key(data.NameKey);

        private static string DesignName(DecalData data)
        {
            if (data == null) return Loc.T("appearance.none");
            var name = GameText.Key(data.NameKey);
            if (!string.IsNullOrWhiteSpace(name)) return name;
            // Use stable IDs for the fallback labels of designs with missing native names.
            switch (data.Guid)
            {
                case "4sBkjajl": return Loc.T("appearance.design.round_brush_eyes");
                case "GqzCIbKF": return Loc.T("appearance.design.flame");
                case "BNeeDQI9": return Loc.T("appearance.design.brush_stroke");
                case "rOBmzLxN": return Loc.T("appearance.design.inverted_triangle");
                case "amgv33U0": return Loc.T("appearance.design.fleur_de_lis");
                case "Yvn2hbUj": return Loc.T("appearance.design.respirator");
            }
            return Loc.T("appearance.unknown_design");
        }
        private static string DesignDescription(DecalData data)
        {
            if (data == null) return "";
            string key = "appearance.design_description." + data.Guid;
            return Loc.Has(key) ? Loc.T(key) : "";
        }
        private static string Percent(double value) => Loc.T("appearance.percent", new { value });
        private static string Rotation(double value) => Loc.T(value == 0 || value == 360 ? "appearance.upright" : value == 180 ? "appearance.upside_down" : "appearance.degrees", new { value });
        private static string Summary() => AppearanceDescription.Describe(GameText.Of(_visual.playerDisplayNameLabel),
            _visual.GetSkinColor(), _visual.GetHair(), _visual.GetHairMainColor(), _visual.GetHairAccentColor(),
            _visual.GetFaceDecals(), _assets);

        private static void Sync()
        {
            if (_root == null || _syncing) return;
            _syncing = true;
            try
            {
                if (_presetId != null && _visual.GetVerifyHash() != _presetHash) _presetId = null;
                foreach (var sync in SyncControls) sync();
            }
            finally { _syncing = false; }
        }

        // Presets use the game's serialized data, parsed with our own JSON reader. Calling the native preset
        // button would invoke Newtonsoft.Json, which is incompatible with this install's unstripped BCL.
        private sealed class Preset
        {
            internal int Number;
            internal Color Skin, Primary, Accent;
            internal EquipmentData Hair;
            internal List<CharacterFaceDecalPlacement> Decals = new List<CharacterFaceDecalPlacement>();
            internal string Label() => Loc.T("appearance.preset_value", new { number = Number, skin = AppearanceColors.Describe(Skin), hair = HairName(Hair), primary = AppearanceColors.Describe(Primary), accent = AppearanceColors.Describe(Accent), count = Decals.Count });
            internal string PaintDescription() => Loc.T("appearance.preset_paint", new
            {
                designs = Decals.Count == 0 ? Loc.T("appearance.no_paint") : string.Join("; ", Decals.Select(d =>
                    Loc.T("appearance.design_color", new
                    {
                        design = _assets.TryGetData<DecalData>(d.DataId, out var data, expectToFind: false) ? DesignName(data) : Loc.T("appearance.unknown_design"),
                        color = AppearanceColors.Describe(d.DecalTint.ToColor()),
                    }))),
            });
        }
        private static object Field(object obj, string key) => obj is Dictionary<string, object> map && map.TryGetValue(key, out var value) ? value : null;
        private static int Number(object obj, string key, int fallback = 0) => Field(obj, key) is double value ? (int)value : fallback;
        private static IEnumerable<object> Array(object value) => value as List<object> ?? Enumerable.Empty<object>();
        private static Color RawColor(object obj, Color fallback) => obj == null ? fallback : new Color(Number(obj, "r") / 4096f, Number(obj, "g") / 4096f, Number(obj, "b") / 4096f);

        private static void ReadPresets()
        {
            var global = _global;
            foreach (var definition in _visual.presetsPanel.presetDefinitions)
            {
                var json = Json.Parse(definition.GetJson());
                var colors = Array(Field(json, "chc")).ToList();
                var preset = new Preset
                {
                    Number = Presets.Count + 1,
                    Skin = RawColor(Field(json, "cbc"), global.GetDefaultCharacterBodyTint().ToColor()),
                    Primary = colors.Count == 2 ? RawColor(colors[0], Color.white) : global.GetDefaultCharacterPrimaryHairTint().ToColor(),
                    Accent = colors.Count == 2 ? RawColor(colors[1], Color.white) : global.GetDefaultCharacterSecondaryHairTint().ToColor(),
                };
                foreach (var item in Array(Field(json, "inv")))
                    foreach (var equipment in Array(Field(Field(item, "equ"), "eqp")))
                        if (Field(equipment, "id") is string id && _assets.TryGetData<EquipmentData>(id, out var data, expectToFind: false) && data.EquipmentType == EquipmentType.Hair) preset.Hair = data;
                foreach (var decal in Array(Field(json, "cfd")))
                {
                    var tint = Field(decal, "dt");
                    preset.Decals.Add(CharacterFaceDecalPlacement.FromCharacterFaceDecalRaw(new CharacterFaceDecalRaw(
                        Field(decal, "id") as string ?? "", Number(decal, "px"), Number(decal, "py"), Number(decal, "r"), Number(decal, "s"),
                        tint == null ? null : new FixColor3Raw(Number(tint, "r"), Number(tint, "g"), Number(tint, "b")),
                        Field(decal, "ed") is bool mirrored && mirrored, Number(decal, "in"))));
                }
                CharacterFaceDecalHelper.ConvertDecalPlacementsToUI(preset.Decals, _assets);
                Presets.Add(preset);
            }
        }

        private static void ApplyPreset(Preset preset)
        {
            _visual.SetSkinColor(preset.Skin);
            _visual.SetHair(preset.Hair);
            _visual.CharacterPreview.SetHairOverride(preset.Hair);
            _visual.SetHairMainColor(preset.Primary);
            _visual.SetHairAccentColor(preset.Accent);
            _visual.SetFaceDecals(preset.Decals, _assets);
        }

        private static void Teardown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(true);
            _root = null; _visual = null; _screen = null; _assets = null; _global = null; _tabs = null;
            _presetId = null; SyncControls.Clear(); Presets.Clear();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(CharacterCustomizationScreen), nameof(CharacterCustomizationScreen.OnRegisterVisual))]
        internal static void Register(CharacterCustomizationScreen __instance, CharacterCustomizationScreenVisual visual, CharacterCustomizationScreen.Components comps) => Guard("register", () =>
        {
            Teardown(); _screen = __instance; _visual = visual; _assets = comps.assetLibrary; _global = comps.globalGameData; GameText.Localization = comps.localizationRo;
            ScreenLifecycle.Schedule(NativeRefresh);
        });

        internal static void NativeRefresh() => Guard("native update", () =>
        {
            if (_screen == null || _visual == null || UIManager.Instance == null) return;
            if (!_screen.IsOpen()) return;
            if (_root == null)
            {
                if (!_screen.isSet || _screen.originalHash == -1)
                {
                    if (_screen.IsOpen()) ScreenLifecycle.Schedule(NativeRefresh);
                    return;
                }
                Build();
            }
            else Sync();
        });


        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard("destroy", () => { if (__instance == _visual) Teardown(); });
    }
}
