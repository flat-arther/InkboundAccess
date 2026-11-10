using InkboundAccess.Buffers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.EcsEventSystem;
using Data = ShinyShoe.Ares.SharedSOs;
using NativeTab = ShinyShoe.LogbookScreenVisual.Tab;

namespace InkboundAccess.Screens
{
    internal static partial class LogbookScreen
    {
        private static IEnumerable<PlayerQuestSetWrapper> QuestSets() => _screen.playerQuestsWrapper.questSetContainerWrappers.SelectMany(c => c.questSetWrappers);
        private static IEnumerable<ActiveQuestInfo> AllQuests() => QuestSets().SelectMany(s => s.questCategoryWrappers).SelectMany(s => s.activeQuestInfos);
        private static ActiveQuestInfo Quest(string guid) => AllQuests().FirstOrDefault(q => q.QuestData.Guid == guid);
        private static string QuestState(ActiveQuestInfo q) => q == null ? "" : Message.Join("\n", new[] { q.IsComplete ? T("complete") : !q.IsUnlocked ? T("locked") : T("incomplete"), q.IsTracked ? T("tracked") : "" }.Select(part => Message.Raw(part)).ToArray()).Resolve();

        private static void SelectQuestSet(Data.QuestSetData data)
        {
            var wrapper = _screen.playerQuestsWrapper;
            var container = wrapper.questSetContainerWrappers.FirstOrDefault(c => c.questSetWrappers.Any(s => s.questSetData == data));
            if (container != null) container.isExpanded = true;
            wrapper.SelectQuestSet(data);
            _visual.questsInnerAreaUI.Set(wrapper, _visual.isOfflineMode);
        }

        private static QuestItemUI QuestVisual(string guid) => _visual.questsInnerAreaUI.questCategoryPoolingHelper.GetInstances()
            .Where(c => c != null && c.gameObject.activeSelf).SelectMany(c => c.QuestUIs)
            .FirstOrDefault(q => q != null && q.gameObject.activeSelf && (q.QuestData?.Guid == guid
                || q is QuestItemAbilityUI binding && binding.abilityIcon.AbilityData == Quest(guid)?.QuestData.AssociatedAbilityData));

        private static void BuildQuests(TabPage page)
        {
            var tree = new Tree("logbook:quests:tree") { Label = GameText.Label(_visual.questsButton) };
            var wrapper = _screen.playerQuestsWrapper;
            foreach (var container in wrapper.questSetContainerWrappers)
            {
                if (container.ContainsMilestones() || container.ContainsSeasonAchievements() || container.IsLocked()) continue;
                var group = Node(tree, container.questSetContainerData.Guid, GameText.Key(container.questSetContainerData.NameKey));
                group.Description = new Dynamic<string>(() => QuestGroupStatus(container));
                // Keep distinct native levels, but do not make the player enter the
                // same heading twice (the native Daily group has no set sub-button).
                if (container.questSetWrappers.Count == 1 && !container.questSetWrappers[0].isLocked
                    && GameText.Key(container.questSetWrappers[0].questSetData.NameKey) == group.GetLabel())
                {
                    var set = container.questSetWrappers[0];
                    group.Description = new Dynamic<string>(() => Message.Join("\n",
                        Message.Raw(GameText.Key(set.questSetData.DescriptionKey)), Message.Raw(QuestGroupStatus(container))).Resolve());
                    ConfigureQuestSet(group, set, page.Children.Count == 0);
                    continue;
                }
                foreach (var set in container.questSetWrappers)
                {
                    var branch = Node(group, set.questSetData.Guid, Message.Join("\n", new[] { GameText.Key(set.questSetData.NameKey), set.isLocked ? T("locked") : "" }.Select(part => Message.Raw(part)).ToArray()).Resolve(),
                        set.isLocked ? TextUtil.StripRichText(set.questLockedLocString.GetLocalizedString()) : GameText.Key(set.questSetData.DescriptionKey));
                    ConfigureQuestSet(branch, set, page.Children.Count == 0);
                }
            }
            // The game may deep-link to a specific quest. Keep every ancestor present and expand its path.
            if (page.Children.Count == 0 && _screen.openParams?.QuestData != null)
            {
                string guid = _screen.openParams.QuestData.Guid;
                var target = tree.Walk().OfType<TreeItem>().FirstOrDefault(n => n.Id.EndsWith(":" + guid));
                for (var ancestor = target?.Parent; ancestor is TreeItem item; ancestor = ancestor.Parent) item.Expand(silent: true, skipAnnouncement: true);
            }
            Replace(page, new[] { tree });
        }

