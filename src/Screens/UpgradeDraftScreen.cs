using InkboundAccess.Buffers;
using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Events;
using InkboundAccess.Exploration;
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
        private static (CurrencyType currencyType, int amount) _rerollCost;
        private static readonly List<Choice> Choices = new List<Choice>();

        private sealed class Choice
        {
            internal string Id, Label, Description;
            internal Widget Widget;
        }

        internal static bool Ready => _draft && _screen != null && !_screen.IsClosing && _visual != null
            && DraftPresentation.CanBrowse(_visual);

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
                        if (CanChoose(id))
                        {
                            DraftPresentation.PrepareForAction(_visual);
                            DraftSubmission.Submit(_root, () => Ready && generation == _generation && CanChoose(id),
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
                        && CanChoose(id));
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
                    if (choices[i].Widget is IActivatable && CanChoose(choices[i].Id)) { list.DefaultIndex = i; break; }
            }
        }

        private static void AddAction(Panel root, string id, GameUIButton gameButton, Func<string> label)
        {
            var widget = new Button("upgradedraft:" + id, () => Guard(() =>
            {
                if (!_rerollPending && Ready && _root == root) Activate(gameButton);
            })) { Label = new Dynamic<string>(label) }.Mirror(gameButton);
            widget.Enabled = new Dynamic<bool>(() => !_rerollPending && Ready && CanAct(gameButton));
            root.Add(widget);
            if (id == "reroll") widget.QuickNav(Key.R);
        }

        private static void Activate(GameUIButton button)
        {
            if (_rerollPending || !Ready || button == null || !CanAct(button)) return;
            int generation = _generation;
            var root = _root;
            DraftPresentation.PrepareForAction(_visual);
            DraftSubmission.Submit(root, () => Ready && generation == _generation && _root == root && CanAct(button),
                () => GameButtons.Click(button));
        }

        // Native buttons keep the affordability of their last refresh, so also ask the game's current rules.
        private static bool CanAct(GameUIButton button) => button.CanBeActivated()
            && (button != _visual.rerollButton || CanReroll());

        private static bool CanChoose(string id)
        {
            var card = Resolve(id);
            return card != null && card.Button.CanBeActivated() && ItemAllowed(card);
        }

        private static bool ItemAllowed(CardUI card) => _visual.mode != UpgradeDraftScreenVisual.DraftMode.Item
            || ItemDraftHelper.CanDraftItem(_comps.networkRo.LocalEntityHandle, _visual.draftContextHandle,
                card.ItemEntityHandle, _comps.worldStateRo, _comps.assetLibrary);

        private static bool CanReroll() => RerollAllowed(_screen.draftMode, _visual.interactableHandle,
            _visual.draftContextHandle, _comps);

        private static bool RerollAllowed(UpgradeDraftScreenVisual.DraftMode mode, EntityHandle interactable,
            EntityHandle draftContext, DraftReadContext context)
        {
            var player = context.networkRo.LocalEntityHandle;
            var world = context.worldStateRo;
            var assets = context.assetLibrary;
            switch (mode)
            {
                case UpgradeDraftScreenVisual.DraftMode.AbilityUpgrade:
                    return AbilityDraftHelper.CanRerollAbilityUpgradeDraft(player, interactable, context.abilityDraftDbRo,
                        world.GetWorldGenerationDBRo(), world.GetInventoryDBRo(), assets);
                case UpgradeDraftScreenVisual.DraftMode.Ability:
                    return AbilityDraftHelper.CanRerollAbilityUnlockDraft(player, interactable, context.abilityDraftDbRo,
                        world.GetWorldGenerationDBRo(), world.GetInventoryDBRo(), assets);
                case UpgradeDraftScreenVisual.DraftMode.Item:
                    return ItemDraftHelper.CanReroll(player, draftContext, world, assets);
                case UpgradeDraftScreenVisual.DraftMode.AbilityAscension:
                    return AbilityAscensionDraftHelper.CanRerollAbilityAscensionDraft(player, interactable,
                        world.GetAbilityAscensionDraftDBRo(), context.abilityDbRo, world.GetWorldGenerationDBRo(),
                        world.GetInventoryDBRo(), assets);
                case UpgradeDraftScreenVisual.DraftMode.StatusEffectPassive:
                    return StatusEffectHelper.CanRerollPassiveDraft(player, interactable, context.abilityDraftDbRo,
                        world.GetWorldGenerationDBRo(), world.GetInventoryDBRo(), assets);
                default: return false;
            }
        }

        private static bool CanRefreshNative => _draft && (!_rerollPending || _rerollHasChoices) && _comps != null
            && _screen != null && !_screen.IsClosing && _visual != null;

        private static bool TryGetItemDraft(out ShinyShoe.Ares.SharedSOs.ItemDraftData data)
        {
            data = null;
            return _visual.mode == UpgradeDraftScreenVisual.DraftMode.Item
                && _comps.worldStateRo.GetItemDraftDBRo().TryGetItemDraftDataGuidForActiveDraft(
                    _comps.networkRo.LocalEntityHandle, _visual.draftContextHandle, out string guid)
                && _comps.assetLibrary.TryGetData(guid, out data);
        }

        /// <summary>The player's currency, inventory or status effects changed: update native prices and availability.</summary>
        internal static void RefreshAvailability() => Guard(() =>
        {
            if (!CanRefreshNative) return;
            // The native update also refreshes the reroll button, through Purchased.
            if (UpdateItemPrices() || ItemAffordabilityChanged())
                _visual.UpdatePurchasedState(_comps.networkRo.LocalEntityHandle,
                    WorldModel.Application.WorldClient.GetWorldEngineRo(), _comps.worldStateRo, _comps.assetLibrary);
            else RefreshReroll();
        });

        /// <summary>The visual keeps its opening prices, but the game charges the current ones.</summary>
        private static bool UpdateItemPrices()
        {
            var entries = _visual.itemDraftEntries;
            // Free drafts keep their native -1 price.
            if (entries == null || !TryGetItemDraft(out var data) || !data.DoesDraftCostCurrency) return false;
            var player = _comps.networkRo.LocalEntityHandle;
            var units = _comps.worldStateRo.GetUnitCombatDBRo();
            int multiplier = units.GetHasEntity(player) ? units.GetFunctionalStat(player, StatDataGuids.ShopCostMultiplier) : 0;
            var costs = _comps.assetLibrary.GetOrLoadGlobalGameData().GetItemDraftCostData();
            if (entries.All(entry => entry.Cost == costs.CostForRarity(entry.ItemData.Rarity, multiplier))) return false;
            // The original entries belong to the game's draft event; replace rather than modify them.
            _visual.itemDraftEntries = entries.Select(entry => new ItemDraftHelper.DraftableItemDesc(entry.ItemEntityHandle,
                entry.ItemData, costs.CostForRarity(entry.ItemData.Rarity, multiplier), entry.Enabled,
                entry.StatEntryList, entry.StatusEffectEntryList)).ToList();
            return true;
        }

        private static bool ItemAffordabilityChanged()
        {
            var entries = _visual.itemDraftEntries;
            if (entries == null || !TryGetItemDraft(out _)) return false;
            var player = _comps.networkRo.LocalEntityHandle;
            long owned = _comps.worldStateRo.GetInventoryDBRo().GetCurrencyAmount(player, CurrencyType.Run);
            var drafted = new List<EntityHandle>();
            _comps.worldStateRo.GetItemDraftDBRo().TryGetDraftedItemsForActiveDraft(player, _visual.draftContextHandle, drafted);
            for (int i = 0; i < entries.Count && i < _visual.cards.Count; i++)
                if (_visual.cards[i].IsAffordable != (owned >= entries[i].Cost && !drafted.Contains(entries[i].ItemEntityHandle)))
                    return true;
            return false;
        }

        /// <summary>Repeats the reroll part of the native Set, the only place the game updates it.</summary>
        private static void RefreshReroll()
        {
            if (!CanRefreshNative || _visual.mode == UpgradeDraftScreenVisual.DraftMode.AbilityCheat) return;
            var visual = _visual;
            // Only item draft rerolls depend on a stat; other modes keep their price until the next roll.
            if (TryGetItemDraft(out var data) && _comps.worldStateRo.GetItemDraftDBRo().TryGetNumRollsForActiveDraft(
                _comps.networkRo.LocalEntityHandle, visual.draftContextHandle, out int rolls))
            {
                int amount = ItemDraftHelper.CalculateRerollCost(_comps.networkRo.LocalEntityHandle, rolls, data,
                    _comps.worldStateRo).amount;
                if (amount != _rerollCost.amount)
                {
                    _rerollCost.amount = amount;
                    visual.rerollCostTextLocEvent.SetIntVariable("cost", amount);
                    ScreenLifecycle.ContentChanged(visual);
                }
            }
            bool allowed = CanReroll();
            visual.rerollCostText.color = allowed ? visual.currencyVisualData.GetCurrencyColor(_rerollCost.currencyType)
                : visual.currencyVisualData.CostUnaffordableColor;
            visual.rerollButton.Button.interactable = allowed;
            visual.rerollButton.SetState(allowed ? GameUIButton.StateType.Enabled : GameUIButton.StateType.Disabled);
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
            int position = _visual.cards.IndexOf(card);
            RarityType? rarity = position >= 0 && position < _passiveRarities.Count ? _passiveRarities[position] : (RarityType?)null;
            var text = ItemPresentation.Card(card, _comps, comparison, rarity);
            choice.Label = text.label;
            choice.Description = text.description;
            if (choice.Widget is TreeItem item)
                choice.Description = Message.Join("\n", Message.Raw(choice.Description),
                    Message.Raw(ItemPresentation.ReadVestigeSets(item, card))).Resolve();
        }

        private static readonly List<RarityType> _passiveRarities = new List<RarityType>();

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
        internal static void Register(GameScreen __instance, UpgradeDraftScreenVisual visual, GameScreen.Components comps) => Guard(() =>
        {
            Remove();
            _draft = false;
            _screen = __instance;
            _visual = visual;
            _comps = DraftReadContext.Capture(comps);
            GameText.Localization = comps.localizationRo;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(UpgradeDraftScreenVisual), nameof(UpgradeDraftScreenVisual.Set))]
        private static void Set(UpgradeDraftScreenVisual __instance, List<RarityType> setPassiveRarities,
            (CurrencyType currencyType, int amount) setRerollCost) => Guard(() =>
        {
            if (__instance != _visual) return;
            bool refreshing = _rerollPending && _root != null;
            _choicesPending = !refreshing && _root != null;
            _generation++;
            _rerollCost = setRerollCost;
            _passiveRarities.Clear();
            _passiveRarities.AddRange(setPassiveRarities);
            _draft = _dirty = true;
            if (refreshing) _rerollHasChoices = true;
        });

        [HarmonyPrefix, HarmonyPatch(typeof(GameScreen), "OnRerollSelected")]
        private static void Rerolling(GameScreen __instance, EntityHandle interactableHandle, EntityHandle draftContextHandle, GameScreen.Components comps) => Guard(() =>
        {
            if (__instance != _screen) return;
            if (RerollAllowed(__instance.draftMode, interactableHandle, draftContextHandle, DraftReadContext.Capture(comps)))
                BeginReroll();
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
        private static void Purchased(UpgradeDraftScreenVisual __instance) => Guard(() =>
        {
            if (__instance != _visual) return;
            _dirty = true;
            RefreshReroll();
        });

        // Correct the prices first, so the cards are redrawn and read once.
        [HarmonyPrefix, HarmonyPatch(typeof(UpgradeDraftScreenVisual), nameof(UpgradeDraftScreenVisual.UpdatePurchasedState))]
        private static void Purchasing(UpgradeDraftScreenVisual __instance) => Guard(() =>
        {
            if (__instance == _visual && CanRefreshNative) UpdateItemPrices();
        });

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
