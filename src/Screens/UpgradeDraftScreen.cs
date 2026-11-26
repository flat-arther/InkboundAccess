using InkboundAccess.Buffers;
using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Events;
using HarmonyLib;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.EcsEventSystem;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;
using Button = InkboundAccess.UI.Widgets.Button;
using GameScreen = ShinyShoe.UpgradeDraftScreen;

namespace InkboundAccess.Screens
{
    /// <summary>The ready draft: choices in a list or vestige tree, then the game's available action buttons.</summary>
    [HarmonyPatch]
    public static class UpgradeDraftScreen
    {
        private static GameScreen _screen;
        private static DraftReadContext _comps;
        private static UpgradeDraftScreenVisual _visual;
        private static Panel _root;
        private static Container _list;
        private static bool _rerollPending, _rerollHasChoices;
        private static bool _draft, _dirty;
        private static bool _choicesPending;
        private static int _generation;
        private static readonly List<Choice> Choices = new List<Choice>();

        private sealed class Choice
        {
            internal string Id, Label, Description;
            internal Widget Widget;
        }

        internal static bool Ready => _draft && _screen != null && !_screen.IsClosing && _visual != null
            && DraftPresentation.CanBrowse(_visual);

        internal static string TutorialKind
        {
            get
            {
                if (!Ready) return null;
                switch (_visual.mode)
                {
                    case UpgradeDraftScreenVisual.DraftMode.AbilityUpgrade: return "augments";
                    case UpgradeDraftScreenVisual.DraftMode.AbilityAscension: return "ascensions";
                    case UpgradeDraftScreenVisual.DraftMode.Ability:
                    case UpgradeDraftScreenVisual.DraftMode.AbilityCheat: return "bindings";
                    case UpgradeDraftScreenVisual.DraftMode.StatusEffectPassive: return "passives";
                    case UpgradeDraftScreenVisual.DraftMode.Item:
                        return _visual.cards.Any(card => card != null && card.gameObject.activeSelf
                            && card.ItemData is ShinyShoe.Ares.SharedSOs.EquipmentData item
                            && item.EquipmentType == EquipmentType.Accessory) ? "vestiges" : "items";
                    default: return "";
                }
            }
        }

        // Keep world bindings disabled during opening, before an accessible panel is ready to mount.
        internal static bool BlocksWorldInput => _draft && _visual != null && _visual.IsVisible()
            && _visual.IsTweenableActive && !_visual.IsOutroVideoPlaying;

        private static string Identity(CardUI card, int occurrence) =>
            card.ItemData != null ? "item:" + card.ItemEntityHandle.Handle :
            (card.AbilityUpgradeData?.Guid ?? card.PassiveStatusEffectData?.Guid ?? card.AbilityData?.Guid ?? "")
            + ":" + card.AbilityInUseHandle.RawInt + ":" + occurrence;

        private static CardUI Resolve(string id)
        {
            if (_visual == null) return null;
            for (int i = 0; i < _visual.cards.Count; i++)
            {
                var card = _visual.cards[i];
                if (card != null && card.gameObject.activeSelf && Identity(card, i) == id) return card;
            }
            return null;
        }