        private static string QuestFocusKey(TabPage page)
        {
            string guid = _screen.openParams?.QuestData?.Guid;
            return guid == null ? null : page.Walk().OfType<TreeItem>()
                .FirstOrDefault(item => item.Id.EndsWith(":" + guid))?.EffectiveFocusKey;
        }

        private static string QuestGroupStatus(PlayerQuestSetContainerWrapper container)
        {
            var native = _visual.questsInnerAreaUI.questSetContainerButtonPoolingHelper.GetInstances()
                .FirstOrDefault(c => c != null && c.QuestSetContainerData == container.questSetContainerData);
            return native != null && native.gameObject.activeInHierarchy && native.statusLocEvent.gameObject.activeInHierarchy
                ? GameText.Of(native.statusLocEvent) : "";
        }

        private static void ConfigureQuestSet(TreeItem branch, PlayerQuestSetWrapper set, bool firstBuild)
        {
            Focus(branch, () => SelectQuestSet(set.questSetData));
            DeferChildren(branch, staging => BuildQuestSetDetails(staging, set));
            if (firstBuild && _screen.openParams?.QuestData != null
                && set.questCategoryWrappers.Any(section => section.activeQuestInfos.Any(q => q.QuestData == _screen.openParams.QuestData)))
                branch.Expand(silent: true, skipAnnouncement: true);
        }

