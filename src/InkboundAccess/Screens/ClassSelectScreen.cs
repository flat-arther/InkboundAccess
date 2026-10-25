using System;
using System.Collections.Generic;
using HarmonyLib;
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
    /// Class selection, opened for a new character and from the hub. A panel holds the class list, the selected
    /// class's details (passive, starter abilities, unlock requirement), Confirm, Show in Logbook and Close.
    /// Moving through the class list selects the class in the game, as gamepad navigation does; Enter confirms.
    /// </summary>
    [HarmonyPatch]
    public static class ClassSelectScreen
    {
        public const float PanelLayer = 50;

        private static ShinyShoe.ClassSelectScreen _screen;
        private static ShinyShoe.ClassSelectScreen.Components _comps;
        private static ClassSelectScreenVisual _visual;
        private static Panel _root;
        private static bool _usable;

        private static void Build(ShinyShoe.ClassSelectScreen screen, ClassSelectScreenVisual visual, ShinyShoe.ClassSelectScreen.Components comps)
        {
            var manager = UIManager.Instance;
            if (manager == null) return;
            Teardown();
            _screen = screen;
            _comps = comps;
            _visual = visual;

            var entries = screen.classButtonEntries;
            var classes = new ListWidget("classselect:classes") { Label = new Dynamic<string>(() => Loc.T("class_select.classes")) };
            for (int i = 0; i < entries.Count && i < visual.classButtons.Count; i++)
            {
                var entry = entries[i];
                var button = visual.classButtons[i];
                var item = new Button("classselect:class:" + entry.characterClassData.Guid, () => Run(Confirm))
                {
                    Label = new Dynamic<string>(() => GameText.Key(entry.characterClassData.NameKey)),
                    State = new Dynamic<string>(() => entry.IsUnlocked ? "" : Loc.T("class_select.locked")),
                    Value = new Dynamic<string>(() => Difficulty(entry.characterClassData)),
                    Description = new Dynamic<string>(() => GameText.Format(entry.characterClassData.DescriptionKey, null)),
                };
                item.SetFocusSound(() => button.Button.PlayHoverAudio());
                item.OnFocus.Subscribe(e =>
                {
                    if (e.When == EventWhen.After && e.Direction == FocusDirection.Enter) Run(() => Select(button, entry));
                });
                if (entry.IsSelected) classes.DefaultIndex = i;
                classes.Add(item);
            }

            var details = new ListWidget("classselect:details") { Label = new Dynamic<string>(() => Loc.T("class_select.details")) };
            details.Add(Text("classselect:unlock", () => Current()?.Unlock ?? ""));
            details.Add(Text("classselect:passive", () => Current()?.Passive ?? ""));
            for (int i = 0; i < visual.abilityUIs.Count; i++)
            {
                int index = i;
                details.Add(Text("classselect:ability:" + i, () =>
                {
                    var current = Current();
                    return current != null && index < current.Abilities.Count ? current.Abilities[index] : "";
                }));
            }

            _root = new Panel("classselect")
            {
                Label = new Dynamic<string>(() => Loc.T("class_select.title")),
                Hidden = new Dynamic<bool>(() => !Usable(visual)),
                Layer = PanelLayer,
            };
            _root.Add(new StaticText("classselect:tutorial")
            {
                Label = new Dynamic<string>(Tutorial),
                Hidden = new Dynamic<bool>(() => Tutorial() == ""),
            });
            _root.Add(classes);
            _root.Add(details);
            _root.Add(new Button("classselect:confirm", () => Run(Confirm))
            {
                Label = new Dynamic<string>(() => Fallback(GameText.Label(visual.confirmButton), "class_select.confirm")),
            }.Mirror(visual.confirmButton));
            _root.Add(new Button("classselect:logbook", () => Run(() => GameButtons.Click(visual.unlockShowInLogbookButton)))
            {
                Label = new Dynamic<string>(() => Fallback(GameText.Label(visual.unlockShowInLogbookButton), "class_select.logbook")),
            }.Mirror(visual.unlockShowInLogbookButton));
            _root.Add(new Button("classselect:close", () => Run(() => GameButtons.Click(visual.xButton)))
            {
                Label = new Dynamic<string>(() => Loc.T("class_select.close")),
            }.Mirror(visual.xButton));
            // Escape closes only when the game offers the X button, i.e. the player already has a class.
            _root.Bind(new InputBinding
            {
                Id = "Cancel", Key = Key.Escape, Phase = InputPhase.Release, Description = "action.cancel",
                Action = e =>
                {
                    e.Prevent();
                    Run(() => GameButtons.Click(visual.xButton));
                },
            });
            _usable = Usable(visual);
            manager.Add(_root);
        }

        /// <summary>Runs a deferred activation only while the screen it was built for is still up.</summary>
        private static void Run(Action action)
        {
            if (_visual == null) return;
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[ClassSelectScreen] {e}"); }
        }

        /// <summary>Selects a class the way gamepad navigation does: the details redraw, nothing is confirmed.</summary>
        private static void Select(ClassButtonUI button, ClassSelectButtonEntry entry)
        {
            if (entry.IsSelected || !Usable(_visual)) return;
            _visual.InnerOnClassButtonSelectedOrNavigated(button, entry.characterClassData, fromNavigation: true);
        }

        private static void Confirm()
        {
            var entry = Selected();
            if (entry != null && !entry.IsUnlocked)
            {
                ScreenReader.Say(Loc.T("class_select.locked_confirm"));
                return;
            }
            GameButtons.Click(_visual.confirmButton);
        }

        private static void Teardown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
            _visual = null;
            Details.Clear();
            _screen = null;
            _comps = null;
        }

        private static bool Usable(ClassSelectScreenVisual visual) => visual != null && visual.IsVisible() && visual.IsInteractable();

        private static void Sync()
        {
            bool usable = Usable(_visual);
            if (usable == _usable) return;
            _usable = usable;
            _root?.Refresh();
        }

        private static ClassSelectButtonEntry Selected()
        {
            if (_screen == null) return null;
            foreach (var entry in _screen.classButtonEntries)
                if (entry.IsSelected) return entry;
            return null;
        }

        // Details text. Built once per class: resolving ability text runs the game's damage preview, too slow to
        // redo each time a widget is read.

        private sealed class ClassDetails
        {
            public string Unlock = "";
            public string Passive = "";
            public readonly List<string> Abilities = new List<string>();
        }

        private static readonly Dictionary<CharacterClassData, ClassDetails> Details = new Dictionary<CharacterClassData, ClassDetails>();

        private static ClassDetails Current()
        {
            var entry = Selected();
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
                details.Passive = Passive(data);
                foreach (var ability in data.StarterAbilities)
                    if (ability != null) details.Abilities.Add(Ability(ability));
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[ClassSelectScreen] details for {data.DebugName}: {e}");
            }
            Details[data] = details;
            return details;
        }

        private static StaticText Text(string id, Func<string> label) => new StaticText(id)
        {
            Label = new Dynamic<string>(label),
            Hidden = new Dynamic<bool>(() => label() == ""),
        };

        private static string Fallback(string text, string key) => text != "" ? text : Loc.T(key);

        private static string Difficulty(CharacterClassData data)
        {
            int max = _visual?.classDifficultyUI.upgradePips.Count ?? 0;
            if (max <= 0) return "";
            return Loc.T("class_select.difficulty", new { rating = data.ClassDifficultyRating, max });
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
            return string.Join(" ", parts);
        }

        /// <summary>The class's passive: its first default status effect the UI shows, as the class icon tooltip does.</summary>
        private static string Passive(CharacterClassData data)
        {
            var player = _comps.networkRo.LocalEntityHandleInWorld;
            foreach (var effect in data.DefaultStatusEffects)
            {
                var statusEffect = effect.StatusEffectData;
                if (statusEffect == null || statusEffect.GetVisualizeInUILocation() == VisualizeInUILocation.None) continue;
                using (StatusEffectDataLocalizationContext.GetFromPool(statusEffect, player, player, _comps.worldStateRo, _comps.assetLibrary, out var context))
                {
                    var text = Loc.T("class_select.passive", new
                    {
                        name = GameText.Format(statusEffect.NameKey, context),
                        description = GameText.Format(statusEffect.DescriptionKey, context),
                    });
                    return WithKeywords(text, statusEffect.GetAdditionalHelperDatas(), context);
                }
            }
            return "";
        }

        /// <summary>A starter ability as its card shows it: name, mana cost, cooldown, base description and keywords.</summary>
        private static string Ability(AbilityData ability)
        {
            var player = _comps.networkRo.LocalEntityHandleInWorld;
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
                return WithKeywords(text, helpers, context);
            }
        }

        private static string WithKeywords(string text, IEnumerable<HelperData> helpers, ILocalizationParameterContext context)
        {
            var parts = new List<string> { text };
            foreach (var helper in helpers)
            {
                if (helper == null) continue;
                var name = GameText.Format(helper.NameKey, context);
                var description = GameText.Format(helper.DescriptionKey, context);
                if (name == "" && description == "") continue;
                parts.Add(Loc.T("class_select.keyword", new { name, description }));
            }
            return string.Join(" ", parts);
        }

        // Patches.

        private static void Guard(string name, Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[ClassSelectScreen] {name}: {e}"); }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ShinyShoe.ClassSelectScreen), nameof(ShinyShoe.ClassSelectScreen.OnRegisterVisual))]
        private static void RegisterPostfix(ShinyShoe.ClassSelectScreen __instance, ClassSelectScreenVisual visual, ShinyShoe.ClassSelectScreen.Components comps) => Guard("Register", () =>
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
        [HarmonyPatch(typeof(ClassSelectScreenVisual), "Update")]
        private static void UpdatePostfix(ClassSelectScreenVisual __instance) => Guard("Update", () =>
        {
            if (__instance == _visual) Sync();
        });
    }
}
