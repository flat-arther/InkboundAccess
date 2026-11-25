using InkboundAccess.Buffers;
using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Events;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using Data = ShinyShoe.Ares.SharedSOs;
using NativeTab = ShinyShoe.LogbookScreenVisual.Tab;

namespace InkboundAccess.Screens
{
    internal static partial class LogbookScreen
    {
        private static void Choice(ListWidget list, string id, string label, ArtemisDropdown native, Action changed)
        {
            var choice = new SettingsControls.Choice("logbook:filter:" + id, "", native,
                index => { changed(); }, () => { if (!Ready) return false; PrepareNativePage(); return true; });
            choice.Widget.Label = label;
            choice.Widget.Hidden = new Dynamic<bool>(() => _visual.animationController.IsAnimationInProgress
                ? !native.gameObject.activeSelf : !native.gameObject.activeInHierarchy);
            choice.Widget.Enabled = new Dynamic<bool>(() => Ready && NativeButtonReady(native));
            list.Add(choice.Widget);
            Action sync = null;
            sync = () => { if (choice.Widget.Destroyed) SyncFilters.Remove(sync); else choice.Sync(); };
            SyncFilters.Add(sync);
        }

        private static Checkbox Check(ListWidget list, string id, string label, CheckboxUI native, Action changed)
        {
            var check = list.Add(new Checkbox("logbook:filter:" + id)
            {
                Label = label, ValueGetter = () => native.IsChecked,
                ValueSetter = value => Guard(() =>
                {
                    if (!Ready || !NativeButtonReady(native.Button)) return;
                    PrepareNativePage();
                    if (!native.Button.CanBeActivated()) return;
                    native.Button.PlaySelectAudio();
                    native.Set(value);
                    native.OnToggled?.Invoke(value);
                    changed();
                }),
            });
            check.Enabled = new Dynamic<bool>(() => Ready && NativeButtonReady(native.Button));
            return check;
        }

        private static void BuildCollection(TabPage page)
        {
            var area = _visual.collectionInnerAreaUI;
            if (page.Children.Count == 0)
            {
                var filters = page.Add(new ListWidget("logbook:collection:filters") { Label = T("filters") });
                Action changed = () => { area.CheckFilterChanged(forceFilterChanged: true); MarkDirty(NativeTab.Collection); };
                Choice(filters, "collection:mode", T("type"), area.modeFilterDropdown, changed);
                Choice(filters, "collection:aspect", T("aspect"), area.characterClassFilterDropdown, changed);
                Choice(filters, "collection:rarity", T("rarity"), area.rarityFilterDropdown, changed);
                Check(filters, "collection:mastered", T("mastered_only"), area.masteryCheckbox, changed);
            }
            var tree = new Tree("logbook:collection:tree") { Label = GameText.Of(area.headerLocEvent) };
            var wrapper = area.currentPlayerCollectionsWrapper;
            int index = 0;
            if (area.mode == CollectionInnerAreaUI.Mode.Vestige)
                foreach (var entry in wrapper.vestigeWrappers)
                    AddEquipment(tree, entry.equipmentData, entry.isLocked, entry.isMastered, index++);
            else if (area.mode == CollectionInnerAreaUI.Mode.Consumable)
                foreach (var entry in wrapper.consumableWrappers)
                    AddEquipment(tree, entry.consumableData, entry.isLocked, false, index++);
            else
                foreach (var entry in wrapper.abilityWrappers)
                    AddBinding(tree, entry, entry, index++, area.mode == CollectionInnerAreaUI.Mode.Augment);
            if (tree.Children.Count == 0)
                Node(tree, "empty", T("no_results"));
            var oldTree = page.Children.OfType<Tree>().FirstOrDefault();
            var expanded = new HashSet<string>(oldTree == null ? Enumerable.Empty<string>()
                : oldTree.Walk().OfType<TreeItem>().Where(i => i.Expanded).Select(i => i.Id));
            foreach (var item in tree.Walk().OfType<TreeItem>())
                if (expanded.Contains(item.Id)) item.Expand(silent: true, skipAnnouncement: true);
            var manager = page.Manager;
            var capture = manager?.CaptureFocus(page);
            Action replace = () =>
            {
                if (oldTree != null) page.RemoveChild(oldTree, destroy: true);
                page.Add(tree);
                if (capture != null) manager.RestoreFocus(page, capture, announce: false);
            };
            if (manager != null) manager.Batch(replace, announce: false); else replace();
        }

