using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Events;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using UnityEngine.InputSystem;
using TMPro;
using UnityEngine.Localization.Components;
using AbilityData = ShinyShoe.Ares.SharedSOs.AbilityData;
using Button = InkboundAccess.UI.Widgets.Button;
using CharacterClassData = ShinyShoe.Ares.SharedSOs.CharacterClassData;
using HelperData = ShinyShoe.Ares.SharedSOs.HelperData;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    /// <summary>
    /// Aspect tree: browse native previews, expand passive/bindings, and press Enter to equip.
    /// </summary>
    [HarmonyPatch]
    public static class ClassSelectScreen
    {
        public const float PanelLayer = 50;

        private static ShinyShoe.ClassSelectScreen _screen;
        private static ReadContext _comps;
        private static ClassSelectScreenVisual _visual;
        private static Panel _root;
        private static string _activeGuid;
        private static string _previewGuid;
        private static bool _dirty;

        // Native callback Components are pooled; retain only the independent services we read.
        private sealed class ReadContext
        {
            internal WorldState.IReadonly worldStateRo;
            internal StatusEffectDB.IReadonly statusEffectDbRo;
            internal ShinyShoe.SharedDataLoader.AssetLibrary assetLibrary;
            internal LocalizationSystem.State.IReadonly localizationRo;
            internal EntityHandle player;
        }

        private static void Build(ShinyShoe.ClassSelectScreen screen, ClassSelectScreenVisual visual, ShinyShoe.ClassSelectScreen.Components comps)
        {
            var manager = UIManager.Instance;
            if (manager == null) return;
            Teardown();
            _screen = screen;
            _comps = new ReadContext { worldStateRo = comps.worldStateRo, statusEffectDbRo = comps.statusEffectDbRo,
                assetLibrary = comps.assetLibrary, localizationRo = comps.localizationRo, player = comps.networkRo.LocalEntityHandleInWorld };
            _visual = visual;

            var entries = screen.classButtonEntries;
            _activeGuid = visual.xButton.gameObject.activeSelf ? entries.FirstOrDefault(e => e.IsSelected)?.characterClassData.Guid : null;
            var classes = new Tree("classselect:classes")
            {
                Label = new Dynamic<string>(() => Message.Join("\n",
                    Message.Raw(Loc.T("class_select.classes")), Message.Raw(Tutorial())).Resolve()),
            };
            for (int i = 0; i < entries.Count && i < visual.classButtons.Count; i++)
            {
                var entry = entries[i];
                var button = visual.classButtons[i];
                var data = entry.characterClassData;
                string guid = data.Guid;
                var item = new TreeItem("classselect:class:" + guid)
                {
                    Label = new Dynamic<string>(() => Message.Join("\n", Message.Raw(GameText.Key(entry.characterClassData.NameKey)),
                        Message.Raw(!entry.IsUnlocked ? Loc.T("class_select.locked") : guid == _activeGuid ? Loc.T("class_select.selected") : ""),
                        Message.Raw(HasQuest(entry) ? Loc.T("class_select.quest") : "")).Resolve()),
                    Description = new Dynamic<string>(() => Message.Join("\n", Message.Raw(Difficulty(entry.characterClassData)),
                        Message.Raw(GameText.Format(entry.characterClassData.DescriptionKey, null)),
                        Message.Raw(DetailsFor(entry)?.Unlock), Message.Raw(HasQuest(entry) ? Loc.T("class_select.quest_hint") : ""),
                        Message.Raw(DescribeArtwork("preview", guid, "class_select.default_appearance"))).Resolve()),
                    ReviewDetails = () => new[]
                    {
                        DescribeArtwork("banner", data.AssetAddressClassSelectTopBanner, "class_select.banner_art"),
                        DescribeArtwork("background", data.AssetAddressClassSelectBackground, "class_select.background_art"),
                    },
                };
                // Input bubbles through ancestors; inspecting a child must never equip its aspect.
                item.GetBinding("Activate").When = e => item.IsFocused;
                item.OnActivation.Subscribe(e => { if (e.When == EventWhen.After) Run(() => Confirm(guid)); });
                item.SetFocusSound(() => button.Button.PlayHoverAudio());
                item.OnFocus.Subscribe(e =>
                {
                    if (e.When == EventWhen.After && e.Direction == FocusDirection.Enter) Run(() => Select(guid));
                });
                item.Add(new TreeItem("classselect:passive:" + guid)
                {
                    Label = new Dynamic<string>(() => DetailsFor(entry)?.PassiveName ?? ""),
                    Description = new Dynamic<string>(() => DetailsFor(entry)?.Passive ?? ""),
                    Hidden = new Dynamic<bool>(() => string.IsNullOrEmpty(DetailsFor(entry)?.PassiveName)),
                });
                for (int j = 0; j < data.StarterAbilities.Count; j++)
                {
                    var ability = data.StarterAbilities[j];
                    if (ability == null) continue;
                    int index = j;
                    BindingArtwork.Bind(item.Add(new TreeItem("classselect:ability:" + guid + ":" + j)
                    {
                        Label = new Dynamic<string>(() => GameText.Key(ability.NameKey)),
                        Description = new Dynamic<string>(() => DetailsFor(entry)?.Abilities.ElementAtOrDefault(index) ?? ""),
                    }), () => ability);
                }
                if (entry.IsSelected) classes.DefaultIndex = i;
                classes.Add(item);
            }

            _root = new Panel("classselect")
            {
                Label = new Dynamic<string>(() => GameText.UI("UI_ClassSelectScreen_SelectClass")),
                Hidden = new Dynamic<bool>(() => !Usable(visual)),
                Layer = PanelLayer,
            };
            _root.Add(classes);
            _root.Add(new Button("classselect:logbook", () => Run(() => GameButtons.Click(visual.unlockShowInLogbookButton)))
            {
                Label = new Dynamic<string>(() => { string label = GameText.Label(visual.unlockShowInLogbookButton);
                    return label.Length > 0 ? label : GameText.UI("UI_ClassSelectScreen_ShowInLogbook"); }),
            }.Mirror(visual.unlockShowInLogbookButton));
            // Escape closes only when the game offers the X button, i.e. the player already has a class.
            _root.Bind(new InputBinding
            {
                Id = "Cancel", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
                When = e => Usable(visual) && visual.xButton.CanBeActivated(),
                Action = e =>
                {
                    e.Prevent();
                    Run(() => GameButtons.Click(visual.xButton));
                },
            });
            ScreenLifecycle.Track(visual, _root);
            manager.Add(_root);
        }

        private static string DescribeArtwork(string kind, string id, string caption)
        {
            if (string.IsNullOrEmpty(id)) return "";
            string key = "artwork.aspect." + kind + "." + id;
            return Loc.Has(key) ? Loc.T(caption, new { text = Loc.T(key) }) : "";
        }

        /// <summary>Runs a deferred activation only while the screen it was built for is still up.</summary>
        private static void Run(Action action)
        {
            if (_visual == null) return;
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[ClassSelectScreen] {e}"); }
        }

        /// <summary>Selects a class the way gamepad navigation does: the details redraw, nothing is confirmed.</summary>
        private static void Select(string guid)
        {
            if (!Usable(_visual) || _screen == null) return;
            var entry = Resolve(guid);
            if (entry == null) return;
            _previewGuid = guid;
            if (entry.IsSelected || !Usable(_visual)) return;
            var button = _visual.classButtons.FirstOrDefault(b => b != null && b.CharacterClassData?.Guid == guid);
            if (button == null) return;
            _visual.InnerOnClassButtonSelectedOrNavigated(button, entry.characterClassData, fromNavigation: true);
            _dirty = true;
        }

        private static void Confirm(string guid)
        {
            if (!Usable(_visual) || _screen == null) return;
            var entry = Resolve(guid);
            if (entry == null) return;
            if (!entry.IsUnlocked)
            {
                ScreenReader.Say(Loc.T("class_select.locked_confirm"));
                return;
            }
            Select(guid);
            // Both handlers queue native callbacks in order, so confirmation follows preview selection.
            _visual.classButtons.FirstOrDefault(b => b != null && b.CharacterClassData?.Guid == guid)?.Button.PlaySelectAudio();
            _visual.OnRequestClassChange?.Invoke();
        }

        private static void Teardown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
            _visual = null;
            Details.Clear();
            _screen = null;
            _comps = null;
            _activeGuid = _previewGuid = null;
            _dirty = false;
        }

        private static bool Usable(ClassSelectScreenVisual visual) => visual != null && visual.IsVisible() && visual.IsInteractable();

        internal static void Sync()
        {
            if (!_dirty) return;
            if (_dirty && Resolve(_previewGuid)?.IsSelected != true) return;
            _dirty = false;
            _root?.Refresh();
        }

        private static ClassSelectButtonEntry Resolve(string guid) => _screen?.classButtonEntries.FirstOrDefault(e => e.characterClassData.Guid == guid);

        private static bool HasQuest(ClassSelectButtonEntry entry) => !entry.IsUnlocked && entry.IsQuestAvailable
            && entry.characterClassData.TrackableQuestData != null && _visual != null && !_visual.tutorialObject.activeSelf;

        // Details text. Built once per class: resolving ability text runs the game's damage preview, too slow to
        // redo each time a widget is read.

        private sealed class ClassDetails
        {
            public string Unlock = "";
            public string Passive = "";
            public string PassiveName = "";
            public readonly List<string> Abilities = new List<string>();
        }

        private static readonly Dictionary<CharacterClassData, ClassDetails> Details = new Dictionary<CharacterClassData, ClassDetails>();

        internal static void LanguageChanged() => Details.Clear();

        private static ClassDetails DetailsFor(ClassSelectButtonEntry entry)
        {
            if (entry == null || _comps == null) return null;
            var data = entry.characterClassData;
            if (Details.TryGetValue(data, out var details)) return details;
            details = new ClassDetails();
            try
            {
                if (!entry.IsUnlocked)
                {
                    var text = GameText.Format(data.UnlockDescriptionKey, null);
                    if (text != "") details.Unlock = Loc.T("class_select.unlock", new { text });
                }
                details.Passive = Passive(data, out details.PassiveName);
                foreach (var ability in data.StarterAbilities)
                    details.Abilities.Add(ability == null ? "" : Ability(ability));
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[ClassSelectScreen] details for {data.DebugName}: {e}");
            }
            Details[data] = details;
            return details;
        }


        private static string Difficulty(CharacterClassData data)
        {
            return Loc.T("class_select.difficulty", new { rating = data.ClassDifficultyRating });
        }

        /// <summary>The intro stage's hint on this screen, read from the scene since its text lives in the prefab.</summary>
        private static string Tutorial()
        {
            var tutorial = _visual?.tutorialObject;
            if (tutorial == null || !tutorial.activeInHierarchy) return "";
            var parts = new List<string>();
            foreach (var text in tutorial.GetComponentsInChildren<TMP_Text>())
            {
                var locEvent = text.GetComponent<LocalizeStringEvent>();
                var value = locEvent != null ? GameText.Of(locEvent) : GameText.Of(text);
                if (value != "") parts.Add(value);
            }
            return Message.Join("\n", parts.Select(part => Message.Raw(part)).ToArray()).Resolve();
        }

        /// <summary>The class's passive: its first default status effect the UI shows, as the class icon tooltip does.</summary>
        private static string Passive(CharacterClassData data, out string name)
        {
            name = "";
            var player = _comps.player;
            foreach (var effect in data.DefaultStatusEffects)
            {
                var statusEffect = effect.StatusEffectData;
                if (statusEffect == null || statusEffect.GetVisualizeInUILocation() == VisualizeInUILocation.None) continue;
                using (StatusEffectDataLocalizationContext.GetFromPool(statusEffect, player, player, _comps.worldStateRo, _comps.assetLibrary, out var context))
                {
                    name = Loc.T("class_select.passive_name", new { name = GameText.Format(statusEffect.NameKey, context) });
                    var text = Loc.T("class_select.passive", new
                    {
                        name = GameText.Format(statusEffect.NameKey, context),
                        description = GameText.Format(statusEffect.DescriptionKey, context),
                    });
                    return GameText.WithKeywords(text, statusEffect.GetAdditionalHelperDatas(), context);
                }
            }
            return "";
        }

        /// <summary>A starter binding's Will cost, cooldown, base description and keywords.</summary>
        private static string Ability(AbilityData ability)
        {
            var player = _comps.player;
            int mana = 0;
            foreach (var cost in ability.GetResourceCosts())
            {
                if (cost.ResourceType != ResourceType.ManaPoints) continue;
                mana = cost.Amount;
                break;
            }
            var name = GameText.Key(ability.NameKey);
            int cooldown = ability.CooldownTurnCount;
            using (AbilityDataLocalizationContext.GetFromPool(ability, Handle<AbilityInUse>.Invalid, player, player, DamagePreviewType.AbilityData,
                       _comps.worldStateRo, _comps.localizationRo, _comps.assetLibrary, out var context))
            {
                context.SetUseBaseAmount(setUseBaseAmount: true);
                var description = GameText.Format(ability.DescriptionKey, context);
                var text = cooldown > 0
                    ? Loc.T("class_select.ability_cooldown", new { name, mana, cooldown, description })
                    : Loc.T("class_select.ability", new { name, mana, description });
                // The keywords the card's hover tooltip explains, such as a status effect it inflicts.
                var helpers = new List<HelperData>();
                StatusEffectHelper.PopulateAdditionalHelperDatasFromAbilityData(ability, player, _comps.statusEffectDbRo, helpers);
                return GameText.WithKeywords(text, helpers, context, sourceKey: ability.DescriptionKey, assets: _comps.assetLibrary);
            }
        }

        // Patches.

        private static void Guard(string name, Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[ClassSelectScreen] {name}: {e}"); }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ShinyShoe.ClassSelectScreen), nameof(ShinyShoe.ClassSelectScreen.OnRegisterVisual))]
        internal static void RegisterPostfix(ShinyShoe.ClassSelectScreen __instance, ClassSelectScreenVisual visual, ShinyShoe.ClassSelectScreen.Components comps) => Guard("Register", () =>
        {
            GameText.Localization = comps.localizationRo;
            Build(__instance, visual, comps);
        });

        // The game unloads the scene when the screen closes; the visual's destruction ends the panel.
        [HarmonyPostfix]
        [HarmonyPatch(typeof(BaseScreenVisual), nameof(BaseScreenVisual.OnDestroyInternal))]
        private static void DestroyPostfix(BaseScreenVisual __instance) => Guard("Destroy", () =>
        {
            if (_visual != null && __instance == _visual) Teardown();
        });

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ClassSelectScreenVisual), nameof(ClassSelectScreenVisual.Redraw))]
        private static void Redrawn(ClassSelectScreenVisual __instance) => Guard("Redraw", () =>
        {
            if (__instance == _visual) Sync();
        });
    }
}