        private static void BuildQuestSetDetails(TreeItem branch, PlayerQuestSetWrapper set)
        {
            var wrapper = _screen.playerQuestsWrapper;
            var selected = QuestSets().FirstOrDefault(s => s.isSelected)?.questSetData;
            var expanded = wrapper.questSetContainerWrappers.ToDictionary(c => c.questSetContainerData.Guid, c => c.isExpanded);
            try
            {
                SelectQuestSet(set.questSetData);
                int sectionIndex = 0;
                foreach (var section in set.questCategoryWrappers)
                {
                    var category = _visual.questsInnerAreaUI.questCategoryPoolingHelper.GetInstances()
                        .FirstOrDefault(c => c != null && c.gameObject.activeSelf && c.QuestSetSectionWrapper == section);
                    string sectionId = "section:" + sectionIndex++;
                    if (category == null) continue; // Native-hidden sections are not accessible controls.
                    string heading = GameText.Of(category.titleLocEvent);
                    string description = GameText.Of(category.descriptionLocEvent);
                    if (string.IsNullOrWhiteSpace(heading))
                    {
                        // Binding sections intentionally have no authored heading. Their
                        // native binding identity distinguishes ascension/augment groups.
                        var bindings = section.activeQuestInfos.Select(q => q.QuestData.AssociatedAbilityData)
                            .Where(a => a != null).GroupBy(a => a.Guid).Select(g => g.First()).ToArray();
                        if (bindings.Length == 1) heading = GameText.Key(bindings[0].NameKey);
                    }
                    Container sectionNode = branch;
                    if (section.isLocked || !string.IsNullOrWhiteSpace(description)
                        || (!string.IsNullOrWhiteSpace(heading) && heading != GameText.Key(set.questSetData.NameKey)))
                    {
                        var sectionItem = Node(branch, sectionId, Message.Join("\n",
                            Message.Raw(string.IsNullOrWhiteSpace(heading) ? T("objectives") : heading),
                            Message.Raw(section.isLocked ? T("locked") : "")).Resolve(), description);
                        Focus(sectionItem, () => SelectQuestSet(set.questSetData));
                        var associatedBindings = section.activeQuestInfos.Select(q => q.QuestData.AssociatedAbilityData)
                            .Where(a => a != null).GroupBy(a => a.Guid).Select(g => g.First()).ToArray();
                        if (associatedBindings.Length == 1)
                        {
                            BindingArtwork.Bind(sectionItem, () => associatedBindings[0]);
                            sectionItem.DescriptionOverride = null; // Keep structural quest requirements in the UI.
                        }
                        sectionNode = sectionItem;
                    }
                    foreach (var info in section.activeQuestInfos)
                    {
                        var ui = category?.QuestUIs.FirstOrDefault(q => q != null && q.gameObject.activeSelf && (q.QuestData == info.QuestData
                            || q is QuestItemAbilityUI ability && ability.abilityIcon.AbilityData == info.QuestData.AssociatedAbilityData));
                        if (ui == null) continue; // Match native visibility and obscured content.
                        string guid = info.QuestData.Guid;
                        string title = QuestTitle(info, ui);
                        var quest = Node(sectionNode, guid, "");
                        if (ui is QuestItemAbilityUI)
                        {
                            BindingArtwork.Bind(quest, () => Quest(guid)?.QuestData.AssociatedAbilityData);
                            quest.DescriptionOverride = null; // Rewards and quest text remain available on the parent.
                        }
                        quest.Label = new Dynamic<string>(() => Message.Join("\n", new[] { title, QuestState(Quest(guid)) }.Select(part => Message.Raw(part)).ToArray()).Resolve());
                        Focus(quest, () => { SelectQuestSet(set.questSetData); Highlight(QuestVisual(guid)?.GetGameUIButton()); });
                        bool Trackable() => Quest(guid) is ActiveQuestInfo current && !current.QuestData.Untrackable
                            && current.IsUnlocked && !current.IsComplete && !set.isLocked && !section.isLocked
                            && NativeButtonReady(QuestVisual(guid)?.GetGameUIButton());
                        Activate(quest, () => { if (!_pending) _pending = GameButtons.Click(QuestVisual(guid)?.GetGameUIButton()); }, () => !_pending && Trackable());
                        int index = 0;
                        bool countedDaily = set.questSetData.Category == QuestSetCategory.Daily
                            && info.QuestData.Objectives.Count == 1 && TryQuestCount(info, out _, out _);
                        foreach (var objective in countedDaily ? Enumerable.Empty<string>() : ObjectiveEntries(info, ui))
                        {
                            string objectiveId = "objective:" + index++;
                            if (!string.IsNullOrWhiteSpace(objective)) Node(quest, objectiveId, objective);
                        }
                        if (ui is QuestItemAbilityUI) ui.rewardsUI.SetRewards(_context.Player, info.QuestData);
                        var rewards = ui.GetRewardItems().Where(r => r != null && r.gameObject.activeSelf).ToArray();
                        foreach (var reward in rewards.Where(r => r.AbilityData != null || r.ItemData != null || r.TrinketData != null))
                        {
                            string rewardId = reward.AbilityData?.Guid ?? reward.ItemData?.Guid ?? reward.TrinketData?.Guid;
                            var item = Node(quest, "item-reward:" + rewardId, ItemName(reward), ItemDescription(reward));
                            ItemBufferSources.Inventory(item, () => reward, () => _context.Player);
                        }
                        if (rewards.Length > 0)
                        {
                            quest.Description = Loc.T("logbook.quest_rewards", new { rewards = Message.Join("\n",
                                rewards.Select(r => Message.Join("\n", Message.Raw(ItemName(r)), Message.Raw(ItemDescription(r)))).ToArray()) });
                        }
                    }
                }
            }
            finally
            {
                if (selected != null) wrapper.SelectQuestSet(selected);
                foreach (var container in wrapper.questSetContainerWrappers) container.isExpanded = expanded[container.questSetContainerData.Guid];
                _visual.questsInnerAreaUI.Set(wrapper, _visual.isOfflineMode);
            }
        }

        private static string QuestTitle(ActiveQuestInfo info, QuestItemUI ui)
        {
            var text = new StringBuilder();
            ui.AppendQuestTitle(info, text, _context.Localization);
            string title = TextUtil.StripRichText(text.ToString());
            if (string.IsNullOrWhiteSpace(title)) title = GameText.Key(info.QuestData.NameKey);
            if (TryQuestCount(info, out int current, out int required))
                return Loc.T("logbook.quest_progress", new { name = title, current, required });
            return title;
        }

        private static bool TryQuestCount(ActiveQuestInfo info, out int current, out int required)
        {
            if (QuestItemUI.TryGetProgressIfOnlyOneSubObjective(info, out current, out required)) return true;
            var objective = info.CurrentObjective ?? (info.QuestData.Objectives.Count == 1 ? info.QuestData.Objectives[0] : null);
            if (objective == null || !objective.IsCompositeObjective || objective.HideCompositveObjectiveCount) return false;
            current = info.GetProgressForCompositeObjective(objective);
            required = info.GetRequiredProgressForCompositeObjective(objective);
            return true;
        }