        internal static void CollectionRefreshed()
        {
            if (_visual == null) return;
            int hash = _visual.collectionInnerAreaUI.lastFilterHash;
            if (_collectionFilterHash == hash) return;
            _collectionFilterHash = hash;
            MarkDirty(NativeTab.Collection);
        }

        private static void CollectionPage(int index)
        {
            var area = _visual.collectionInnerAreaUI;
            int count = area.paginationHelper.ItemsPerPage;
            int page = index / Math.Max(1, count);
            if (area.paginationHelper.CurrentPage != page || area.paginationHelper.RefreshNextTick)
            { area.SetPage(page); area.RenderCurrentPage(); }
        }

        private static void PreviewEquipment(Data.EquipmentData data, bool mastered, int index)
        {
            var current = _visual.collectionInnerAreaUI.currentPlayerCollectionsWrapper;
            bool vestige = _visual.collectionInnerAreaUI.mode == CollectionInnerAreaUI.Mode.Vestige;
            if (vestige ? index >= current.vestigeWrappers.Count || current.vestigeWrappers[index].equipmentData.Guid != data.Guid
                : index >= current.consumableWrappers.Count || current.consumableWrappers[index].consumableData.Guid != data.Guid) return;
            CollectionPage(index);
            var area = _visual.collectionInnerAreaUI;
            var ui = area.collectionItems.FirstOrDefault(i => i.gameObject.activeSelf && i.ItemData?.Guid == data.Guid);
            Highlight(ui?.Button);
            using (EquipmentDataLocalizationContext.GetFromPool(_context.Player, data, EntityHandle.InvalidEntity,
                DamagePreviewType.EquipmentData, _context.World, _context.Assets, out var context))
                _visual.SetCollectionVestigeOrConsumableHovered(data, EntityHandle.InvalidEntity, mastered, context);
        }

        private static void AddEquipment(Tree tree, Data.EquipmentData data, bool locked, bool mastered, int index)
        {
            var item = Node(tree, data.Guid, Message.Join("\n", new[] { GameText.Key(data.NameKey),
                TextUtil.StripRichText(_visual.collectionInnerAreaUI.rarityVisualData.GetNameKey(data.Rarity)?.GetLocalizedString()),
                locked ? T("locked") : "", mastered ? T("mastered") : "" }.Select(part => Message.Raw(part)).ToArray()).Resolve());
            Action preview = () => PreviewEquipment(data, mastered, index);
            Focus(item, preview);
            string description = null;
            item.Description = new Dynamic<string>(() => description ?? (description = EquipmentDescription(data)));
            ItemBufferSources.Equipment(item, () => data);
            if (data.GetVestigeSetDatas().Any() || (mastered && !string.IsNullOrWhiteSpace(GameText.Key(data.FlavorTextKey))))
                DeferChildren(item, branch => BuildEquipmentChildren(branch, data, mastered, preview));
        }

