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
using Key = UnityEngine.InputSystem.Key;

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

        private static int _glossaryAspect;
        private static bool _glossaryMastered, _collectionPreviewing, _collectionOvertRefresh;
        private static int _collectionKeywordRevision = -1;
        private static string _collectionLanguage;
        private static readonly Dictionary<string, string> CollectionBranches = new Dictionary<string, string>();

        private static void BuildCollection(TabPage page)
        {
            var area = _visual.collectionInnerAreaUI;
            var tree = page.Children.OfType<Tree>().FirstOrDefault();
            if (tree == null)
            {
                _glossaryAspect = area.characterClassFilterDropdown.CurrentOptionIndex;
                _glossaryMastered = area.masteryCheckbox.IsChecked;
                tree = page.Add(new Tree("logbook:collection:tree") { SearchDepth = 6 });
                Node(tree, "bindings", GameText.UI("UI_Logbook_CollectionsAbilityHeader"));
                Node(tree, "vestiges", GameText.UI("UI_Logbook_CollectionsEquipmentHeader"));
                Node(tree, "consumables", GameText.UI("UI_Logbook_CollectionsConsumableHeader"));
                Node(tree, "keywords", T("keywords"));
                var aspect = page.Add(new Dropdown("logbook:filter:collection:aspect")
                {
                    Label = T("aspect"), Description = T("aspect_scope"),
                    Enabled = new Dynamic<bool>(() => Ready),
                    ValueSetter = value => Guard(() =>
                    {
                        if (!Ready) return;
                        _glossaryAspect = (int)value;
                        PrepareCollectionPreview(area.mode);
                        _collectionOvertRefresh = true;
                        MarkDirty(NativeTab.Collection);
                    }),
                });
                aspect.SetOptions(area.characterClassFilterDropdown._entries.Select((entry, index) => new DropdownOption
                {
                    Id = index.ToString(), Value = index, Label = TextUtil.StripRichText(entry.content.text),
                }));
                aspect.SetSelectedIndex(_glossaryAspect, silent: true);
                tree.QuickNav(Key.G, label: page.GetLabel);
                aspect.QuickNav(Key.A);
                page.Add(new Checkbox("logbook:filter:collection:mastered")
                {
                    Label = T("mastered_only"), Description = T("mastered_scope"),
                    Enabled = new Dynamic<bool>(() => Ready), ValueGetter = () => _glossaryMastered,
                    ValueSetter = value => Guard(() =>
                    {
                        if (!Ready) return;
                        _glossaryMastered = value;
                        PrepareCollectionPreview(area.mode);
                        _collectionOvertRefresh = true;
                        MarkDirty(NativeTab.Collection);
                    }),
                }).QuickNav(Key.M);
                _collectionLanguage = LocalizationManager.Language;
            }
            if (_collectionLanguage != LocalizationManager.Language)
            {
                _collectionLanguage = LocalizationManager.Language;
                tree.Children[0].Label = GameText.UI("UI_Logbook_CollectionsAbilityHeader");
                tree.Children[1].Label = GameText.UI("UI_Logbook_CollectionsEquipmentHeader");
                tree.Children[2].Label = GameText.UI("UI_Logbook_CollectionsConsumableHeader");
                tree.Children[3].Label = T("keywords");
                var aspect = (Dropdown)page.Children[1];
                aspect.Label = T("aspect"); aspect.Description = T("aspect_scope");
                aspect.SetOptions(area.characterClassFilterDropdown._entries.Select((entry, index) => new DropdownOption
                    { Id = index.ToString(), Value = index, Label = TextUtil.StripRichText(entry.content.text) }));
                aspect.SetSelectedIndex(_glossaryAspect, silent: true);
                page.Children[2].Label = T("mastered_only"); page.Children[2].Description = T("mastered_scope");
                CollectionBranches.Clear();
            }
            BuildGlossaryKeywords((TreeItem)tree.Children[3]);
            // Use the complete native catalogue. Its current wrapper represents just one visual mode.
            var wrapper = area.originalPlayerCollectionsWrapper;
            if (wrapper == null) return;
            var aspectType = area.characterClassFilterTypes[_glossaryAspect];
            var bindings = wrapper.abilityWrappers.Where(entry => area.DoesAbilityPassFilter(entry, "", aspectType))
                .OrderBy(entry => GameText.Key(entry.abilityData.NameKey), StringComparer.CurrentCultureIgnoreCase).ToArray();
            var vestiges = wrapper.vestigeWrappers.Where(entry => area.DoesVestigePassFilter(entry, "", RarityType.None, aspectType, _glossaryMastered))
                .OrderBy(entry => GameText.Key(entry.equipmentData.NameKey), StringComparer.CurrentCultureIgnoreCase).ToArray();
            RefreshCollectionBranch((TreeItem)tree.Children[0], string.Join("|", bindings.Select(BindingSignature)), branch =>
            {
                foreach (var entry in bindings) AddBinding(branch, entry, entry, includeUpgrades: true);
            });
            RefreshCollectionBranch((TreeItem)tree.Children[1], string.Join("|", vestiges.Select(entry =>
                entry.equipmentData.Guid + ":" + entry.isLocked + ":" + entry.isMastered)), branch =>
            {
                foreach (var rarity in vestiges.GroupBy(entry => entry.equipmentData.Rarity).OrderBy(group => group.Key))
                {
                    var group = Node(branch, "rarity:" + rarity.Key, RarityName(rarity.Key));
                    foreach (var entry in rarity) AddEquipment(group, entry.equipmentData, entry.isLocked, entry.isMastered, true);
                }
            });
            var consumables = wrapper.consumableWrappers.OrderBy(entry => GameText.Key(entry.consumableData.NameKey), StringComparer.CurrentCultureIgnoreCase).ToArray();
            RefreshCollectionBranch((TreeItem)tree.Children[2], string.Join("|", consumables.Select(entry => entry.consumableData.Guid + ":" + entry.isLocked)), branch =>
            {
                foreach (var rarity in consumables.GroupBy(entry => entry.consumableData.Rarity).OrderBy(group => group.Key))
                {
                    var group = Node(branch, "rarity:" + rarity.Key, RarityName(rarity.Key));
                    foreach (var entry in rarity) AddEquipment(group, entry.consumableData, entry.isLocked, false, false);
                }
            });
            _collectionOvertRefresh = false;
        }

        private static string BindingSignature(PlayerCollectionsWrapper.AbilityWrapper entry) =>
            entry.abilityData.Guid + ":" + entry.isLocked + ":" + string.Join(",", entry.augmentWrappers.Select(a => a.abilityUpgradeData.Guid + ":" + a.isLocked))
            + ":" + string.Join(",", entry.ascenionAbilityWrappers.Select(a => a.abilityData.Guid + ":" + a.isLocked));

        private static string RarityName(RarityType rarity) =>
            TextUtil.StripRichText(_visual.collectionInnerAreaUI.rarityVisualData.GetNameKey(rarity)?.GetLocalizedString());

        private static void BuildGlossaryKeywords(TreeItem parent)
        {
            var catalogue = KeywordCatalog.Get(_context.Assets);
            if (_collectionKeywordRevision == KeywordCatalog.Revision && parent.Children.Count > 0) return;
            var manager = parent.Manager;
            var capture = manager?.CaptureFocus(parent);
            void Update()
            {
                parent.ClearChildren();
                foreach (var cached in catalogue)
                {
                    var entry = cached.Definition;
                    var item = Node(parent, entry.Id, cached.Name);
                    string description = null;
                    item.Description = new Dynamic<string>(() => description ?? (description = GlossaryKeywordDescription(entry)));
                }
                if (parent.Children.Count == 0) Node(parent, "empty", T("no_results"));
                if (capture != null) manager.RestoreFocus(parent, capture, announce: false);
            }
            if (manager != null) manager.Batch(Update, announce: false); else Update();
            _collectionKeywordRevision = KeywordCatalog.Revision;
        }

        internal static void KeywordsPrepared()
        {
            if (_visual != null && !_building) MarkDirty(NativeTab.Collection);
        }

        private static string GlossaryKeywordDescription(ItemKeywords.Entry entry)
        {
            using (UnitEntityLocalizationContext.GetFromPool(_context.Player, _context.Player,
                DamagePreviewType.HelperData, _context.Assets, _context.World, out var context))
                return Message.Join("\n", Message.Raw(GameText.Format(entry.DescriptionKey, context)),
                    Message.Raw(ItemKeywords.UnitNote(entry.Stat, GameText.Key(entry.NameKey)))).Resolve();
        }

        private static void RefreshCollectionBranch(TreeItem branch, string signature, Action<TreeItem> build)
        {
            if (CollectionBranches.TryGetValue(branch.Id, out var previous) && previous == signature) return;
            var expanded = new HashSet<string>(branch.Walk().OfType<TreeItem>().Where(item => item.Expanded).Select(item => item.Id));
            var staging = new TreeItem(branch.Id);
            build(staging);
            if (staging.Children.Count == 0) Node(staging, "empty", T("no_results"));
            foreach (var item in staging.Walk().OfType<TreeItem>())
                if (expanded.Contains(item.Id)) item.Expand(silent: true, skipAnnouncement: true);
            var children = staging.GetChildren();
            foreach (var child in children) staging.RemoveChild(child);
            staging.Destroy();
            branch.ReplaceChildren(children, announce: _collectionOvertRefresh ? (bool?)null : false);
            CollectionBranches[branch.Id] = signature;
        }

        internal static void CollectionRefreshed()
        {
            if (_visual == null) return;
            int hash = _visual.collectionInnerAreaUI.lastFilterHash;
            if (_collectionFilterHash == hash) return;
            _collectionFilterHash = hash;
            if (!_collectionPreviewing) MarkDirty(NativeTab.Collection);
        }

        // Focusing a catalogue row still drives the game's card and artwork. Switching visual modes
        // is presentation only and must not rebuild the mounted accessible tree or disable its filters.
        private static void PrepareCollectionPreview(CollectionInnerAreaUI.Mode mode)
        {
            var area = _visual.collectionInnerAreaUI;
            _collectionPreviewing = true;
            try
            {
                area.modeFilterDropdown.SetCurrentOption((int)mode);
                area.characterClassFilterDropdown.SetCurrentOption(_glossaryAspect);
                area.rarityFilterDropdown.SetCurrentOption(0);
                area.textFilterInputFieldContainer.Text = "";
                area.masteryCheckbox.Set(_glossaryMastered);
                area.CheckFilterChanged(forceFilterChanged: true);
                _collectionFilterHash = area.lastFilterHash;
            }
            finally { _collectionPreviewing = false; }
        }

        private static void CollectionPage(int index)
        {
            var area = _visual.collectionInnerAreaUI;
            int count = area.paginationHelper.ItemsPerPage;
            int page = index / Math.Max(1, count);
            if (area.paginationHelper.CurrentPage != page || area.paginationHelper.RefreshNextTick)
            { area.SetPage(page); area.RenderCurrentPage(); }
        }

        private static void PreviewEquipment(Data.EquipmentData data, bool mastered, bool vestige)
        {
            PrepareCollectionPreview(vestige ? CollectionInnerAreaUI.Mode.Vestige : CollectionInnerAreaUI.Mode.Consumable);
            var current = _visual.collectionInnerAreaUI.currentPlayerCollectionsWrapper;
            int index = vestige ? current.vestigeWrappers.FindIndex(entry => entry.equipmentData.Guid == data.Guid)
                : current.consumableWrappers.FindIndex(entry => entry.consumableData.Guid == data.Guid);
            if (index < 0) return;
            CollectionPage(index);
            var area = _visual.collectionInnerAreaUI;
            var ui = area.collectionItems.FirstOrDefault(i => i.gameObject.activeSelf && i.ItemData?.Guid == data.Guid);
            Highlight(ui?.Button);
            using (EquipmentDataLocalizationContext.GetFromPool(_context.Player, data, EntityHandle.InvalidEntity,
                DamagePreviewType.EquipmentData, _context.World, _context.Assets, out var context))
                _visual.SetCollectionVestigeOrConsumableHovered(data, EntityHandle.InvalidEntity, mastered, context);
        }

        private static void AddEquipment(Container tree, Data.EquipmentData data, bool locked, bool mastered, bool vestige)
        {
            var item = Node(tree, data.Guid, Message.Join("\n", new[] { GameText.Key(data.NameKey),
                TextUtil.StripRichText(_visual.collectionInnerAreaUI.rarityVisualData.GetNameKey(data.Rarity)?.GetLocalizedString()),
                locked ? T("locked") : "", mastered ? T("mastered") : "" }.Select(part => Message.Raw(part)).ToArray()).Resolve());
            Action preview = () => PreviewEquipment(data, mastered, vestige);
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
            foreach (var setData in data.GetVestigeSetDatas())
            {
                var set = Node(item, "set:" + setData.Guid, GameText.Key(setData.HelperData.NameKey));
                ItemBufferSources.Set(set, () => setData, () => _context.Player);
                Focus(set, preview);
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

        private static void PreviewBinding(PlayerCollectionsWrapper.AbilityWrapper parent, Data.AbilityData data, Data.AbilityUpgradeData augment)
        {
            PrepareCollectionPreview(augment == null ? CollectionInnerAreaUI.Mode.Ability : CollectionInnerAreaUI.Mode.Augment);
            var current = _visual.collectionInnerAreaUI.currentPlayerCollectionsWrapper.abilityWrappers;
            int index = current.FindIndex(entry => entry.abilityData.Guid == parent.abilityData.Guid);
            if (index < 0) return;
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
            PlayerCollectionsWrapper.AbilityWrapper top, bool includeUpgrades = false)
        {
            var data = entry.abilityData;
            var item = Node(parent, data.Guid, Message.Join("\n", new[] { GameText.Key(data.NameKey), entry.isLocked ? T("locked") : "" }.Select(part => Message.Raw(part)).ToArray()).Resolve());
            Action preview = () => PreviewBinding(top, data, null);
            Focus(item, preview);
            string description = null;
            item.Description = new Dynamic<string>(() => description ?? (description = BindingDescription(data)));
            BindingArtwork.Bind(item, () => data);
            if (includeUpgrades && (entry.augmentWrappers.Count > 0 || entry.ascenionAbilityWrappers.Count > 0))
                DeferChildren(item, branch => BuildBindingChildren(branch, entry, top));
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
            PlayerCollectionsWrapper.AbilityWrapper top)
        {
            if (entry.ascenionAbilityWrappers.Count > 0)
            {
                var ascensions = Node(item, "ascensions", T("ascensions"));
                foreach (var ascension in entry.ascenionAbilityWrappers.OrderBy(a => GameText.Key(a.abilityData.NameKey), StringComparer.CurrentCultureIgnoreCase))
                    AddBinding(ascensions, ascension, top);
            }
            if (entry.augmentWrappers.Count == 0) return;
            var augments = Node(item, "augments", GameText.UI("UI_Logbook_CollectionsAugmentsHeader"));
            foreach (var upgrade in entry.augmentWrappers.OrderBy(a => GameText.Key(a.abilityUpgradeData.NameKey), StringComparer.CurrentCultureIgnoreCase))
            {
                var augment = upgrade.abilityUpgradeData;
                var child = Node(augments, "augment:" + augment.Guid, Message.Join("\n", new[] { GameText.Key(augment.NameKey),
                        RarityName(augment.Rarity), upgrade.isLocked ? T("locked") : "" }.Select(part => Message.Raw(part)).ToArray()).Resolve());
                string description = null;
                child.Description = new Dynamic<string>(() => description ?? (description = AugmentDescription(augment)));
                ItemBufferSources.Effect(child, () => augment.StatusEffect, () => _context.Player, () => augment.Rarity,
                    () => entry.abilityData.AssetAddressIconLarge);
                Focus(child, () => PreviewBinding(top, entry.abilityData, augment));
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