        private static void Build()
        {
            var manager = UIManager.Instance;
            if (manager == null) return;
            var visual = _visual;
            bool vestiges = visual.mode == UpgradeDraftScreenVisual.DraftMode.Item;
            Container list = vestiges ? (Container)new Tree("upgradedraft:choices") : new ListWidget("upgradedraft:choices");
            var root = new Panel("upgradedraft")
            {
                Label = new Dynamic<string>(() => GameText.Of(visual.screenTitleLocEvent)),
                Layer = 50,
            };
            root.Add(list);
            var choices = CreateChoices(vestiges);
            FillList(list, choices, announce: false);
            AddAction(root, "reroll", visual.rerollButton, () => _rerollPending ? Loc.T("draft.rerolling") : Message.Join("\n",
                Message.Raw(GameText.Label(visual.rerollButton)), Message.Raw(GameText.Of(visual.rerollCostTextLocEvent))).Resolve());
            AddAction(root, "pass", visual.passButton, () => Message.Join("\n",
                Message.Raw(GameText.Label(visual.passButton)), Message.Raw(GameText.Of(visual.passHealthTextLocEvent))).Resolve());
            AddAction(root, "leave", visual.leaveButton, () => GameText.Label(visual.leaveButton));
            root.Bind(new InputBinding
            {
                Id = "Cancel", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
                // Keep the chord claimed while rerolling, without activating.
                When = e => _rerollPending || Ready && visual.leaveButton.CanBeActivated(),
                Action = e => { e.Prevent(); if (!_rerollPending) Guard(() => Activate(visual.leaveButton)); },
            });
            ScreenLifecycle.Track(_visual, root);
            try { manager.Add(root); }
            catch { if (root.Manager != null) root.RemoveFromParent(destroy: true); throw; }
            _root = root;
            _list = list;
            Choices.AddRange(choices);
            _dirty = false;
        }

        private static List<Choice> CreateChoices(bool vestiges)
        {
            var choices = new List<Choice>();
            var visual = _visual;
            int generation = _generation;
            for (int i = 0; i < visual.cards.Count; i++)
            {
                var card = visual.cards[i];
                if (card == null || !card.gameObject.activeSelf) continue;
                string id = Identity(card, i);
                bool comparison = visual.mode == UpgradeDraftScreenVisual.DraftMode.AbilityAscension && i == 0;
                var choice = new Choice { Id = id };
                Widget widget;
                if (comparison)
                    widget = new StaticText("upgradedraft:current");
                else
                {
                    Action activate = () => Guard(() =>
                    {
                        if (_rerollPending || !Ready || generation != _generation) return;
                        var current = Resolve(id);
                        if (current != null && current.Button.CanBeActivated())
                        {
                            DraftPresentation.PrepareForAction(_visual);
                            DraftSubmission.Submit(_root, () => Ready && generation == _generation,
                                () => GameButtons.Click(Resolve(id)?.Button));
                        }
                    });
                    if (vestiges)
                    {
                        var item = new TreeItem("upgradedraft:choice:" + id);
                        item.OnActivation.Subscribe(e => { if (e.When == EventWhen.After) activate(); });
                        item.Bind(new InputBinding
                        {
                            Id = "Activate:Space", Key = Key.Space, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.activate",
                            Action = e => { e.Prevent(); item.Activate(e); },
                        });
                        widget = item;
                    }
                    else widget = new Button("upgradedraft:choice:" + id, activate);
                    widget.Enabled = new Dynamic<bool>(() => !_rerollPending && Ready && generation == _generation
                        && Resolve(id)?.Button.CanBeActivated() == true);
                }
                choice.Widget = widget;
                ItemBufferSources.Card(widget, () => Resolve(id));
                Read(choice, card, comparison);
                widget.Label = new Dynamic<string>(() => choice.Label);
                widget.Description = new Dynamic<string>(() => choice.Description);
                widget.SetFocusSound(() =>
                {
                    var current = Resolve(id);
                    if (current != null && Ready) current.Button.PlayHoverAudio();
                });
                choices.Add(choice);
            }
            return choices;
        }

        /// <summary>Replaces the choices; <paramref name="announce"/> follows <see cref="Widget.ReplaceChildren"/>.</summary>
        private static void FillList(Container list, List<Choice> choices, bool? announce)
        {
            var expanded = new HashSet<string>(list.Walk().OfType<TreeItem>().Where(w => w.Expanded).Select(w => w.Id));
            foreach (var row in choices.SelectMany(choice => choice.Widget.Walk()).OfType<TreeItem>())
                if (expanded.Contains(row.Id)) row.Expand(silent: true, skipAnnouncement: true);
            list.DefaultIndex = 0;
            if (choices.Count == 0)
                list.ReplaceChildren(new[] { new StaticText("upgradedraft:empty") { Label = GameText.Of(_visual.screenNoneAvailableText) } }, announce: announce);
            else
            {
                list.ReplaceChildren(choices.Select(choice => choice.Widget), announce: announce);
                // The original ascension binding stays at the top; initial focus starts on a choice.
                for (int i = 0; i < choices.Count; i++)
                    if (choices[i].Widget is IActivatable && Resolve(choices[i].Id)?.Button.CanBeActivated() == true) { list.DefaultIndex = i; break; }
            }
        }