        private static IEnumerable<string> ObjectiveEntries(ActiveQuestInfo info, QuestItemUI ui)
        {
            if (!string.IsNullOrEmpty(info.QuestData.PreObjectiveText))
                yield return GameText.Key(info.QuestData.PreObjectiveText);
            var composites = new HashSet<Data.QuestObjectiveData>();
            foreach (var progress in info.SubObjectiveProgress)
            {
                string text;
                int current = progress.Progress, required = progress.RequiredProgressToComplete;
                bool showCount;
                if (progress.ObjectiveData.IsCompositeObjective)
                {
                    if (!composites.Add(progress.ObjectiveData)) continue;
                    text = GameText.Key(progress.ObjectiveData.CompositeObjectiveDescription);
                    current = info.GetProgressForCompositeObjective(progress.ObjectiveData);
                    required = info.GetRequiredProgressForCompositeObjective(progress.ObjectiveData);
                    showCount = !progress.ObjectiveData.HideCompositveObjectiveCount;
                }
                else if (progress.SubObjectiveData.ObfuscateSubobjectiveUntilCompleted && !progress.IsFinished())
                { text = GameText.UI("UI_Logbook_ObfuscateSubobjective"); showCount = false; }
                else
                { text = GameText.Key(progress.SubObjectiveData.Description); showCount = progress.SubObjectiveData.ShowCount; }
                yield return Message.Join("\n", Message.Raw(text),
                    Message.Raw(showCount && current < required ? Loc.T("logbook.objective_progress", new { current, required }) : ""),
                    Message.Raw(current >= required ? T("complete") : "")).Resolve();
            }
            if (!string.IsNullOrEmpty(info.QuestData.TurnInObjectiveText) && !info.QuestData.AutoComplete
                && ((info.CurrentObjective == null && info.IsStarted) || info.IsComplete))
                yield return GameText.Key(info.QuestData.TurnInObjectiveText);
        }

        private static void Highlight(GameUIButton button)
        {
            if (button != null && button.gameObject.activeInHierarchy)
                NavigationHelper.SetNavigationSelectable(button.GetSelectable());
        }

        private static string ItemName(InventoryItemUI ui)
        {
            if (ui.ItemData != null) return GameText.Key(ui.ItemData.NameKey);
            if (ui.AbilityData != null) return GameText.Key(ui.AbilityData.NameKey);
            if (ui.CosmeticData != null) return GameText.Key(ui.CosmeticData.NameKey);
            if (ui.CosmeticBundleData != null) return GameText.Key(ui.CosmeticBundleData.NameKey);
            // CurrencyVisualData owns the native player-facing currency name.
            var currencies = ui.currencyVisualData;
            var value = ui.HoverItemValueType == HoverItemValueType.Glyphs ? currencies.GlyphsVisualEntry
                : ui.HoverItemValueType == HoverItemValueType.Kwillings ? currencies.KwillingsVisualEntry
                : ui.HoverItemValueType == HoverItemValueType.TrinketCurrency ? currencies.TrinketCurrencyVisualEntry
                : ui.HoverItemValueType == HoverItemValueType.PremiumCurrency ? currencies.ShinesVisualEntry : null;
            return ui.HoverItemValueType == HoverItemValueType.XP ? Loc.T("logbook.xp_amount", new { amount = ui.HoverItemValue })
                : Loc.T("logbook.amount", new { amount = ui.HoverItemValue, name = GameText.CurrencyName(value, ui.HoverItemValue) });
        }

        private static string ItemDescription(InventoryItemUI ui)
        {
            if (ui.AbilityData != null || ui.ItemData is Data.EquipmentData || ui.TrinketData != null)
                return ItemBufferSources.DescribeTooltip(new ItemBufferSources.Subject { Binding = ui.AbilityData,
                    Equipment = ui.ItemData as Data.EquipmentData, Trinket = ui.TrinketData, Item = ui.ItemEntityHandle,
                    Owner = _context.Player, World = _context.World, Assets = _context.Assets }) ?? "";
            return ui.ItemData != null ? GameText.Format(ui.ItemData.DescriptionKey, null)
                : ui.CosmeticData != null ? GameText.Key(ui.CosmeticData.DescriptionKey)
                : ui.CosmeticBundleData != null ? GameText.Format(ui.CosmeticBundleData.DescriptionKey, null) : "";
        }
    }
}
