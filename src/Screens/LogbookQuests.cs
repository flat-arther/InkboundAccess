using InkboundAccess.Buffers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.EcsEventSystem;
using Data = ShinyShoe.Ares.SharedSOs;
using NativeTab = ShinyShoe.LogbookScreenVisual.Tab;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    internal static partial class LogbookScreen
    {
        private static IEnumerable<PlayerQuestSetWrapper> QuestSets() => _screen.playerQuestsWrapper.questSetContainerWrappers.SelectMany(c => c.questSetWrappers);
        private static IEnumerable<ActiveQuestInfo> AllQuests() => QuestSets().SelectMany(s => s.questCategoryWrappers).SelectMany(s => s.activeQuestInfos);
        private static ActiveQuestInfo Quest(string guid) => AllQuests().FirstOrDefault(q => q.QuestData.Guid == guid);
        // Incomplete is the unspoken default; only exceptional states are read.
        private static string QuestState(ActiveQuestInfo q) => q == null ? "" : Message.Join("\n", new[] { q.IsComplete ? T("complete") : !q.IsUnlocked ? T("locked") : "", q.IsTracked ? T("tracked") : "" }.Select(part => Message.Raw(part)).ToArray()).Resolve();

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
            Focus(tree, NativeTab.Quests);
            var wrapper = _screen.playerQuestsWrapper;
            foreach (var container in wrapper.questSetContainerWrappers)
            {
                if (container.ContainsMilestones() || container.ContainsSeasonAchievements() || container.IsLocked()) continue;
                string groupName = GameText.Key(container.questSetContainerData.NameKey);
                var group = Typed(Node(tree, container.questSetContainerData.Guid, groupName), "category", () => QuestCount(container.questSetWrappers
                    .SelectMany(set => set.questCategoryWrappers.SelectMany(section => ListedQuests(set, section)))));
                group.Description = new Dynamic<string>(() => QuestGroupStatus(container));
                // Keep distinct native levels, but do not make the player enter the
                // same heading twice (the native Daily group has no set sub-button).
                if (container.questSetWrappers.Count == 1 && !container.questSetWrappers[0].isLocked
                    && GameText.Key(container.questSetWrappers[0].questSetData.NameKey) == groupName)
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
                    Typed(branch, "quest_set", () => QuestCount(set.questCategoryWrappers.SelectMany(section => ListedQuests(set, section))));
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
            // The rebuild keeps an unchanged focus silent and announces focus that moved (an untracked
            // list entry). The tracking result is reported first.
            var tracking = TrackingResult();
            if (tracking != null) ScreenReader.Say(tracking);
            var trackedList = TrackedQuests(tree);
            ReplaceSection(page, 0, 2, new Widget[] { tree, trackedList });
            tree.QuickNav(Key.Q);
            trackedList.QuickNav(Key.T);
        }

        private sealed class TrackingRequest
        {
            internal string Guid, Name;
            internal bool WasTracked;
        }

        private static TrackingRequest _tracking;

        private static void RequestTracking(string guid, string name, bool wasTracked) =>
            _tracking = new TrackingRequest { Guid = guid, Name = name, WasTracked = wasTracked };

        // Reported once the native quest data confirms the change; the limit dialog leaves it unchanged.
        private static string TrackingResult()
        {
            var request = _tracking;
            var quest = request == null ? null : Quest(request.Guid);
            if (quest == null || quest.IsTracked == request.WasTracked) return null;
            _tracking = null;
            return Message.Join("\n", Message.Raw(T(quest.IsTracked ? "tracked" : "untracked")), Message.Raw(request.Name)).Resolve();
        }

        // Tracked quests follow the tree: Enter jumps to the quest's row, Delete untracks it.
        private static ListWidget TrackedQuests(Tree tree)
        {
            var tracked = AllQuests().Where(q => q.IsTracked).GroupBy(q => q.QuestData.Guid).Select(g => g.First()).ToList();
            int max = _context.Assets.GetOrLoadGlobalGameData().GetMaxTrackedQuests();
            var list = new ListWidget("logbook:quests:tracked")
            {
                Label = max > 0 ? Loc.T("logbook.tracked_quests", new { count = tracked.Count, max })
                    : Loc.T("logbook.tracked_quests_unlimited", new { count = tracked.Count }),
            };
            Focus(list, NativeTab.Quests);
            foreach (var info in tracked)
            {
                var questData = info.QuestData;
                var set = QuestSets().FirstOrDefault(s => s.questCategoryWrappers.Any(section => section.activeQuestInfos.Contains(info)));
                string name = GameText.Key(questData.NameKey);
                if (string.IsNullOrWhiteSpace(name)) name = set == null ? "" : GameText.Key(set.questSetData.NameKey);
                var item = list.Add(new Button(list.Id + ":" + questData.Guid)
                {
                    Label = Message.Join("\n", Message.Raw(name), Message.Raw(set == null ? "" : GameText.Key(set.questSetData.NameKey))).Resolve(),
                });
                if (string.IsNullOrWhiteSpace(item.GetLabel())) item.Label = T("tracked");
                item.OnActivation.Subscribe(e => { if (e.When == EventWhen.After && Ready) Guard(() => JumpToQuest(tree, set, questData.Guid)); });
                item.DescribeActivation("logbook.go_to_quest", available: () => Ready);
                item.Bind(new InputBinding
                {
                    Id = "Untrack", Key = Key.Delete, Phase = InputPhase.Press, AllowRepeat = false, Description = "logbook.untrack",
                    When = e => item.IsFocused && Ready && !_pending && Quest(questData.Guid)?.IsTracked == true,
                    Action = e =>
                    {
                        e.Prevent();
                        Guard(() =>
                        {
                            // The native tracking stamp's handler; the refreshed wrapper rebuilds this list.
                            _pending = true;
                            RequestTracking(questData.Guid, name, wasTracked: true);
                            _visual.OnQuestTrackQuestSelected?.Invoke(questData, true);
                        });
                    },
                });
            }
            return list;
        }

        private static void JumpToQuest(Tree tree, PlayerQuestSetWrapper set, string guid)
        {
            TreeItem Find(string id) => tree.Walk().OfType<TreeItem>().FirstOrDefault(n => n.Id.EndsWith(":" + id));
            if (set != null)
            {
                // Quest sets build their quests on expansion; a merged category stands in for its only set.
                var container = _screen.playerQuestsWrapper.questSetContainerWrappers.FirstOrDefault(c => c.questSetWrappers.Contains(set));
                var holder = Find(set.questSetData.Guid) ?? (container == null ? null : Find(container.questSetContainerData.Guid));
                holder?.Expand(silent: true, skipAnnouncement: true);
            }
            var target = Find(guid);
            if (target == null) return;
            var ancestors = new List<TreeItem>();
            for (var ancestor = target.Parent; ancestor is TreeItem item; ancestor = ancestor.Parent) ancestors.Insert(0, item);
            foreach (var ancestor in ancestors) ancestor.Expand(silent: true, skipAnnouncement: true);
            target.Focus();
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
            // Only the daily reset countdown: the native "Quests Available" count repeats the label's count.
            if (!container.questSetWrappers.Any(set => set.questSetData.Category == QuestSetCategory.Daily)) return "";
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
                    var associatedBindings = section.activeQuestInfos.Select(q => q.QuestData.AssociatedAbilityData)
                        .Where(a => a != null).GroupBy(a => a.Guid).Select(g => g.First()).ToArray();
                    // Binding sections intentionally have no authored heading. Their
                    // native binding identity distinguishes ascension/augment groups.
                    if (string.IsNullOrWhiteSpace(heading) && associatedBindings.Length == 1)
                        heading = GameText.Key(associatedBindings[0].NameKey);

                    // Match native visibility and obscured content: only quests with an active card.
                    var cards = section.activeQuestInfos.Select(info => new QuestCard(info, QuestCardUI(category, info)))
                        .Where(card => card.Ui != null).ToList();
                    var nested = NestedQuests(cards.Select(card => card.Info).ToList());
                    // Quests are listed as the native cards are: every card of a section is a sibling.
                    var top = cards;
                    // A heading merges into its quest when it holds only that quest, or when one of its
                    // quests carries the heading's name (or hides its own in favour of the heading).
                    // That quest takes the heading's story; the section's other quests follow it at
                    // the same level. A sole quest with another name keeps its own title.
                    bool Named(QuestCard card) => card.Info.QuestData.HideDisplayName || QuestName(card.Info, card.Ui) == heading;
                    var lead = section.isLocked || string.IsNullOrWhiteSpace(heading) ? null
                        : top.Count == 1 ? top[0] : top.FirstOrDefault(Named);
                    bool merge = lead != null;
                    bool useHeading = merge && Named(lead);
                    string intro = !merge ? null : Message.Join("\n", Message.Raw(useHeading ? "" : heading), Message.Raw(description)).Resolve();

                    Container sectionNode = branch;
                    if (!merge && (section.isLocked || !string.IsNullOrWhiteSpace(description)
                        || (!string.IsNullOrWhiteSpace(heading) && heading != GameText.Key(set.questSetData.NameKey))))
                    {
                        var sectionItem = Node(branch, sectionId, Message.Join("\n",
                            Message.Raw(string.IsNullOrWhiteSpace(heading) ? T("objectives") : heading),
                            Message.Raw(section.isLocked ? T("locked") : "")).Resolve(), description);
                        Typed(sectionItem, "section", () => QuestCount(ListedQuests(set, section)));
                        Focus(sectionItem, () => SelectQuestSet(set.questSetData));
                        if (associatedBindings.Length == 1)
                        {
                            var binding = associatedBindings[0];
                            BindingArtwork.Bind(sectionItem, () => binding);
                            sectionItem.DescriptionOverride = null; // Keep structural quest requirements in the UI.
                        }
                        sectionNode = sectionItem;
                    }
                    var scope = new QuestScope { Set = set, Section = section, Cards = cards, Nested = nested };
                    foreach (var card in top)
                        AddQuest(sectionNode, scope, card, card == lead && useHeading ? heading : null, card == lead ? intro : null);
                }
            }
            finally
            {
                if (selected != null) wrapper.SelectQuestSet(selected);
                foreach (var container in wrapper.questSetContainerWrappers) container.isExpanded = expanded[container.questSetContainerData.Guid];
                _visual.questsInnerAreaUI.Set(wrapper, _visual.isOfflineMode);
            }
        }

        private sealed class QuestCard
        {
            internal readonly ActiveQuestInfo Info;
            internal readonly QuestItemUI Ui;
            internal QuestCard(ActiveQuestInfo info, QuestItemUI ui) { Info = info; Ui = ui; }
        }

        private sealed class QuestScope
        {
            internal PlayerQuestSetWrapper Set;
            internal PlayerQuestSetSectionWrapper Section;
            internal List<QuestCard> Cards;
            internal Dictionary<string, Data.QuestObjectiveData> Nested;
        }

        private static QuestItemUI QuestCardUI(QuestCategoryUI category, ActiveQuestInfo info) => category.QuestUIs.FirstOrDefault(q =>
            q != null && q.gameObject.activeSelf && (q.QuestData == info.QuestData
                || q is QuestItemAbilityUI ability && ability.abilityIcon.AbilityData == info.QuestData.AssociatedAbilityData));

        /// <summary>
        /// Maps a quest to the composite objective that counts it. A child quest's completion
        /// records are the player records that its parent's composite sub-objectives count.
        /// Only quests within one section are related, matching where the native cards appear.
        /// </summary>
        private static Dictionary<string, Data.QuestObjectiveData> NestedQuests(IList<ActiveQuestInfo> quests)
        {
            // Keyed by quest identity; a quest listed twice is still one quest.
            var parents = new Dictionary<string, string>();
            var result = new Dictionary<string, Data.QuestObjectiveData>();
            foreach (var parent in quests)
                foreach (var objective in parent.QuestData.Objectives.Where(o => o.IsCompositeObjective))
                {
                    string parentGuid = parent.QuestData.Guid;
                    var records = new HashSet<object>(objective.SubObjectives.Where(s => s.PlayerRecord != null).Select(s => (object)s.PlayerRecord));
                    foreach (var child in quests)
                    {
                        string guid = child.QuestData.Guid;
                        if (guid == parentGuid || result.ContainsKey(guid)
                            || !child.QuestData.CompletionPlayerRecords.Any(r => r != null && records.Contains(r))) continue;
                        // Never nest a quest under one of its own descendants.
                        bool cycle = false;
                        for (string ancestor = parentGuid; ancestor != null; ancestor = parents.TryGetValue(ancestor, out var next) ? next : null)
                            if (ancestor == guid) { cycle = true; break; }
                        if (cycle) continue;
                        result[guid] = objective;
                        parents[guid] = parentGuid;
                    }
                }
            return result;
        }

        private static void AddQuest(Container parent, QuestScope scope, QuestCard card, string name, string intro)
        {
            var info = card.Info;
            var ui = card.Ui;
            var set = scope.Set;
            var section = scope.Section;
            string guid = info.QuestData.Guid;
            string title = name ?? QuestName(info, ui);
            // One counted objective keeps the native x/y; checklists such as aspect quests count objectives.
            string count = TryQuestCount(info, out int current, out int required) ? Loc.T("logbook.quest_count", new { current, required })
                : TryChecklistCount(info, out current, out required) ? Loc.T("logbook.objectives_complete", new { complete = current, total = required }) : "";
            int hidden = HiddenObjectives(info);
            var quest = Node(parent, guid, "");
            // Name, level, then progress and state. A complete quest reads Complete without its count.
            quest.Label = new Dynamic<string>(() => Message.Join("\n", Message.Raw(title), Message.Raw(T("level.quest")),
                Message.Raw(Quest(guid)?.IsComplete == true ? "" : count), Message.Raw(QuestState(Quest(guid))),
                Message.Raw(hidden > 0 ? Loc.T("logbook.hidden_count", new { count = hidden }) : "")).Resolve());
            Focus(quest, () => { SelectQuestSet(set.questSetData); Highlight(QuestVisual(guid)?.GetGameUIButton()); });
            bool Trackable() => Quest(guid) is ActiveQuestInfo current && !current.QuestData.Untrackable
                && current.IsUnlocked && !current.IsComplete && !set.isLocked && !section.isLocked
                && NativeButtonReady(QuestVisual(guid)?.GetGameUIButton());
            Activate(quest, () =>
            {
                if (_pending) return;
                bool wasTracked = Quest(guid)?.IsTracked == true;
                _pending = GameButtons.Click(QuestVisual(guid)?.GetGameUIButton());
                if (_pending) RequestTracking(guid, title, wasTracked);
            }, () => !_pending && Trackable());
            quest.DescribeActivation("logbook.toggle_tracking");

            // Native short cards show only their title and count; only verbose cards list objectives.
            bool countedDaily = set.questSetData.Category == QuestSetCategory.Daily
                && info.QuestData.Objectives.Count == 1 && TryQuestCount(info, out _, out _);
            bool verbose = !countedDaily && (ui is QuestItemAbilityUI || QuestHelper.ShouldQuestUseVerboseViewInUI(info.QuestData));
            int objectives = 0, finished = 0;
            if (verbose)
            {
                int index = 0;
                foreach (var objective in ObjectiveEntries(info))
                {
                    string objectiveId = "objective:" + index++;
                    if (string.IsNullOrWhiteSpace(objective.Text)) continue;
                    var row = Typed(Node(quest, objectiveId, objective.Text), "objective");
                    objectives++;
                    if (objective.Done) finished++;
                    if (objective.Composite == null) continue;
                    // The counted quests are sibling cards; the objective names those still to do.
                    var children = ChildQuests(scope, objective.Composite).ToList();
                    var remaining = children.Where(child => !child.Info.IsComplete).Select(child => Message.Raw(QuestName(child.Info, child.Ui))).ToArray();
                    if (remaining.Length > 0 && remaining.Length < children.Count)
                        row.Description = Loc.T("logbook.quests_remaining", new { quests = Message.Join("\n", remaining).Resolve() });
                }
            }

            if (ui is QuestItemAbilityUI) ui.rewardsUI.SetRewards(_context.Player, info.QuestData);
            var rewards = ui.GetRewardItems().Where(r => r != null && r.gameObject.activeSelf).ToArray();
            // A quest's children are only its steps: its own binding and every reward item are
            // review buffers on the quest row. The tooltip names every reward, each item followed
            // by its description.
            var rewardLines = new List<Message>();
            var buffers = new List<ReviewBuffer>();
            if (ui is QuestItemAbilityUI && info.QuestData.AssociatedAbilityData is Data.AbilityData own)
                buffers.AddRange(Prefixed("binding", ItemBufferSources.Snapshot(new ItemBufferSources.Subject { Binding = own, Owner = _context.Player })));
            foreach (var reward in rewards)
            {
                string rewardName = ItemName(reward);
                if (string.IsNullOrWhiteSpace(rewardName)) continue;
                // Item rewards lead with the type the native tooltip shows; currency and XP have none.
                string type = RewardId(reward) == null ? "" : GameText.ItemType(RewardData(reward));
                rewardLines.Add(Message.Raw(string.IsNullOrEmpty(type) ? rewardName : Loc.T("logbook.typed_reward", new { type, name = rewardName })));
                if (RewardId(reward) == null) continue; // Currency and XP have no item details.
                var detail = RewardDetails(reward);
                buffers.AddRange(Prefixed("reward:" + RewardId(reward), detail.Buffers));
                rewardLines.Add(Message.Raw(detail.Tooltip ?? ""));
            }
            if (buffers.Count > 0) ItemBufferSources.AttachSnapshot(quest, buffers);
            // Quests with steps count them in the label, unless the native progress already does.
            if (objectives > 0 && count == "") count = Loc.T("logbook.objectives_complete", new { complete = finished, total = objectives });
            quest.Description = Message.Join("\n", Message.Raw(intro ?? ""), Message.Raw(rewardLines.Count == 0 ? ""
                : Loc.T("logbook.quest_rewards", new { rewards = Message.Join("\n", rewardLines.ToArray()).Resolve() }))).Resolve();
        }

        // Buffer keys must be unique on a row; several rewards can each have a buffer of the same kind.
        private static IEnumerable<ReviewBuffer> Prefixed(string prefix, IEnumerable<ReviewBuffer> buffers) =>
            buffers.Select(buffer => new ReviewBuffer(prefix + ":" + buffer.Key, buffer.Label, buffer.GetLines,
                buffer.DefaultPosition, buffer.RememberPosition, buffer.GetLineKeys));

        // Each tree level names what it is (category, quest set, section, objective) right after its
        // name, ahead of any state such as Locked or Complete.
        private static TreeItem Typed(TreeItem item, string level, Func<string> count = null)
        {
            var original = item.Label;
            string type = T("level." + level);
            item.Label = new Dynamic<string>(() =>
            {
                string label = original.Get("") ?? "";
                int split = label.IndexOf('\n');
                string name = split < 0 ? label : label.Substring(0, split), rest = split < 0 ? "" : label.Substring(split + 1);
                return Message.Join("\n", Message.Raw(name), Message.Raw(type), Message.Raw(count?.Invoke() ?? ""), Message.Raw(rest)).Resolve();
            });
            return item;
        }

        // Completed of listed quests, or Complete once all are done.
        private static string QuestCount(IEnumerable<ActiveQuestInfo> quests)
        {
            var list = quests.ToList();
            int complete = list.Count(q => q.IsComplete);
            return list.Count == 0 ? "" : complete == list.Count ? T("complete")
                : Loc.T("logbook.quests_complete", new { complete, total = list.Count });
        }

        /// <summary>The quests the native page lists for a section. Binding pages show only bindings that
        /// have both an ascension and an augment quest (<c>QuestCategoryUI.DoAbilityLayout</c>).</summary>
        private static IEnumerable<ActiveQuestInfo> ListedQuests(PlayerQuestSetWrapper set, PlayerQuestSetSectionWrapper section)
        {
            var quests = section.activeQuestInfos.Where(q => q?.QuestData != null);
            if (set.questSetData.Category != QuestSetCategory.CoreAbility) return quests;
            return quests.Where(q => q.QuestData.AssociatedAbilityData != null).GroupBy(q => q.QuestData.AssociatedAbilityData)
                .Where(g => g.Any(q => q.QuestData.QuestAbilityType == QuestAbilityType.Ascension) && g.Any(q => q.QuestData.QuestAbilityType == QuestAbilityType.Upgrade))
                .SelectMany(g => g.Where(q => q.QuestData.QuestAbilityType == QuestAbilityType.Ascension || q.QuestData.QuestAbilityType == QuestAbilityType.Upgrade));
        }

        private static IEnumerable<QuestCard> ChildQuests(QuestScope scope, Data.QuestObjectiveData objective) =>
            scope.Cards.Where(card => scope.Nested.TryGetValue(card.Info.QuestData.Guid, out var parent) && parent == objective);

        private static object RewardData(InventoryItemUI reward) => (object)reward.AbilityData ?? reward.CosmeticData
            ?? (object)reward.CosmeticBundleData ?? (object)reward.TrinketData ?? reward.ItemData;

        private static string RewardId(InventoryItemUI reward) => reward.AbilityData?.Guid ?? reward.ItemData?.Guid
            ?? reward.TrinketData?.Guid ?? reward.CosmeticData?.Guid ?? reward.CosmeticBundleData?.Guid;

        /// <summary>Snapshot review buffers and tooltip text for one reward item.</summary>
        private static (IReadOnlyList<ReviewBuffer> Buffers, string Tooltip) RewardDetails(InventoryItemUI reward)
        {
            // Copy the identities now: native reward slots are pooled and reused by other quest cards.
            var binding = reward.AbilityData;
            var item = reward.ItemData;
            var equipment = item as Data.EquipmentData;
            var trinket = reward.TrinketData;
            if (binding != null || equipment != null || trinket != null)
            {
                ItemBufferSources.Subject Subject() => new ItemBufferSources.Subject { Binding = binding, Equipment = binding == null ? equipment : null,
                    Trinket = binding == null && equipment == null ? trinket : null, Owner = _context.Player };
                return (ItemBufferSources.Snapshot(Subject()), ItemBufferSources.DescribeTooltip(Subject()));
            }
            // Cosmetics are also native items, so test them before the generic unlock item.
            var cosmetic = reward.CosmeticData ?? item as Data.CosmeticData;
            var bundle = reward.CosmeticBundleData;
            bool isCosmetic = cosmetic != null || bundle != null;
            string name = ItemName(reward);
            string description = cosmetic != null ? GameText.Key(cosmetic.DescriptionKey)
                : bundle != null ? GameText.Format(bundle.DescriptionKey, null) : GameText.Format(item?.DescriptionKey, null);
            string artwork = isCosmetic ? CosmeticArtwork.Describe(RewardId(reward), "normal") : null;
            var lines = new[] { name, description, artwork }.Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
            return (new[] { new ReviewBuffer("item", name, () => lines) },
                Message.Join("\n", Message.Raw(description ?? ""), Message.Raw(artwork ?? "")).Resolve());
        }

        private static string QuestName(ActiveQuestInfo info, QuestItemUI ui)
        {
            var text = new StringBuilder();
            ui.AppendQuestTitle(info, text, _context.Localization);
            string title = TextUtil.StripRichText(text.ToString());
            return string.IsNullOrWhiteSpace(title) ? GameText.Key(info.QuestData.NameKey) : title;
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

        // Passive checklists (binding ascensions/augments, core bindings) complete their
        // sub-objectives in any order; their finished count summarizes the list.
        private static bool TryChecklistCount(ActiveQuestInfo info, out int current, out int required)
        {
            current = required = 0;
            if (!(info.QuestData.Passive || info.QuestData.AssociatedAbilityData != null) || info.SubObjectiveProgress.Count < 2
                || info.SubObjectiveProgress.Any(p => p.ObjectiveData.IsCompositeObjective)) return false;
            required = info.SubObjectiveProgress.Count;
            current = info.SubObjectiveProgress.Count(p => p.Progress >= p.RequiredProgressToComplete);
            return true;
        }

        private static int HiddenObjectives(ActiveQuestInfo info) => info.SubObjectiveProgress.Count(p => !p.ObjectiveData.IsCompositeObjective
            && p.SubObjectiveData.ObfuscateSubobjectiveUntilCompleted && !p.IsFinished());

        private static string ObjectiveText(string text, bool complete) => string.IsNullOrWhiteSpace(text) ? ""
            : Message.Join("\n", Message.Raw(text), Message.Raw(complete ? T("complete") : "")).Resolve();

        private static IEnumerable<(string Text, Data.QuestObjectiveData Composite, bool Done)> ObjectiveEntries(ActiveQuestInfo info)
        {
            // The native card marks the introduction done once started, and the turn-in once complete.
            if (!string.IsNullOrEmpty(info.QuestData.PreObjectiveText))
                yield return (ObjectiveText(GameText.Key(info.QuestData.PreObjectiveText), info.IsStarted || info.IsComplete), null, info.IsStarted || info.IsComplete);
            var composites = new HashSet<Data.QuestObjectiveData>();
            foreach (var progress in info.SubObjectiveProgress)
            {
                string text;
                int current = progress.Progress, required = progress.RequiredProgressToComplete;
                bool showCount;
                Data.QuestObjectiveData composite = null;
                if (progress.ObjectiveData.IsCompositeObjective)
                {
                    if (!composites.Add(progress.ObjectiveData)) continue;
                    composite = progress.ObjectiveData;
                    text = GameText.Key(progress.ObjectiveData.CompositeObjectiveDescription);
                    current = info.GetProgressForCompositeObjective(progress.ObjectiveData);
                    required = info.GetRequiredProgressForCompositeObjective(progress.ObjectiveData);
                    showCount = !progress.ObjectiveData.HideCompositveObjectiveCount;
                }
                else if (progress.SubObjectiveData.ObfuscateSubobjectiveUntilCompleted && !progress.IsFinished())
                { text = Loc.T("logbook.hidden_objective"); showCount = false; }
                else
                { text = GameText.Key(progress.SubObjectiveData.Description); showCount = progress.SubObjectiveData.ShowCount; }
                yield return (string.IsNullOrWhiteSpace(text) ? "" : Message.Join("\n", Message.Raw(text),
                    Message.Raw(showCount && current < required ? Loc.T("logbook.objective_progress", new { current, required }) : ""),
                    Message.Raw(current >= required ? T("complete") : "")).Resolve(), composite, current >= required);
            }
            if (!string.IsNullOrEmpty(info.QuestData.TurnInObjectiveText) && !info.QuestData.AutoComplete
                && ((info.CurrentObjective == null && info.IsStarted) || info.IsComplete))
                yield return (ObjectiveText(GameText.Key(info.QuestData.TurnInObjectiveText), info.IsComplete), null, info.IsComplete);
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