        private static void AddAction(Panel root, string id, GameUIButton gameButton, Func<string> label)
        {
            var widget = new Button("upgradedraft:" + id, () => Guard(() =>
            {
                if (!_rerollPending && Ready && _root == root) Activate(gameButton);
            })) { Label = new Dynamic<string>(label) }.Mirror(gameButton);
            widget.Enabled = new Dynamic<bool>(() => !_rerollPending && Ready && gameButton.CanBeActivated());
            root.Add(widget);
        }

        private static void Activate(GameUIButton button)
        {
            if (_rerollPending || !Ready || button == null || !button.CanBeActivated()) return;
            int generation = _generation;
            var root = _root;
            DraftPresentation.PrepareForAction(_visual);
            DraftSubmission.Submit(root, () => Ready && generation == _generation && _root == root,
                () => GameButtons.Click(button));
        }

        private static void BeginReroll()
        {
            if (_root == null || _list == null || _rerollPending || !Ready) return;
            UIManager.Instance.Batch(() =>
            {
                _rerollPending = true;
                _rerollHasChoices = false;
                _generation++;
                Choices.Clear();
                // The choices stay navigable; their placeholder takes (and announces) focus while waiting.
                _list.ClearChildren();
                var waiting = _list.Add(new StaticText("upgradedraft:waiting") { Label = Loc.T("draft.rerolling") });
                waiting.Focus();
            });
        }

        private static void FinishReroll()
        {
            var choices = CreateChoices(_list is Tree);
            var manager = UIManager.Instance;
            manager.Batch(() =>
            {
                // Land on the first choice only while the player is still waiting in the choices.
                bool waiting = _list.Contains(manager.FocusedWidget);
                _rerollPending = _rerollHasChoices = false;
                FillList(_list, choices, announce: true);
                Choices.Clear();
                Choices.AddRange(choices);
                _dirty = false;
                if (waiting) _list.Children[_list.DefaultIndex].Focus();
            });
        }