        private static string EquipmentDescription(Data.EquipmentData data)
        {
            // Catalogue entries have no equipment entity. Use the native player context,
            // which resolves the same equipment/action/status-effect data parameters without one.
            using (UnitEntityLocalizationContext.GetFromPool(_context.Player, _context.Player,
                DamagePreviewType.EquipmentData, _context.Assets, _context.World, out var context))
            {
                var stats = data.GetEquipmentAttributeStatEntries().Where(s => s.IsPrimaryAttribute).ToArray();
                var parts = stats
                    .GroupBy(s => s.StatData.Guid).Select(g => Message.Raw(Loc.T("swap.stat", new
                    { amount = g.Sum(s => s.Value).ToString("+0;-#;0"), stat = GameText.Key(g.First().StatData.NameKey) }))).ToList();
                parts.Add(Message.Raw(GameText.Format(data.DescriptionKey, context)));
                using (UnitEntityLocalizationContext.GetFromPool(_context.Player, _context.Player,
                    DamagePreviewType.HelperData, _context.Assets, _context.World, out var helperContext))
                    return GameText.WithKeywords(Message.Join("\n", parts.ToArray()).Resolve(), data.AdditionalHelperDatas,
                        helperContext, stats.Select(s => s.StatData), data.DescriptionKey, _context.Assets);
            }
        }

        private static void BuildEquipmentChildren(TreeItem item, Data.EquipmentData data, bool mastered, Action preview)
        {
            using (UnitEntityLocalizationContext.GetFromPool(_context.Player, _context.Player,
                DamagePreviewType.EquipmentData, _context.Assets, _context.World, out var context))
            {
                foreach (var setData in data.GetVestigeSetDatas())
                {
                    var set = Node(item, "set:" + setData.Guid, GameText.Key(setData.HelperData.NameKey));
                    Focus(set, preview);
                }
            }
            // The native collection only exposes lore on mastered vestiges.
            if (mastered && !string.IsNullOrWhiteSpace(GameText.Key(data.FlavorTextKey)))
            {
                var lore = Node(item, "lore", T("lore"), GameText.Key(data.FlavorTextKey));
                Focus(lore, () =>
                {
                    preview();
                    if (!_visual.collectionInnerAreaUI.loreFullContainer.activeSelf)
                        GameButtons.Click(_visual.collectionInnerAreaUI.loreButton);
                });
            }
        }

        private static void PreviewBinding(PlayerCollectionsWrapper.AbilityWrapper parent, Data.AbilityData data, Data.AbilityUpgradeData augment, int index)
        {
            var current = _visual.collectionInnerAreaUI.currentPlayerCollectionsWrapper.abilityWrappers;
            if (index >= current.Count || current[index].abilityData.Guid != parent.abilityData.Guid) return;
            CollectionPage(index);
            var area = _visual.collectionInnerAreaUI;
            var ui = area.mode == CollectionInnerAreaUI.Mode.Ability
                ? area.abilityCollectionItems.SelectMany(i => new[] { i.DefaultAbilityItem }.Concat(i.AscensionItems))
                    .FirstOrDefault(i => i.gameObject.activeSelf && i.AbilityData?.Guid == data.Guid)
                : area.augmentCollectionItems.Select(i => i.AbilityItem).FirstOrDefault(i => i.gameObject.activeSelf && i.AbilityData?.Guid == parent.abilityData.Guid);
            Highlight(ui?.Button);
            using (AbilityDataLocalizationContext.GetFromPool(data, Handle<AbilityInUse>.Invalid, _context.Player, _context.Player,
                DamagePreviewType.AbilityData, _context.World, _context.Localization, _context.Assets, out var context))
            {
                context.SetUseBaseAmount(true);
                _visual.SetCollectionAbilityHovered(data, augment, context);
            }
        }

        private static void AddBinding(Container parent, PlayerCollectionsWrapper.AbilityWrapper entry,
            PlayerCollectionsWrapper.AbilityWrapper top, int index, bool augments)
        {
            var data = entry.abilityData;
            var item = Node(parent, data.Guid, Message.Join("\n", new[] { GameText.Key(data.NameKey), entry.isLocked ? T("locked") : "" }.Select(part => Message.Raw(part)).ToArray()).Resolve());
            Action preview = () => PreviewBinding(top, data, null, index);
            Focus(item, preview);
            string description = null;
            item.Description = new Dynamic<string>(() => description ?? (description = BindingDescription(data)));
            BindingArtwork.Bind(item, () => data);
            if (augments ? entry.augmentWrappers.Count > 0 : entry.ascenionAbilityWrappers.Count > 0)
                DeferChildren(item, branch => BuildBindingChildren(branch, entry, top, index, augments));
        }

