using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using UnityEngine;
using UnityEngine.Localization.Components;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    /// <summary>Adapters shared by Settings and its online/offline window.</summary>
    [HarmonyPatch]
    internal static class SettingsControls
    {
        // Neither settings visual overrides OnDestroyInternal. Target the actual, non-generic owner of
        // OnDestroy; Harmony's attribute lookup requires a method declared on the specified type.
        [HarmonyPostfix]
        [HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void DestroyPostfix(BaseScreenVisual __instance)
        {
            Guard("Settings destroy", () => SettingsScreen.VisualDestroyed(__instance));
            Guard("Mode destroy", () => OfflineModalScreen.VisualDestroyed(__instance));
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BaseScreenVisual), nameof(BaseScreenVisual.SetVisible))]
        private static void VisibilityPostfix(BaseScreenVisual __instance) =>
            Guard("Visibility", () => SettingsScreen.VisualVisibilityChanged(__instance));

        internal static bool Usable(BaseScreenVisual visual) =>
            visual != null && visual.IsVisible() && visual.IsInteractable();

        internal static void Guard(string name, Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[Settings] {name}: {e}"); }
        }

        // Native captions are siblings of the interactive components in SettingsScreen.prefab.
        // Do not use the checkbox's On/Off text or a dropdown's selected value as its name.
        private static readonly Dictionary<string, string> NativeLabels = new Dictionary<string, string>
        {
            ["title"] = "UI_Settings_Title", ["mode"] = "UI_Settings_DisplayMode",
            ["resolution"] = "UI_Settings_Resolution", ["vsync"] = "UI_Settings_VSync",
            ["framerate"] = "UI_Settings_TargetFramerate", ["msaa"] = "UI_Settings_MSAA",
            ["master"] = "UI_Settings_GlobalVolume", ["music"] = "UI_Settings_BgmVolume",
            ["effects"] = "UI_Settings_SfxVolume", ["voice"] = "UI_Settings_VoiceVolume",
            ["mute_background"] = "UI_Settings_MuteInBackground", ["screen_shake"] = "UI_Settings_ScreenShake",
            ["combat_details"] = "UI_Settings_CombatDetailsBehavior", ["proximity"] = "UI_Settings_KeyboardProximity",
            ["stats_overlay"] = "UI_Settings_StatsHudDisplay", ["mana_warning"] = "UI_Settings_EndTurnRemainingWillWarning",
            ["online_mode"] = "UI_MainMenu_ChangeMode", ["language"] = "UI_Settings_Language",
            ["region"] = "UI_OfflineModal_PreferredRegion",
        };
        internal static Dynamic<string> Label(string key) => new Dynamic<string>(() =>
            key == "close" ? GameText.DialogOption("Close") : NativeLabels.TryGetValue(key, out var native) ? GameText.UI(native) : Loc.T("settings." + key));

        internal static string TextUnder(Transform transform) => transform == null ? "" :
            string.Join("\n", transform.GetComponentsInChildren<LocalizeStringEvent>()
                .Where(e => e.gameObject.activeInHierarchy).Select(GameText.Of).Where(s => s != ""));

        internal static void BindClose(Widget panel, Button close) => panel.Bind(new InputBinding
        {
            Id = "Cancel", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
            Action = e => { e.Prevent(); close.Activate(e); },
        });

        internal static void BindClose(Widget panel, Action close) => panel.Bind(new InputBinding
        {
            Id = "Cancel", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
            Action = e => { e.Prevent(); close(); },
        });

        /// <summary>A new opening starts at the active tab.</summary>
        internal static void ResetFocus(Panel panel, TabControl tabs)
        {
            foreach (var widget in panel.Walk())
            {
                widget.LastFocusedChild = null;
                widget.LastFocusedKey = null;
            }
            panel.LastFocusedChild = tabs;
            panel.LastFocusedKey = tabs.EffectiveFocusKey;
            tabs.LastFocusedChild = tabs.TabStrip;
            tabs.LastFocusedKey = tabs.TabStrip.EffectiveFocusKey;
            if (tabs.ActiveIndex < 0 || tabs.ActiveIndex >= tabs.TabStrip.Children.Count) return;
            var tab = tabs.TabStrip.Children[tabs.ActiveIndex];
            tabs.TabStrip.LastFocusedChild = tab;
            tabs.TabStrip.LastFocusedKey = tab.EffectiveFocusKey;
        }

        /// <summary>
        /// Copies the game's actual option labels and order. Inactive dropdown entry objects are templates or
        /// selection markers, not unavailable options, so their active flags must not become hidden predicates.
        /// </summary>
        internal sealed class Choice
        {
            private readonly ArtemisDropdown _game;
            private string[] _labels = Array.Empty<string>();
            internal Dropdown Widget { get; }

            internal Choice(string id, string label, ArtemisDropdown game, Action<int> select, Func<bool> usable)
            {
                _game = game;
                Widget = new Dropdown(id)
                {
                    Label = Label(label),
                    Value = new Dynamic<string>(() => GameText.Of(game._valueLabel)),
                    ValueSetter = value => Guard(id, () =>
                    {
                        if (!usable() || !game.CanBeActivated()) return;
                        int index = (int)value;
                        if (index < 0 || index >= game.NumEntries) return;
                        game.SetCurrentOption(index);
                        select(index);
                    }),
                }.Mirror(game);
                Widget.Listen(Widget.OnOpened, e =>
                {
                    if (e.When != EventWhen.Before) return;
                    if (!usable() || !game.CanBeActivated()) { e.Prevent(); return; }
                    Guard(id + " open", () =>
                    {
                        game.PlaySelectAudio();
                        if (!game.Open) game.Toggle();
                    });
                });
                Widget.Listen(Widget.OnClosed, e =>
                {
                    if (e.When == EventWhen.Before) Guard(id + " close", game.Close);
                });
                Widget.Listen(Widget.OnFocus, e =>
                {
                    // Dropdown silently closes itself on focus loss, so OnClosed is not emitted there.
                    if (e.When == EventWhen.Before && e.Direction == FocusDirection.Leave && !e.OpensHelp)
                        Guard(id + " leave", game.Close);
                });
                Sync();
            }

            internal void Sync()
            {
                if (_game == null || Widget.Destroyed) return;
                var labels = _game._entries.Select(e => TextUtil.StripRichText(e.content.text) ?? "").ToArray();
                if (!_labels.SequenceEqual(labels))
                {
                    _labels = labels;
                    Widget.SetOptions(labels.Select((label, index) => new DropdownOption
                    {
                        Id = index.ToString(), Value = index, Label = label,
                    }));
                    // Native option navigation is silent. Submitting the dropdown button plays its
                    // select sound, including confirming the already-selected option.
                    foreach (var row in Widget.List.Children)
                        row.Listen(row.OnActivation, e =>
                        {
                            if (e.When == EventWhen.Before && Widget.IsEnabled() && !Widget.IsHidden())
                                Guard(Widget.Id + " select", _game.PlaySelectAudio);
                        }, priority: 1);
                }
                // Browsing an accessible list must not be reset by a native page refresh.
                if (!Widget.IsOpen)
                {
                    int selected = _game.CurrentOptionIndex;
                    if (selected >= 0 && selected < labels.Length) Widget.SetSelectedIndex(selected, silent: true);
                    else Widget.ClearSelection(silent: true);
                }
            }
        }
    }
}