        private static void Read(Choice choice, CardUI card, bool comparison)
        {
            var player = card.OwnerEntHandle;
            var parts = new List<Message> { Message.Raw(GameText.Of(card.titleLabel)) };
            if (comparison) parts.Insert(0, Message.Raw(GameText.Key("UI_UpgradeDraftScreen_CurrentBinding")));
            var rarity = card.AbilityUpgradeData?.Rarity ?? card.ItemData?.Rarity ?? card.AbilityData?.Rarity;
            // Passive draft rarity is assigned independently from the effect's data.
            if (card.PassiveStatusEffectData != null && card.AbilityUpgradeData == null)
            {
                // Preserve the rarity at this card position, including duplicate passive choices.
                int position = _visual.cards.IndexOf(card);
                if (position >= 0 && position < _passiveRarities.Count) rarity = _passiveRarities[position];
            }
            if (rarity.HasValue)
            {
                var name = card.rarityVisualData.GetNameKey(rarity.Value);
                if (name != null) parts.Add(Message.Raw(TextUtil.StripRichText(name.GetLocalizedString())));
            }
            if (card.HasCostArea()) parts.Add(Message.Raw(GameText.Of(card.costLocEvent)));
            if (card.soldBanner.activeSelf) parts.Add(Message.Raw(Banner(card.soldBanner)));
            else if (card.disabledBanner.activeSelf && !comparison) parts.Add(Message.Raw(Banner(card.disabledBanner)));
            if (card.questIcon.activeSelf) parts.Add(Message.Raw(Loc.T("draft.quest")));
            if (card.AbilityUpgradeData != null && AbilityDBHelper.TryGetAbilityInUse(player, card.AbilityInUseHandle,
                _comps.abilityDbRo, _comps.assetLibrary, out var binding))
                parts.Add(Message.Raw(GameText.Key(binding.NameKey)));
            choice.Label = Message.Join("\n", parts.ToArray()).Resolve();

            string description;
            if (card.PassiveStatusEffectData != null)
            {
                using (StatusEffectDataLocalizationContext.GetFromPool(card.PassiveStatusEffectData, player, player,
                    _comps.worldStateRo, _comps.assetLibrary, out var context))
                    description = GameText.Prepared(card.descriptionLabel.text, context);
            }
            else if (card.AbilityData != null)
            {
                using (AbilityDataLocalizationContext.GetFromPool(card.AbilityData, ShinyShoe.Ares.WorldHandle.Handle<AbilityInUse>.Invalid,
                    player, player, DamagePreviewType.AbilityData, _comps.worldStateRo, _comps.localizationRo,
                    _comps.assetLibrary, out var context))
                    description = GameText.Prepared(card.descriptionLabel.text, context);
            }
            else if (card.ItemData is ShinyShoe.Ares.SharedSOs.EquipmentData equipment)
            {
                using (EquipmentDataLocalizationContext.GetFromPool(player, equipment, card.ItemEntityHandle,
                    DamagePreviewType.EquipmentData, _comps.worldStateRo, _comps.assetLibrary, out var context))
                    description = GameText.Prepared(card.descriptionLabel.text, context);
            }
            else if (card.ItemData != null)
            {
                using (GenericItemDataLocalizationContext.GetFromPool(card.ItemData, card.ItemEntityHandle, out var context))
                    description = GameText.Prepared(card.descriptionLabel.text, context);
            }
            else description = GameText.Of(card.descriptionLabel);
            if (card.PassiveStatusEffectData != null)
                description = GameText.EffectKeywords(description, card.PassiveStatusEffectData, player, _comps.worldStateRo, _comps.assetLibrary);
            else if (card.AbilityData != null)
                description = GameText.BindingKeywords(description, card.AbilityData, player, _comps.worldStateRo, _comps.assetLibrary);
            else if (card.ItemData is ShinyShoe.Ares.SharedSOs.EquipmentData itemData)
                description = GameText.EquipmentKeywords(description, itemData, player, _comps.worldStateRo, _comps.assetLibrary);
            choice.Description = Message.Join("\n",
                Message.Raw(card.abilityAreaParent.activeSelf && card.AbilityData != null
                    ? GameText.WillCost(card.AbilityData.GetUnadjustedCostForResource(ResourceType.ManaPoints)) : ""),
                Message.Raw(card.cooldownArea.activeSelf && card.AbilityData != null
                    ? GameText.Cooldown(card.AbilityData.CooldownTurnCount) : ""),
                Message.Raw(description)).Resolve();
            if (choice.Widget is TreeItem item) ReadVestigeSets(choice, item, card);
        }

        private static void ReadVestigeSets(Choice choice, TreeItem item, CardUI card)
        {
            choice.Description = Message.Join("\n", Message.Raw(choice.Description),
                Message.Raw(ReadVestigeSets(item, card, _comps))).Resolve();
        }

        internal static string ReadVestigeSets(TreeItem item, CardUI card, DraftReadContext context)
            => ReadVestigeSets(item, card.VestigeIcons.Where(icon => icon != null && icon.gameObject.activeSelf
                && icon.VestigeSetState != null).Select(icon => icon.VestigeSetState), card.OwnerEntHandle, context);