        private static string BindingDescription(Data.AbilityData data)
        {
            using (AbilityDataLocalizationContext.GetFromPool(data, Handle<AbilityInUse>.Invalid, _context.Player, _context.Player,
                DamagePreviewType.AbilityData, _context.World, _context.Localization, _context.Assets, out var context))
            {
                context.SetUseBaseAmount(true);
                var tag = data.GetActionTags().FirstOrDefault(t => !string.IsNullOrWhiteSpace(t.AssetAddressIcon));
                string type = tag == null ? "" : GameText.Key(tag.NameKey);
                var text = Message.Join("\n", new[] {
                    string.IsNullOrWhiteSpace(type) ? "" : Loc.T("format.binding_type", new { type }),
                    GameText.WillCost(data.GetUnadjustedCostForResource(ResourceType.ManaPoints)),
                    GameText.Cooldown(data.CooldownTurnCount), GameText.Format(data.DescriptionKey, context) }.Select(part => Message.Raw(part)).ToArray()).Resolve();
                var helpers = new List<Data.HelperData>();
                StatusEffectHelper.PopulateAdditionalHelperDatasFromAbilityData(data, _context.Player,
                    _context.World.GetStatusEffectDBRo(), helpers);
                using (UnitEntityLocalizationContext.GetFromPool(_context.Player, _context.Player,
                    DamagePreviewType.HelperData, _context.Assets, _context.World, out var helperContext))
                    return GameText.WithKeywords(text, helpers, helperContext, sourceKey: data.DescriptionKey, assets: _context.Assets);
            }
        }

        private static void BuildBindingChildren(TreeItem item, PlayerCollectionsWrapper.AbilityWrapper entry,
            PlayerCollectionsWrapper.AbilityWrapper top, int index, bool augments)
        {
            if (!augments)
                foreach (var ascension in entry.ascenionAbilityWrappers) AddBinding(item, ascension, top, index, false);
            else
                foreach (var upgrade in entry.augmentWrappers)
                {
                    var augment = upgrade.abilityUpgradeData;
                    var child = Node(item, "augment:" + augment.Guid, Message.Join("\n", new[] { GameText.Key(augment.NameKey),
                            TextUtil.StripRichText(_visual.collectionInnerAreaUI.rarityVisualData.GetNameKey(augment.Rarity)?.GetLocalizedString()),
                            upgrade.isLocked ? T("locked") : "" }.Select(part => Message.Raw(part)).ToArray()).Resolve());
                    string description = null;
                    child.Description = new Dynamic<string>(() => description ?? (description = AugmentDescription(augment)));
                    ItemBufferSources.Effect(child, () => augment.StatusEffect, () => _context.Player, () => augment.Rarity,
                        () => entry.abilityData.AssetAddressIconLarge);
                    Focus(child, () => PreviewBinding(top, entry.abilityData, augment, index));
                }
        }

        private static string AugmentDescription(Data.AbilityUpgradeData augment)
        {
            using (StatusEffectDataLocalizationContext.GetFromPool(augment.StatusEffect, _context.Player, _context.Player,
                _context.World, _context.Assets, out var context))
            {
                string text = GameText.Format(augment.StatusEffect.DescriptionKey, context);
                using (UnitEntityLocalizationContext.GetFromPool(_context.Player, _context.Player,
                    DamagePreviewType.HelperData, _context.Assets, _context.World, out var helperContext))
                    return GameText.WithKeywords(text, augment.StatusEffect.GetAdditionalHelperDatas(), helperContext,
                        sourceKey: augment.StatusEffect.DescriptionKey, assets: _context.Assets);
            }
        }

    }
}
