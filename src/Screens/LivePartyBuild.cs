using InkboundAccess.Buffers;
using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Screens
{
    // Widgets retain stable slot/data identities, never presentation snapshots or pooled Components.
    internal static class LivePartyBuild
    {
        internal static WorldState.IReadonly World => WorldModel.Application.WorldClient.GetPredictedWorldStateRo();
        private static ShinyShoe.SharedDataLoader.AssetLibrary Assets => WorldModel.Application.AssetLibrary;

        internal static string Read(Func<string> read)
        {
            try
            {
                // Run results (GameState.EndRun) still holds the finished run's world; readers validate each owner.
                if (!WorldModel.Available && WorldModel.Application?.GetGameFsmRo().GetGameState() != GameState.EndRun) return "";
                GameText.Localization = WorldModel.Application.GetLocalizationRo();
                return read() ?? "";
            }
            catch (Exception error) { Plugin.Log.LogError($"[Party readout] {error}"); return ""; }
        }

        internal static bool Valid(EntityHandle owner) => owner.IsValid && World.GetUnitCombatDBRo().GetHasEntity(owner);

        internal static Data.CharacterClassData Aspect(EntityHandle owner) => Valid(owner)
            && CharacterClassDBHelper.TryGetCharacterClassData(owner, World.GetCharacterClassDBRo(), Assets, out var data) ? data : null;

        internal static Data.TrinketData Trinket(EntityHandle owner)
        {
            if (!Valid(owner)) return null;
            var list = new List<Data.TrinketData>();
            return TrinketsHelper.TryGetPlayerEquippedTrinketsForCurrentClass(owner, list, World, Assets) ? list.FirstOrDefault() : null;
        }

        internal static string TrinketLabel(EntityHandle owner) => Read(() => Trinket(owner) is Data.TrinketData data
            ? Loc.T("party.trinket", new { name = GameText.Key(data.NameKey) }) : Loc.T("party.no_trinket"));

        internal static string TrinketDescription(EntityHandle owner) => Read(() =>
        {
            var data = Trinket(owner);
            if (data == null) return "";
            using (TrinketDataLocalizationContext.GetFromPool(owner, data, DamagePreviewType.None, World, Assets, out var context))
            {
                var parts = new List<Message> { Message.Raw(GameText.Format(data.DescriptionKey, context)) };
                if (!string.IsNullOrEmpty(data.TrinketStatusEffectNumeralReferenceGuid))
                    parts.Add(Message.Raw(Loc.T("buffers.effect_count", new { count = World.GetStatusEffectDBRo().GetNumStacks(owner, data.TrinketStatusEffectNumeralReferenceGuid) })));
                return GameText.WithKeywords(Message.Join("\n", parts.ToArray()).Resolve(), data.AdditionalHelperDatas, context,
                    sourceKey: data.DescriptionKey, assets: Assets);
            }
        });

        internal static string AspectDescription(EntityHandle owner) => Read(() =>
        {
            var data = Aspect(owner);
            if (data == null) return "";
            var parts = new List<Message> { Message.Raw(GameText.Format(data.DescriptionKey, null)) };
            if (WorldModel.Application.EventOrchestration.ClientUnitStateRo.TryGetUnitStatusEffects(owner, out var statuses, false))
            {
                var passive = statuses.FirstOrDefault(s => s.statusEffectData?.GetVisualizeInUILocation() == VisualizeInUILocation.ClassPassiveHudIcon)?.statusEffectData;
                if (passive != null)
                    using (StatusEffectDataLocalizationContext.GetFromPool(passive, owner, owner, World, Assets, out var context))
                        parts.Add(Message.Raw(Loc.T("party.passive", new { name = GameText.Key(passive.NameKey), description = GameText.Format(passive.DescriptionKey, context) })));
            }
            return Message.Join("\n", parts.ToArray()).Resolve();
        });

        internal static TreeItem Row(Widget parent, string key, Func<string> label, Func<string> description = null)
        {
            string id = parent.Id + ":" + key;
            var row = parent.Children.FirstOrDefault(w => w.Id == id) as TreeItem;
            if (row != null) return row;
            row = parent.AddChild(new TreeItem(id)
            {
                Label = new Dynamic<string>(() => Read(label)),
                Description = new Dynamic<string>(() => description == null ? "" : Read(description)),
            });
            return row;
        }

        private static Handle<AbilityInUse> Binding(EntityHandle owner, int slot) => Valid(owner)
            ? World.GetAbilityDBRo().GetAbilityInUseAtLocationIndex(owner, slot) : Handle<AbilityInUse>.Invalid;
        private static Data.AbilityData BindingData(EntityHandle owner, int slot)
        {
            var handle = Binding(owner, slot);
            return handle.IsValid && Assets.TryGetData<Data.AbilityData>(World.GetAbilityDBRo().GetAbilityInUseDataId(owner, handle), out var data) ? data : null;
        }

        private static string BindingDescription(EntityHandle owner, int slot)
        {
            var data = BindingData(owner, slot);
            if (data == null) return "";
            var abilities = World.GetAbilityDBRo();
            var handle = Binding(owner, slot);
            int will = data.GetUnadjustedCostForResource(ResourceType.ManaPoints);
            foreach (var cost in UnitResourceDBHelper.GetAbilityAdjustedResourceCosts(data, owner, World.GetUnitCombatDBRo(), abilities))
                if (cost.ResourceType == ResourceType.ManaPoints) will = cost.Amount;
            using (AbilityDataLocalizationContext.GetFromPool(data, handle, owner, owner, DamagePreviewType.AbilityState, World,
                WorldModel.Application.GetLocalizationRo(), Assets, out var context))
            {
                string text = Message.Join("\n", Message.Raw(GameText.WillCost(will)), Message.Raw(GameText.Cooldown(data.CooldownTurnCount)),
                    Message.Raw(Loc.T("hud.cooldown_remaining", new { turns = abilities.GetAbilityCooldownTurnCount(owner, handle) })),
                    Message.Raw(GameText.Format(data.DescriptionKey, context)),
                    Message.Raw(abilities.GetAbilityAscended(owner, handle) ? Loc.T("hud.ascended") : "")).Resolve();
                return GameText.BindingKeywords(text, data, owner, World, Assets);
            }
        }

        private static EntityHandle Item(EntityHandle owner, int slot)
        {
            if (!Valid(owner)) return EntityHandle.InvalidEntity;
            var inventory = World.GetInventoryDBRo();
            foreach (var handle in inventory.GetInventoryStates(owner, InventoryLocationType.Paperdoll))
            {
                var location = inventory.GetInventoryLocation(owner, handle);
                var paperdoll = location.Index.LocationIndexToPaperdollType();
                // Native paperdoll enum values are interleaved, not consecutive vestige slots.
                var desired = new[] { PaperdollLocationType.WorldItem1, PaperdollLocationType.WorldItem2,
                    PaperdollLocationType.Accessory1, PaperdollLocationType.Accessory2, PaperdollLocationType.Accessory3,
                    PaperdollLocationType.Accessory4, PaperdollLocationType.Accessory5, PaperdollLocationType.Accessory6,
                    PaperdollLocationType.Accessory7 }[slot];
                if (paperdoll == desired) return inventory.GetItemEntityHandle(owner, handle);
            }
            return EntityHandle.InvalidEntity;
        }

        private static Data.EquipmentData ItemData(EntityHandle owner, int slot)
        {
            var item = Item(owner, slot);
            return item.IsValid && InventoryDBHelper.TryGetItemData(item, World, Assets, out var data) ? data as Data.EquipmentData : null;
        }

        private static string ItemDescription(EntityHandle owner, int slot)
        {
            var data = ItemData(owner, slot);
            if (data == null) return "";
            var item = Item(owner, slot);
            var stats = data.GetEquipmentAttributeStatEntries().Where(s => s.IsPrimaryAttribute).Select(s => (data: s.StatData, amount: s.Value)).ToList();
            var equipment = World.GetEquipmentDBRo();
            if (equipment.GetHasEntity(item))
                foreach (var stat in equipment.GetEquipmentDynamicStats(item).GetDynamicStatsRo())
                    if (Assets.TryGetData<Data.StatData>(stat.StatDataGuid, out var statData)) stats.Add((statData, stat.StatValue));
            var parts = stats.GroupBy(s => s.data.Guid).Select(g => Message.Raw(Loc.T("swap.stat",
                new { amount = g.Sum(s => s.amount).ToString("+0;-#;0"), stat = GameText.Key(g.First().data.NameKey) }))).ToList();
            using (EquipmentDataLocalizationContext.GetFromPool(owner, data, item, DamagePreviewType.EquipmentData, World, Assets, out var context))
                parts.Add(Message.Raw(GameText.Format(data.DescriptionKey, context)));
            return GameText.EquipmentKeywords(Message.Join("\n", parts.ToArray()).Resolve(), data, owner, World, Assets);
        }

        private static VestigeSetState Set(EntityHandle owner, string guid)
        {
            if (!Valid(owner) || !Assets.TryGetData<Data.VestigeSetData>(guid, out var data)
                || !World.GetUnitCombatDBRo().TryGetStatsRo(owner, out var stats)) return null;
            var entry = stats.GetSetBonusStatEntriesRo().FirstOrDefault(s => s.StatDataGuid == data.SetBonusStatGuid && s.StatValue > 0);
            return entry == null ? null : new VestigeSetState(data, entry);
        }

        internal static void Refresh(TreeItem member, Func<EntityHandle> resolve)
        {
            // Structural reconciliation only. Every spoken value below resolves the owner and native data anew.
            Row(member, "aspect", () => Aspect(resolve()) is Data.CharacterClassData data ? Loc.T("party.aspect", new { name = GameText.Key(data.NameKey) }) : "",
                () => AspectDescription(resolve()));
            ItemBufferSources.Trinket(Row(member, "trinket", () => TrinketLabel(resolve()), () => TrinketDescription(resolve())),
                () => Trinket(resolve()), resolve);
            var bindings = Row(member, "bindings", () => GameText.UI("UI_Logbook_CollectionsAbilityHeader"));
            for (int i = 0; i < 5; i++)
            {
                int slot = i;
                var row = Row(bindings, i.ToString(), () => BindingData(resolve(), slot) is Data.AbilityData data
                    ? Loc.T("hud.binding_slot", new { slot = slot + 1, name = GameText.Key(data.NameKey) }) : Loc.T("hud.empty_binding", new { slot = slot + 1 }),
                    () => BindingDescription(resolve(), slot));
                BindingArtwork.Bind(row, () => BindingData(resolve(), slot),
                    () => BindingArtwork.Alternate(BindingData(resolve(), slot), resolve(), World), resolve,
                    () => Binding(resolve(), slot));
                var keep = new HashSet<string>();
                var owner = resolve();
                var handle = Binding(owner, slot);
                if (handle.IsValid)
                {
                    int index = 0;
                    foreach (var upgrade in World.GetAbilityDBRo().GetUpgrades(owner, handle))
                    {
                        string guid = upgrade.GetAbilityUpgradeGuid();
                        string key = "augment:" + index++ + ":" + guid;
                        var child = Row(row, key, () =>
                        {
                            var currentOwner = resolve();
                            var currentBinding = Binding(currentOwner, slot);
                            if (!currentBinding.IsValid) return "";
                            var current = World.GetAbilityDBRo().GetUpgrades(currentOwner, currentBinding).FirstOrDefault(u => u.GetAbilityUpgradeGuid() == guid);
                            return current != null && Assets.TryGetData<Data.AbilityUpgradeData>(guid, out var data)
                                ? Message.Join("\n", Message.Raw(GameText.Key(data.StatusEffect.NameKey)), Message.Raw(EquipmentHud.RarityName(current.GetRarity()))).Resolve() : "";
                        }, () =>
                        {
                            var currentOwner = resolve();
                            var currentBinding = Binding(currentOwner, slot);
                            if (!currentBinding.IsValid || !World.GetAbilityDBRo().GetUpgrades(currentOwner, currentBinding).Any(u => u.GetAbilityUpgradeGuid() == guid)) return "";
                            if (!Assets.TryGetData<Data.AbilityUpgradeData>(guid, out var data)) return "";
                            using (StatusEffectDataLocalizationContext.GetFromPool(data.StatusEffect, currentOwner, currentOwner, World, Assets, out var context))
                                return GameText.WithKeywords(GameText.Format(data.StatusEffect.DescriptionKey, context), data.StatusEffect.GetAdditionalHelperDatas(), context,
                                    sourceKey: data.StatusEffect.DescriptionKey, assets: Assets);
                        });
                        keep.Add(child.Id);
                        ItemBufferSources.Effect(child, () => Assets.TryGetData<Data.AbilityUpgradeData>(guid, out var data) ? data.StatusEffect : null, resolve,
                            () => Binding(resolve(), slot).IsValid ? World.GetAbilityDBRo().GetUpgrades(resolve(), Binding(resolve(), slot))
                                .FirstOrDefault(u => u.GetAbilityUpgradeGuid() == guid)?.GetRarity() : null,
                            () => BindingData(resolve(), slot)?.AssetAddressIconLarge);
                    }
                }
                foreach (var child in row.GetChildren()) if (!keep.Contains(child.Id)) row.Remove(child, destroy: true);
            }
            var consumables = Row(member, "consumables", () => GameText.UI("UI_Logbook_CollectionsConsumableHeader"));
            var vestiges = Row(member, "vestiges", () => GameText.UI("UI_Logbook_CollectionsEquipmentHeader"));
            for (int i = 0; i < 9; i++)
            {
                int slot = i;
                bool consumable = i < 2;
                int number = consumable ? i + 1 : i - 1;
                var itemRow = Row(consumable ? consumables : vestiges, i.ToString(), () => ItemData(resolve(), slot) is Data.EquipmentData data
                    ? Message.Join("\n", Message.Raw(Loc.T(consumable ? "hud.consumable_slot" : "hud.vestige_slot", new { slot = number, name = GameText.Key(data.NameKey) })),
                        Message.Raw(EquipmentHud.RarityName(data.Rarity))).Resolve()
                    : Loc.T(consumable ? "hud.empty_consumable" : "hud.empty_vestige", new { slot = number }), () => ItemDescription(resolve(), slot));
                ItemBufferSources.Equipment(itemRow, () => ItemData(resolve(), slot), resolve, () => Item(resolve(), slot));
            }
            RefreshSets(member, resolve);
        }

        internal static void RefreshSets(TreeItem member, Func<EntityHandle> resolve)
        {
            var sets = Row(member, "sets", () => GameText.UI("UI_HudInspectScreen_VestigeSets"));
            var setIds = new HashSet<string>();
            foreach (var data in Assets.GetOrLoadGlobalGameData().SetBonuses.SetBonusDatas)
            {
                string guid = data.Guid;
                if (Set(resolve(), guid) == null) continue;
                var row = Row(sets, guid, () => GameText.Key(Set(resolve(), guid)?.vestigeSetData.HelperData.NameKey));
                setIds.Add(row.Id);
                row.Description = "";
                ItemBufferSources.Set(row, () => Set(resolve(), guid)?.vestigeSetData, resolve);
            }
            foreach (var row in sets.GetChildren()) if (!setIds.Contains(row.Id)) sets.Remove(row, destroy: true);
        }
    }
}