        internal static string ReadVestigeSets(TreeItem item, IEnumerable<VestigeSetState> states,
            EntityHandle owner, DraftReadContext context)
        {
            var names = new List<Message>();
            int index = 0;
            foreach (var state in states)
            {
                string id = item.Id + ":set:" + state.vestigeSetData.Guid;
                TreeItem set;
                if (index < item.Children.Count && item.Children[index].Id == id)
                    set = (TreeItem)item.Children[index];
                else
                {
                    // Membership is stable for a card; discard only a changed suffix on a native refresh.
                    while (item.Children.Count > index) item.Remove(item.Children[index], destroy: true);
                    set = item.Add(new TreeItem(id));
                }
                string name = GameText.Key(state.vestigeSetData.HelperData.NameKey);
                names.Add(Message.Raw(name));
                set.Label = name;
                var data = state.vestigeSetData;
                InkboundAccess.Buffers.ItemBufferSources.Set(set, () => data, () => owner);
                index++;
            }
            while (item.Children.Count > index) item.Remove(item.Children[index], destroy: true);
            if (names.Count > 0) names.Insert(0, Message.Raw(Loc.T("items.sets_header")));
            return Message.Join("\n", names.ToArray()).Resolve();
        }

        private static readonly List<RarityType> _passiveRarities = new List<RarityType>();
        internal static bool CanReplace(int slot) => _screen != null && _comps != null && _screen.chosenAbilityForDraft != null
            && Enumerable.Contains(_comps.abilityDraftDbRo.GetAllowedLocationIndicesForAbilityUnlockDraft(_comps.networkRo.LocalEntityHandleInWorld,
                _screen.pendingChooseAbilityInteractable, _screen.chosenAbilityForDraft.Guid), slot);

        internal static (string label, string description) BindingCard(CardUI card)
        {
            var choice = new Choice();
            Read(choice, card, false);
            return (choice.Label, choice.Description);
        }
        private static string Banner(UnityEngine.GameObject banner)
        {
            var parts = new List<Message>();
            foreach (var text in banner.GetComponentsInChildren<TMPro.TMP_Text>()) parts.Add(Message.Raw(GameText.Of(text)));
            return Message.Join("\n", parts.ToArray()).Resolve();
        }

        internal static void Tick() => Guard(() =>
        {
            if (!_draft) return;
            if (_rerollPending && _screen != null && _visual != null)
            {
                if (_rerollHasChoices && Ready) FinishReroll();
                return;
            }
            if (_visual == null || _screen == null || _screen.IsClosing)
            {
                Remove();
                _draft = false;
                return;
            }
            if (!_visual.IsVisible() || !_visual.IsTweenableActive)
            {
                return;
            }
            if (_root == null)
            {
                if (Ready) Build();
                return;
            }
            if (_choicesPending)
            {
                if (!Ready) return;
                bool vestiges = _visual.mode == UpgradeDraftScreenVisual.DraftMode.Item;
                var choices = CreateChoices(vestiges);
                UIManager.Instance.Batch(() =>
                {
                    var focus = UIManager.Instance.CaptureFocus(_root);
                    if ((_list is Tree) != vestiges)
                    {
                        _root.RemoveChild(_list, destroy: true);
                        _list = vestiges ? (Container)new Tree("upgradedraft:choices") : new ListWidget("upgradedraft:choices");
                        _root.Add(_list, 0);
                    }
                    FillList(_list, choices, announce: null);
                    Choices.Clear(); Choices.AddRange(choices);
                    _choicesPending = _dirty = false;
                    // Equivalent choices restore silently; a removed focused choice announces where focus lands.
                    if (focus != null) UIManager.Instance.RestoreFocus(_root, focus);
                });
            }
            if (!_dirty) return;
            UIManager.Instance.Batch(() =>
            {
                foreach (var choice in Choices)
                {
                    var card = Resolve(choice.Id);
                    if (card == null) continue;
                    string previous = choice.Label;
                    Read(choice, card, choice.Widget is StaticText);
                    choice.Widget.Refresh();
                    if (previous != choice.Label && choice.Widget.HasFocus) choice.Widget.Announce();
                }
            });
            _dirty = false;
        });

