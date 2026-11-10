using InkboundAccess.Buffers;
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
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.SharedDataLoader;
using Button = InkboundAccess.UI.Widgets.Button;
using GameScreen = ShinyShoe.EndRunScreen;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Screens
{
    /// <summary>End-run review, with native party/emote destinations and explicit-card inspection.</summary>
    [HarmonyPatch]
    public static class EndRunScreen
    {
        private sealed class State
        {
            internal Panel Root;
            internal Tree Tree;
            internal GameScreen Screen;
            internal bool Mounted, Pending;
            internal UIManager.FocusCapture Focus;
            internal HashSet<string> Expanded;
        }

        private static readonly Dictionary<BaseScreenVisual, State> Open = new Dictionary<BaseScreenVisual, State>();

        private static State Get(BaseScreenVisual visual)
        {
            if (!Open.TryGetValue(visual, out var state)) Open.Add(visual, state = new State());
            return state;
        }

        private static bool Ready(BaseScreenVisual visual, State state) => visual != null && visual.IsVisible()
            && visual.IsInteractable()
            && (state.Screen == null || state.Screen.IsOpen()) && !state.Pending
            && state.Root != null && !state.Root.Destroyed && UIManager.Instance?.ActiveRoot == state.Root;

        private static State Begin(BaseScreenVisual visual, string id, string title, float layer)
        {
            var state = Get(visual);
            if (state.Root != null)
            {
                state.Focus = state.Focus ?? UIManager.Instance?.CaptureFocus(state.Root);
                if (state.Expanded == null)
                    state.Expanded = new HashSet<string>(state.Tree.Walk().OfType<TreeItem>().Where(w => w.Expanded).Select(w => w.Id));
                state.Tree.ClearChildren();
                state.Pending = false;
                state.Root.Label = state.Tree.Label = title;
                return state;
            }
            state.Root = new Panel(id)
            {
                Layer = layer, Label = title, TrapInput = true,
                Hidden = new Dynamic<bool>(() => visual == null || !visual.IsVisible()
                    || (visual is CardScreenVisual card && !card.FromExplicitClick)
                    || (state.Screen != null && !state.Screen.IsOpen())),
                Enabled = new Dynamic<bool>(() => visual != null && visual.IsInteractable() && !state.Pending),
            };
            state.Tree = state.Root.Add(new Tree(id + ":tree") { Label = title });
            return state;
        }

        private static TreeItem Row(Container parent, string id, string label, string description = "") =>
            parent.Add(new TreeItem(parent.Id + ":" + id) { Label = label, Description = description });

        private static void Action(Panel root, BaseScreenVisual visual, State state, string id,
            GameUIButton native, Func<string> fallback, bool leaves = false)
        {
            if (root.Children.Any(w => w.Id == root.Id + ":" + id)) return;
            var button = new Button(root.Id + ":" + id, () => Guard(() =>
            {
                if (state.Root != root || !Ready(visual, state) || native == null) return;
                if (GameButtons.Click(native) && leaves) state.Pending = true;
            }))
            {
                Label = new Dynamic<string>(() => string.IsNullOrEmpty(GameText.Label(native)) ? fallback() : GameText.Label(native)),
            }.Mirror(native);
            button.Enabled = new Dynamic<bool>(() => Ready(visual, state) && native != null && native.CanBeActivated());
            root.Add(button);
        }

        private static void CloseAction(BaseScreenVisual visual, State state, System.Action close)
        {
            var root = state.Root;
            if (root.Children.Any(w => w.Id == root.Id + ":close")) return;
            System.Action activate = () => Guard(() =>
            {
                if (state.Root != root || !Ready(visual, state)) return;
                state.Pending = true;
                close();
            });
            root.Add(new Button(root.Id + ":close", activate) { Label = GameText.DialogOption("Close") });
            root.Bind(new InkboundAccess.Input.InputBinding
            {
                Id = "Close", Key = UnityEngine.InputSystem.Key.Escape, Phase = InkboundAccess.Input.InputPhase.Press, AllowRepeat = false,
                Description = "endrun.close", Action = e => { e.Prevent(); activate(); },
            });
        }

        internal static void Tick() => Guard(() =>
        {
            foreach (var pair in Open.ToArray())
            {
                var visual = pair.Key;
                var state = pair.Value;
                if (visual == null || (state.Screen != null && !state.Screen.IsOpen()))
                {
                    Remove(state); Open.Remove(visual); continue;
                }
                if (state.Root == null) continue;
                if (state.Expanded != null)
                {
                    foreach (var row in state.Tree.Walk().OfType<TreeItem>())
                        if (state.Expanded.Contains(row.Id)) row.Expand(silent: true, skipAnnouncement: true);
                    if (state.Focus != null) UIManager.Instance?.RestoreFocus(state.Root, state.Focus, announce: false);
                    state.Focus = null; state.Expanded = null;
                }
                // Visibility can precede native input readiness during the opening transition.
                // Mounting gives focus and announces the path, so wait until it is usable.
                if (!state.Mounted && visual.IsVisible() && visual.IsInteractable()
                    && (!(visual is CardScreenVisual card) || card.FromExplicitClick)
                    && UIManager.Instance != null)
                {
                    state.Mounted = true;
                    UIManager.Instance.Add(state.Root);
                }
                else if (state.Mounted) state.Root.Refresh();
            }
            if (!HasResults)
                foreach (var pair in Open.Where(p => !(p.Key is EndRunScreenVisual)).ToArray())
                {
                    Remove(pair.Value); Open.Remove(pair.Key);
                }
        });

        private static void Remove(State state)
        {
            if (state.Root != null && !state.Root.Destroyed) state.Root.RemoveFromParent(destroy: true);
            state.Root = null; state.Tree = null; state.Mounted = state.Pending = false;
            state.Focus = null; state.Expanded = null;
        }

        private static void Guard(System.Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError("[EndRunScreen] " + e); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), "OnRegisterVisual")]
        private static void Register(GameScreen __instance, EndRunScreenVisual visual, GameScreen.Components comps) => Guard(() =>
        {
            Get(visual).Screen = __instance;
            GameText.Localization = comps.localizationRo;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(EndRunScreenVisual), nameof(EndRunScreenVisual.Set))]
        private static void Set(EndRunScreenVisual __instance, EntityHandle playerEntHandle, WorldState.IReadonly worldStateRo,
            LocalizationSystem.State.IReadonly localizationRo, AssetLibrary assetLibrary,
            IReadOnlyList<PlayerSuperlativeEndRunEntry> superlativeEndRunEntries) => Guard(() =>
        {
            var visual = __instance;
            GameText.Localization = localizationRo;
            var state = Begin(visual, "endrun", Loc.T("endrun.title"), 50);
            var summaryLines = new List<Message>();
            if (visual.victoryLabel.gameObject.activeSelf)
                summaryLines.Add(Message.Raw(GameText.Of(visual.victoryLabel)));
            if (visual.defeatLabel.gameObject.activeSelf)
                summaryLines.Add(Message.Raw(GameText.Of(visual.defeatLabel)));
            string subtitle = GameText.Of(visual.subtitleTextLocEvent);
            if (!string.IsNullOrWhiteSpace(subtitle))
                summaryLines.Add(Message.Raw(subtitle));
            bool daily = visual.dailyChallengeVictoryScoreContainer.activeSelf || visual.dailyChallengeDefeatScoreContainer.activeSelf;
            if (!daily)
                summaryLines.Add(Message.Raw(GameText.Of(visual.currentDiveLocEvent)));
            if (visual.authoredChallengeContainer.activeSelf)
                summaryLines.Add(Message.Raw(GameText.Of(visual.authoredChallengeLocEvent)));
            Row(state.Tree, "summary", Loc.T("endrun.summary", new { lines = Message.Join("\n", summaryLines.ToArray()) }));
            if (daily)
            {
                var score = Row(state.Tree, "daily", GameText.UI("UI_RunTypeVisualData_DailyChallengeTitle"));
                var total = visual.dailyChallengeScoreLocEvents.FirstOrDefault(e => e != null);
                if (total != null) Row(score, "total", GameText.Of(total));
                if (visual.dailyChallengeVictoryScoreContainer.activeSelf)
                {
                    Row(score, "victory", GameText.Of(visual.dailyChallengeVictoryScoreLocEvent));
                    Row(score, "glyphs", GameText.Of(visual.dailyChallengeGlyphsScoreLocEvent));
                    Row(score, "kwillings", GameText.Of(visual.dailyChallengeKwillingsScoreLocEvent));
                    Row(score, "hp", GameText.Of(visual.dailyChallengeHpScoreLocEvent));
                }
                Row(score, "explanation", GameText.Key(visual.dailyTitleKey), GameText.Key(visual.dailyDescriptionKey));
            }
            var accolades = Row(state.Tree, "accolades", Loc.T("endrun.accolades"));
            var accoladePlayers = new Dictionary<EntityHandle, TreeItem>();
            // Match native entry/UI indices; never retain the game's pooled entry list.
            int accoladeCount = Math.Min(visual.superlativeUIs.Count, Math.Max(1, superlativeEndRunEntries.Count));
            for (int index = 0; index < accoladeCount; index++)
            {
                var accolade = visual.superlativeUIs[index];
                if (accolade == null || !accolade.gameObject.activeSelf) continue;
                if (superlativeEndRunEntries.Count > 0 && accolade.fullDisplayContainer.activeSelf)
                {
                    var owner = superlativeEndRunEntries[index].entityHandle;
                    if (!accoladePlayers.TryGetValue(owner, out var player))
                    {
                        player = Row(accolades, "player:" + index, GameText.Of(accolade.playerNameLabel));
                        accoladePlayers.Add(owner, player);
                    }
                    Row(player, index.ToString(), GameText.Of(accolade.accoladeLocEvent), GameText.Of(accolade.explainerLocEvent));
                }
                else Row(accolades, index.ToString(), GameText.Of(accolade.noRecordLocEvent));
            }
            ReadBuild(Row(state.Tree, "build", Loc.T("endrun.build")), visual.partyDetailEntryUI, worldStateRo, localizationRo, assetLibrary);
            if (visual.viewPartyDetailsButton.gameObject.activeSelf)
                Row(state.Tree, "party", Loc.T("endrun.party"));
            Action(state.Root, visual, state, "continue", visual.hubButton, () => GameText.DialogOption("Continue"), leaves: true);
            Action(state.Root, visual, state, "party", visual.viewPartyDetailsButton, () => GameText.UI("UI_EndRunScreen_ViewPartyDetails"));
            Action(state.Root, visual, state, "emotes", visual.emoteButton, () => GameText.UI("UI_MenuBar_EmoteTitle"));
            state.Root.BindGameAction("OpenEmotes", e => { e.Prevent(); Guard(() => GameButtons.Click(visual.emoteButton)); },
                "emotes.open", e => Ready(visual, state) && visual.emoteButton.CanBeActivated());
        });

        // Native Set fills the results before SetPlayerPreview fills the player labels.
        [HarmonyPostfix, HarmonyPatch(typeof(EndRunScreenVisual), nameof(EndRunScreenVisual.SetPlayerPreview))]
        private static void Player(EndRunScreenVisual __instance, string playerName, int locationIndex) => Guard(() =>
        {
            if (!Open.TryGetValue(__instance, out var state) || state.Tree == null) return;
            var party = state.Tree.Children.FirstOrDefault(w => w.Id == state.Tree.Id + ":party") as TreeItem;
            if (party == null) return;
            string id = $"{locationIndex}";
            var row = party.Children.FirstOrDefault(w => w.Id == party.Id + ":" + id);
            string name = TextUtil.StripRichText(playerName.Trim());
            string label = locationIndex == 0 ? Loc.T("endrun.you", new { name }) : name;
            if (row == null) Row(party, id, label);
            else row.Label = label;
        });

        private static void ReadBuild(TreeItem parent, PartyDetailEntryUI entry, WorldState.IReadonly world,
            LocalizationSystem.State.IReadonly localization, AssetLibrary assets)
        {
            var owner = entry.ownerEntHandle;
            if (world == null || !owner.IsValid || !world.GetUnitCombatDBRo().GetHasEntity(owner)) return;
            if (entry.CharacterClassData != null)
            {
                var aspect = Row(parent, "aspect", Loc.T("endrun.aspect", new { name = GameText.Key(entry.CharacterClassData.NameKey) }));
                var description = Message.Raw(GameText.Format(entry.CharacterClassData.DescriptionKey, null));
                var passive = Message.Empty;
                if (entry.ClassPassiveData != null)
                    using (StatusEffectDataLocalizationContext.GetFromPool(entry.ClassPassiveData, owner, owner, world, assets, out var context))
                        passive = Message.Raw(Loc.T("endrun.passive", new
                        {
                            name = GameText.Key(entry.ClassPassiveData.NameKey),
                            description = GameText.Format(entry.ClassPassiveData.DescriptionKey, context),
                        }));
                aspect.Description = Message.Join("\n", description, passive).Resolve();
            }
            if (entry.TrinketData != null)
                using (TrinketDataLocalizationContext.GetFromPool(owner, entry.TrinketData, DamagePreviewType.None, world, assets, out var context))
                    ItemBufferSources.Trinket(Row(parent, "trinket", Loc.T("endrun.trinket", new { name = GameText.Key(entry.TrinketData.NameKey) }),
                        GameText.WithKeywords(GameText.Format(entry.TrinketData.DescriptionKey, context), entry.TrinketData.AdditionalHelperDatas,
                            context, sourceKey: entry.TrinketData.DescriptionKey, assets: assets)), () => entry.TrinketData, () => owner);
            var bindings = Row(parent, "bindings", GameText.UI("UI_Logbook_CollectionsAbilityHeader"));
            var abilities = world.GetAbilityDBRo();
            foreach (var ui in entry.abilityUIs.Where(a => a != null && a.AbilityData != null && a.AbilityHandle.IsValid))
            {
                var data = ui.AbilityData;
                var handle = ui.AbilityHandle;
                var row = Row(bindings, ui.AbilityLocationIndex.ToString(), Loc.T("hud.binding_slot", new { slot = ui.AbilityLocationIndex + 1, name = GameText.Key(data.NameKey) }));
                BindingArtwork.Bind(row, () => ui != null ? ui.AbilityData : null,
                    () => BindingArtwork.Alternate(ui != null ? ui.AbilityData : null, owner,
                        WorldModel.Application?.WorldClient.GetPredictedWorldStateRo()), () => owner,
                    () => ui != null ? ui.AbilityHandle : Handle<AbilityInUse>.Invalid);
                int will = data.GetUnadjustedCostForResource(ResourceType.ManaPoints);
                foreach (var cost in UnitResourceDBHelper.GetAbilityAdjustedResourceCosts(data, owner, world.GetUnitCombatDBRo(), abilities))
                    if (cost.ResourceType == ResourceType.ManaPoints) will = cost.Amount;
                using (AbilityDataLocalizationContext.GetFromPool(data, handle, owner, owner, DamagePreviewType.AbilityState, world, localization, assets, out var context))
                    row.Description = Message.Join("\n", Message.Raw(GameText.WillCost(will)), Message.Raw(GameText.Cooldown(data.CooldownTurnCount)),
                        Message.Raw(GameText.Format(data.DescriptionKey, context)), Message.Raw(abilities.GetAbilityAscended(owner, handle) ? Loc.T("hud.ascended") : "")).Resolve();
                row.Description = GameText.BindingKeywords(row.Description.Get(), data, owner, world, assets);
                int index = 0;
                foreach (var upgrade in abilities.GetUpgrades(owner, handle))
                    if (assets.TryGetData<Data.AbilityUpgradeData>(upgrade.GetAbilityUpgradeGuid(), out var augment))
                        using (StatusEffectDataLocalizationContext.GetFromPool(augment.StatusEffect, owner, owner, world, assets, out var context))
                        {
                            var child = Row(row, "augment:" + index++, Message.Join("\n", Message.Raw(GameText.Key(augment.StatusEffect.NameKey)),
                                Message.Raw(TextUtil.StripRichText(ui.rarityVisualData.GetNameKey(upgrade.GetRarity())?.GetLocalizedString()))).Resolve(),
                                GameText.WithKeywords(GameText.Format(augment.StatusEffect.DescriptionKey, context), augment.StatusEffect.GetAdditionalHelperDatas(),
                                    context, sourceKey: augment.StatusEffect.DescriptionKey, assets: assets));
                            ItemBufferSources.Effect(child, () => augment.StatusEffect, () => owner, () => augment.Rarity,
                                () => ui != null ? ui.AbilityData?.AssetAddressIconLarge : null);
                        }
                row.SetFocusSound(() => ui.GetGameUIButton()?.PlayHoverAudio());
            }
            var consumables = Row(parent, "consumables", GameText.UI("UI_Logbook_CollectionsConsumableHeader"));
            var vestiges = Row(parent, "vestiges", GameText.UI("UI_Logbook_CollectionsEquipmentHeader"));
            for (int i = 0; i < entry.inventoryItemUIs.Count; i++)
            {
                var ui = entry.inventoryItemUIs[i];
                bool consumable = i < 2;
                int slot = consumable ? i + 1 : i - 1;
                var row = Row(consumable ? consumables : vestiges, i.ToString(), Loc.T(consumable ? "hud.empty_consumable" : "hud.empty_vestige", new { slot }));
                if (ui == null || !(ui.ItemData is Data.EquipmentData equipment) || !ui.ItemEntityHandle.IsValid) continue;
                ItemBufferSources.Inventory(row, () => ui, () => owner);
                row.Label = Message.Join("\n", Message.Raw(Loc.T(consumable ? "hud.consumable_slot" : "hud.vestige_slot", new { slot, name = GameText.Key(equipment.NameKey) })),
                    Message.Raw(TextUtil.StripRichText(ui.rarityVisualData.GetNameKey(equipment.Rarity)?.GetLocalizedString()))).Resolve();
                var stats = equipment.GetEquipmentAttributeStatEntries().Where(s => s.IsPrimaryAttribute).Select(s => (data: s.StatData, amount: s.Value)).ToList();
                var db = world.GetEquipmentDBRo();
                if (db.GetHasEntity(ui.ItemEntityHandle))
                    foreach (var stat in db.GetEquipmentDynamicStats(ui.ItemEntityHandle).GetDynamicStatsRo())
                        if (assets.TryGetData<Data.StatData>(stat.StatDataGuid, out var data)) stats.Add((data, stat.StatValue));
                var parts = stats.GroupBy(s => s.data.Guid).Select(g => Message.Raw(Loc.T("swap.stat", new { amount = g.Sum(s => s.amount).ToString("+0;-#;0"), stat = GameText.Key(g.First().data.NameKey) }))).ToList();
                using (EquipmentDataLocalizationContext.GetFromPool(owner, equipment, ui.ItemEntityHandle, DamagePreviewType.EquipmentData, world, assets, out var context))
                    parts.Add(Message.Raw(GameText.Format(equipment.DescriptionKey, context)));
                row.Description = Message.Join("\n", parts.ToArray()).Resolve();
                row.Description = GameText.EquipmentKeywords(row.Description.Get(), equipment, owner, world, assets);
                row.SetFocusSound(() => ui.GetGameUIButton()?.PlayHoverAudio());
            }
            var sets = Row(parent, "sets", GameText.UI("UI_HudInspectScreen_VestigeSets"));
            foreach (var icon in entry.vestigeIconUIs.Where(i => i != null && i.VestigeSetState != null))
                using (UnitEntityLocalizationContext.GetFromPool(owner, owner, DamagePreviewType.None, assets, world, out var context))
                    ItemBufferSources.Set(Row(sets, icon.VestigeSetState.vestigeSetData.Guid,
                        GameText.Key(icon.VestigeSetState.vestigeSetData.HelperData.NameKey)),
                        () => icon != null ? icon.VestigeSetState?.vestigeSetData : null, () => owner);
        }

        private static bool HasResults => Open.Any(p => p.Key is EndRunScreenVisual && p.Value.Root != null && (p.Value.Screen == null || p.Value.Screen.IsOpen()));

        [HarmonyPostfix, HarmonyPatch(typeof(PartyDetailsScreenVisual), nameof(PartyDetailsScreenVisual.Clear))]
        private static void ClearParty(PartyDetailsScreenVisual __instance) => Guard(() =>
        {
            // Native Clear is the first step of repopulating the party details on open.
            if (Open.TryGetValue(__instance, out var state) && state.Root != null)
                Begin(__instance, "endrun:partydetails", GameText.UI("UI_EndRunScreen_ViewPartyDetails"), 60);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(PartyDetailsScreenVisual), nameof(PartyDetailsScreenVisual.Set),
            typeof(int), typeof(EntityHandle), typeof(WorldEngine.IReadonly), typeof(WorldState.IReadonly),
            typeof(IReadOnlyList<ClientUnitState.ClientUnitStatusEffectStateData>), typeof(LocalizationSystem.State.IReadonly), typeof(AssetLibrary))]
        private static void Party(PartyDetailsScreenVisual __instance, int index, WorldState.IReadonly worldStateRo,
            LocalizationSystem.State.IReadonly localizationRo, AssetLibrary assetLibrary) => Guard(() =>
        {
            if (!HasResults) return;
            GameText.Localization = localizationRo;
            var state = PartyRoot(__instance);
            var entry = __instance.partyDetailEntryUIs[index];
            var manager = UIManager.Instance;
            var focus = manager?.CaptureFocus(state.Tree);
            System.Action refresh = () =>
            {
                var row = state.Tree.Children.FirstOrDefault(w => w.Id == state.Tree.Id + ":" + index) as TreeItem
                    ?? Row(state.Tree, $"{index}", GameText.Of(entry.playerName));
                row.Label = GameText.Of(entry.playerName);
                row.ClearChildren();
                ReadBuild(row, entry, worldStateRo, localizationRo, assetLibrary);
                if (focus != null) manager.RestoreFocus(state.Tree, focus, announce: false);
            };
            if (manager != null) manager.Batch(refresh, announce: false); else refresh();
        });

        [HarmonyPostfix, HarmonyPatch(typeof(PartyDetailsScreenVisual), nameof(PartyDetailsScreenVisual.Set), typeof(int), typeof(string))]
        private static void MissingPartyMember(PartyDetailsScreenVisual __instance, int index, string characterDisplayName) => Guard(() =>
        {
            if (!HasResults) return;
            var state = PartyRoot(__instance);
            var old = state.Tree.Children.FirstOrDefault(w => w.Id == state.Tree.Id + ":" + index);
            if (old != null)
            {
                var manager = UIManager.Instance;
                var focus = manager?.CaptureFocus(old);
                System.Action refresh = () =>
                {
                    old.Label = TextUtil.StripRichText(characterDisplayName);
                    old.ClearChildren();
                    if (focus != null) manager.RestoreFocus(old, focus, announce: false);
                };
                if (manager != null) manager.Batch(refresh, announce: false); else refresh();
            }
            else Row(state.Tree, $"{index}", TextUtil.StripRichText(characterDisplayName));
        });

        private static State PartyRoot(PartyDetailsScreenVisual visual)
        {
            var state = Get(visual);
            if (state.Root != null) return state;
            state = Begin(visual, "endrun:partydetails", GameText.UI("UI_EndRunScreen_ViewPartyDetails"), 60);
            CloseAction(visual, state, () => visual.OnXButtonPressed?.Invoke());
            return state;
        }

        // Copy formatted text before the game's pooled localization context is released.
        [HarmonyPatch]
        private static class CardDetails
        {
            [HarmonyTargetMethods]
            private static IEnumerable<System.Reflection.MethodBase> Targets() => typeof(CardScreenVisual)
                .GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly)
                .Where(m => m.Name == nameof(CardScreenVisual.Set));

            [HarmonyPostfix]
            private static void Set(CardScreenVisual __instance, bool __result, object[] __args) => Guard(() =>
            {
                if (!HasResults || !__result) return;
                var context = __args.OfType<ILocalizationParameterContext>().FirstOrDefault();
                var card = __instance.card;
                var state = Begin(__instance, "endrun:card", GameText.Of(card.titleLabel), 70);
                var row = Row(state.Tree, "details", GameText.Of(card.titleLabel));
                ItemBufferSources.Card(row, () => __instance != null ? __instance.card : null);
                row.Description = Message.Join("\n", Message.Raw(card.abilityAreaParent.activeSelf ? GameText.Of(card.abilityCostLocEvent) : ""),
                    Message.Raw(card.cooldownArea.activeSelf ? GameText.Of(card.cooldownLocEvent) : ""),
                    Message.Raw(GameText.Prepared(card.descriptionLabel.text, context))).Resolve();
                foreach (var icon in card.VestigeIcons.Where(i => i != null && i.gameObject.activeSelf && i.VestigeSetState != null))
                    Row(row, icon.VestigeSetState.vestigeSetData.Guid, GameText.Key(icon.VestigeSetState.vestigeSetData.HelperData.NameKey));
                var app = WorldModel.Application;
                var world = app?.GetWorldClientRo().GetPredictedWorldStateRo();
                if (world != null)
                {
                    if (card.AbilityData != null) row.Description = GameText.BindingKeywords(row.Description.Get(), card.AbilityData, card.OwnerEntHandle, world, app.AssetLibrary);
                    else if (card.ItemData is Data.EquipmentData equipment) row.Description = GameText.EquipmentKeywords(row.Description.Get(), equipment, card.OwnerEntHandle, world, app.AssetLibrary);
                    else if (card.PassiveStatusEffectData != null) row.Description = GameText.EffectKeywords(row.Description.Get(), card.PassiveStatusEffectData, card.OwnerEntHandle, world, app.AssetLibrary);
                }
                CloseAction(__instance, state, () => __instance.OnCloseScreen?.Invoke());
            });
        }

        [HarmonyPostfix, HarmonyPatch(typeof(CardScreenVisual), nameof(CardScreenVisual.Clear))]
        private static void ClearCard(CardScreenVisual __instance) => Guard(() =>
        {
            if (Open.TryGetValue(__instance, out var state)) Remove(state);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        {
            if (Open.TryGetValue(__instance, out var state)) { Remove(state); Open.Remove(__instance); }
        });
    }
}