        private static void Remove()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
            _list = null;
            _rerollPending = _rerollHasChoices = false;
            _choicesPending = false;
            Choices.Clear();
        }

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[UpgradeDraftScreen] {e}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), "OnRegisterVisual")]
        private static void Register(GameScreen __instance, UpgradeDraftScreenVisual visual, GameScreen.Components comps) => Guard(() =>
        {
            Remove();
            _draft = false;
            _screen = __instance;
            _visual = visual;
            _comps = DraftReadContext.Capture(comps);
            GameText.Localization = comps.localizationRo;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(UpgradeDraftScreenVisual), nameof(UpgradeDraftScreenVisual.Set))]
        private static void Set(UpgradeDraftScreenVisual __instance, List<RarityType> setPassiveRarities) => Guard(() =>
        {
            if (__instance != _visual) return;
            bool refreshing = _rerollPending && _root != null;
            _choicesPending = !refreshing && _root != null;
            _generation++;
            _passiveRarities.Clear();
            _passiveRarities.AddRange(setPassiveRarities);
            _draft = _dirty = true;
            if (refreshing) _rerollHasChoices = true;
        });

        [HarmonyPrefix, HarmonyPatch(typeof(GameScreen), "OnRerollSelected")]
        private static void Rerolling(GameScreen __instance, EntityHandle interactableHandle, EntityHandle draftContextHandle, GameScreen.Components comps) => Guard(() =>
        {
            if (__instance != _screen) return;
            var player = comps.networkRo.LocalEntityHandle;
            bool allowed;
            switch (__instance.draftMode)
            {
                case UpgradeDraftScreenVisual.DraftMode.AbilityUpgrade:
                    allowed = AbilityDraftHelper.CanRerollAbilityUpgradeDraft(player, interactableHandle, comps.abilityDraftDbRo, comps.worldGenerationDbRo, comps.inventoryDbRo, comps.assetLibrary); break;
                case UpgradeDraftScreenVisual.DraftMode.Ability:
                    allowed = AbilityDraftHelper.CanRerollAbilityUnlockDraft(player, interactableHandle, comps.abilityDraftDbRo, comps.worldGenerationDbRo, comps.inventoryDbRo, comps.assetLibrary); break;
                case UpgradeDraftScreenVisual.DraftMode.Item:
                    allowed = ItemDraftHelper.CanReroll(player, draftContextHandle, comps.worldStateRo, comps.assetLibrary); break;
                case UpgradeDraftScreenVisual.DraftMode.AbilityAscension:
                    allowed = AbilityAscensionDraftHelper.CanRerollAbilityAscensionDraft(player, interactableHandle, comps.abilityAscensionDraftDbRo, comps.abilityDbRo, comps.worldGenerationDbRo, comps.inventoryDbRo, comps.assetLibrary); break;
                case UpgradeDraftScreenVisual.DraftMode.StatusEffectPassive:
                    allowed = StatusEffectHelper.CanRerollPassiveDraft(player, interactableHandle, comps.abilityDraftDbRo, comps.worldGenerationDbRo, comps.inventoryDbRo, comps.assetLibrary); break;
                default: allowed = false; break;
            }
            if (allowed) BeginReroll();
        });

        // Refresh on each local draft/reroll, including a new run using the same visual instance.
        [HarmonyPrefix, HarmonyPatch(typeof(GameScreen), "HandleEventOpenUpgradeDraftScreen")]
        private static void Opening(GameScreen __instance, EventOpenUpgradeDraftScreen ev, GameScreen.Components comps) => Guard(() =>
        {
            if (__instance == _screen && !comps.networkRo.LocalEntityHandle.IsInvalid
                && comps.networkRo.LocalEntityHandle == ev.SourceEntityHandle)
                _comps = DraftReadContext.Capture(comps);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(UpgradeDraftScreenVisual), nameof(UpgradeDraftScreenVisual.UpdatePurchasedState))]
        private static void Purchased(UpgradeDraftScreenVisual __instance) { if (__instance == _visual) _dirty = true; }

        [HarmonyPostfix, HarmonyPatch(typeof(UpgradeDraftScreenVisual), nameof(UpgradeDraftScreenVisual.OnDestroyInternal))]
        private static void Destroy(UpgradeDraftScreenVisual __instance) => Guard(() =>
        {
            if (__instance != _visual) return;
            Remove();
            _draft = false;
            _screen = null;
            _comps = null;
            _visual = null;
        });
    }
}
