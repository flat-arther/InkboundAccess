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
using Data = ShinyShoe.Ares.SharedSOs;
using NativeTab = ShinyShoe.LogbookScreenVisual.Tab;
using Button = InkboundAccess.UI.Widgets.Button;
using Key = UnityEngine.InputSystem.Key;

namespace InkboundAccess.Screens
{
    internal static partial class LogbookScreen
    {
        private sealed class SeasonLevel { internal int Rank; }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LogbookScreenVisual, SeasonLevel> SeasonLevels
            = new System.Runtime.CompilerServices.ConditionalWeakTable<LogbookScreenVisual, SeasonLevel>();
        private sealed class MilestoneRow
        {
            internal string Guid, Name, Progress;
            internal int Index, XpAmount;
            internal double? ProgressFraction;
        }
        private static MilestoneRow[] _milestoneRows = Array.Empty<MilestoneRow>();
        private static int _milestoneSort;

        private static int? SharedMilestoneXp() => _milestoneRows.Length > 0
            && _milestoneRows.All(row => row.XpAmount == _milestoneRows[0].XpAmount) ? _milestoneRows[0].XpAmount : (int?)null;
        private static MilestoneRow Milestone(string guid) => _milestoneRows.FirstOrDefault(row => row.Guid == guid);

        private static void RefreshMilestoneList(ListWidget list, bool background)
        {
            IEnumerable<MilestoneRow> ordered = _milestoneRows;
            if (_milestoneSort == 1)
                ordered = _milestoneRows.OrderBy(row => !row.ProgressFraction.HasValue)
                    .ThenByDescending(row => row.ProgressFraction).ThenBy(row => row.Index);
            else if (_milestoneSort == 2)
                ordered = _milestoneRows.OrderBy(row => !row.ProgressFraction.HasValue)
                    .ThenBy(row => row.ProgressFraction).ThenBy(row => row.Index);
            var rows = ordered.ToArray();
            var ids = new HashSet<string>(rows.Select(row => list.Id + ":" + row.Guid));
            var manager = list.Manager;
            var capture = manager?.CaptureFocus(list);
            void Update()
            {
                foreach (var child in list.GetChildren())
                    if (!ids.Contains(child.Id)) list.RemoveChild(child, destroy: true);
                for (int index = 0; index < rows.Length; index++)
                {
                    string guid = rows[index].Guid, id = list.Id + ":" + guid;
                    var item = list.GetChildById(id);
                    if (item == null)
                    {
                        item = new StaticText(id)
                        {
                            Label = new Dynamic<string>(() => Message.Join("\n", Message.Raw(Milestone(guid)?.Name),
                                Message.Raw(Milestone(guid)?.Progress)).Resolve()),
                            Description = new Dynamic<string>(() => SharedMilestoneXp().HasValue ? ""
                                : Loc.T("logbook.xp_amount", new { amount = Milestone(guid)?.XpAmount.ToString("N0") })),
                        };
                        Focus(item, () =>
                        {
                            var row = Milestone(guid);
                            if (row == null) return;
                            var area = _visual.milestonesInnerAreaUI;
                            area.paginationHelper.SetPage(row.Index / area.paginationHelper.ItemsPerPage, forceRender: true);
                            area.RenderCurrentPage();
                        }, NativeTab.Milestones);
                        list.AddChild(item, index);
                    }
                    else if (item.IndexInParent != index) list.ReorderChild(item, index);
                }
                if (capture != null) manager.RestoreFocus(list, capture, announce: background ? (bool?)false : null);
            }
            if (manager != null) manager.Batch(Update, announce: !background); else Update();
        }

        private static void BuildMilestones(TabPage page)
        {
            var area = _visual.milestonesInnerAreaUI;
            var section = area.milestoneCategoryWrapper;
            if (section == null)
            {
                _milestoneRows = Array.Empty<MilestoneRow>();
                var unavailable = new ListWidget("logbook:milestones:unavailable") { Label = GameText.Label(_visual.milestonesButton) };
                unavailable.Add(new StaticText("logbook:milestones:message") { Label = SettingsControls.TextUnder(area.upsellContainer.transform) });
                ReplaceSection(page, 2, 2, new[] { unavailable });
                unavailable.QuickNav(Key.M);
                return;
            }
            var rows = new List<MilestoneRow>();
            var ui = area.milestoneEntries[0];
            try
            {
                for (int i = 0; i < section.activeQuestInfos.Count; i++)
                {
                    var info = section.activeQuestInfos[i];
                    ui.Set(info);
                    double? progress = info.IsComplete ? 1d : (double?)null;
                    if (QuestItemUI.TryGetProgressIfOnlyOneSubObjective(info, out int current, out int required))
                        progress = Math.Max(0d, Math.Min(1d, (double)current / Math.Max(1, required)));
                    rows.Add(new MilestoneRow { Guid = info.QuestData.Guid, Name = GameText.Of(ui.titleLocEvent),
                        Progress = GameText.Of(ui.progressLocEvent), Index = i, ProgressFraction = progress,
                        XpAmount = info.QuestData.CompletionXPReward });
                }
            }
            finally { area.RenderCurrentPage(); }
            _milestoneRows = rows.ToArray();
            var list = page.GetChildById("logbook:milestones:list") as ListWidget;
            if (list == null)
            {
                list = new ListWidget("logbook:milestones:list")
                {
                    Label = new Dynamic<string>(() => SharedMilestoneXp() is int xp
                        ? Loc.T("logbook.milestone_label", new { name = GameText.Label(_visual.milestonesButton), amount = xp.ToString("N0") })
                        : GameText.Label(_visual.milestonesButton)),
                };
                Focus(list, area.RenderCurrentPage, NativeTab.Milestones);
                var sort = new Dropdown("logbook:milestones:sort")
                {
                    Label = new Dynamic<string>(() => T("milestone_sort")),
                    Enabled = new Dynamic<bool>(() => Ready),
                    ValueSetter = value => Guard(() =>
                    {
                        if (!Ready) return;
                        _milestoneSort = (int)value;
                        RefreshMilestoneList(list, background: false);
                    }),
                };
                sort.SetOptions(new[] { "sort_default", "sort_progress_desc", "sort_progress_asc" }.Select((key, index) =>
                    new DropdownOption { Id = index.ToString(), Value = index, Label = new Dynamic<string>(() => T(key)) }));
                sort.SetSelectedIndex(_milestoneSort, silent: true);
                RefreshMilestoneList(list, background: true);
                ReplaceSection(page, 2, 2, new Widget[] { list, sort });
                list.QuickNav(Key.M);
                sort.QuickNav(Key.S);
            }
            else RefreshMilestoneList(list, background: true);
        }

        private static void BuildSeason(TabPage page)
        {
            var area = _visual.seasonInnerAreaUI;
            var list = new ListWidget("logbook:season:list");
            Focus(list, NativeTab.Season);
            list.Add(new StaticText("logbook:season:progress") { Label = new Dynamic<string>(() => Message.Join("\n", new[] {
                Loc.T("logbook.season_level", new { level = CurrentSeasonLevel() }),
                area.seasonXpLocEvent.gameObject.activeSelf ? Loc.T("logbook.season_xp", new { progress = GameText.Of(area.seasonXpLocEvent) }) : "",
                area.xpGainAfterRunContainer.activeSelf ? GameText.Of(area.xpGainAfterRunLocEvent) : "" }.Select(part => Message.Raw(part)).ToArray()).Resolve()) });
            AddSeasonReward(list, "progression", T("progression_reward"), () => area.progressionReward, () => area.progressionRewardData,
                () => LevelStatus(area.levelsUntilNextProgressReward));
            AddSeasonReward(list, "cosmetic", T("cosmetic_reward"), () => area.cosmeticReward, () => area.cosmeticRewardData,
                () => LevelStatus(area.levelsUntilNextCosmeticReward));
            AddRank(list, "solo", area.soloTierRankUi, () => RankStatus(area.rankForNextSoloReward,
                area.soloTierRewardLocString, area.soloTierRewardPendingLocString));
            AddRank(list, "group", area.groupTierRankUi, () => RankStatus(area.rankForNextGroupReward,
                area.groupTierRewardLocString, area.groupTierRewardPendingLocString));
            list.Add(new Button("logbook:season:home", () => Guard(Close))
            {
                Label = new Dynamic<string>(() => GameText.Label(area.returnHomeButton)),
                Hidden = new Dynamic<bool>(() => !area.returnHomeContainer.activeSelf),
            });
            ReplaceSection(page, 0, 1, new[] { list });
            list.QuickNav(Key.P, label: page.GetLabel);
            RefocusClaimed();
        }

        // The native reward tooltip's helper line, chosen exactly as SeasonInnerAreaUI.InnerOnRewardHovered does.
        // Set by a claim; the first season rebuild after the claim settles rereads the claimed row.
        private static string _claimRefocus;
        private static void RefocusClaimed()
        {
            if (_claimRefocus == null || _pending) return;
            string id = _claimRefocus;
            _claimRefocus = null;
            // A claimed row that disappeared lets the manager move and announce focus itself.
            if (UIManager.Instance.FocusedWidget?.Id == id) UIManager.Instance.Refocus();
        }

        private static string LevelStatus(int levels)
        {
            var area = _visual.seasonInnerAreaUI;
            return levels > 1 ? NativeAmount(area.progressionRewardPluralLocString, levels)
                : levels == 1 ? NativeAmount(area.progressionRewardSingularLocString, levels)
                : NativeAmount(area.progressionRewardPendingLocString, null);
        }
        private static string RankStatus(int rank, UnityEngine.Localization.LocalizedString required,
            UnityEngine.Localization.LocalizedString pending) => rank <= 0 ? NativeAmount(pending, null) : NativeAmount(required, rank);

        // Copy the serialized string so reading it never mutates the native tooltip's variables.
        private static string NativeAmount(UnityEngine.Localization.LocalizedString source, int? amount)
        {
            if (source == null || source.IsEmpty) return "";
            var text = new UnityEngine.Localization.LocalizedString {
                TableReference = source.TableReference, TableEntryReference = source.TableEntryReference };
            text.SetIntVariable("amount", amount ?? 0);
            return TextUtil.StripRichText(text.GetLocalizedString());
        }

        private static string CurrentSeasonLevel()
        {
            // The visual sequence temporarily rewinds this label to the previous level.
            // Resolve the same native wording from current data without touching the animation.
            var source = _visual.seasonInnerAreaUI.seasonLevelLocEvent.StringReference;
            if (!SeasonLevels.TryGetValue(_visual, out var current)) return GameText.Of(_visual.seasonInnerAreaUI.seasonLevelLocEvent);
            var text = new UnityEngine.Localization.LocalizedString {
                TableReference = source.TableReference, TableEntryReference = source.TableEntryReference };
            text.SetIntVariable("count", current.Rank);
            return TextUtil.StripRichText(text.GetLocalizedString());
        }
        private static void AddRank(ListWidget list, string id, SeasonRankUI rank, Func<string> status)
        {
            Func<string> summary = () => Loc.T("logbook.rank_summary", new { name = GameText.Of(rank.headerLabel),
                rank = rank.levelLocEvent.gameObject.activeSelf ? GameText.Of(rank.levelLocEvent) : T("unranked") });
            // Keep the rank readable when no next reward exists. The native update
            // rebuilds this page if a reward later becomes available.
            if (rank.seasonRewardData == null)
            {
                list.Add(new StaticText("logbook:season:reward:" + id) { Label = new Dynamic<string>(summary) });
                return;
            }
            var entry = AddSeasonReward(list, id, GameText.Of(rank.headerLabel), () => rank.GetInventoryItemUI(), () => rank.seasonRewardData, status);
            entry.Label = new Dynamic<string>(() => Message.Join("\n", Message.Raw(summary()),
                Message.Raw(Loc.T("logbook.named_reward", new { name = SeasonRewardName(rank.seasonRewardData, rank.GetInventoryItemUI()) })),
                Message.Raw(RewardState(rank.seasonRewardData))).Resolve());
        }

        private static bool Claimable(Data.SeasonRewardData reward) => reward != null &&
            SeasonHelper.IsSeasonRewardValidForPlayer(_context.Player, reward.Guid, _context.World, _context.Assets);
        private static string RewardState(Data.SeasonRewardData reward) => reward == null ? "" :
            T(Claimable(reward) ? "claimable" : _context.World.GetSeasonDBRo().IsSeasonRewardClaimed(_context.Player, reward.Guid) ? "claimed" : "locked");

        private static string SeasonRewardName(Data.SeasonRewardData reward, InventoryItemUI ui)
        {
            if (reward == null) return "";
            // Match the native reward hover handler: manual currency icons do not
            // carry the reward's currency type or, for trinket currency, its amount.
            if (reward.CosmeticData != null) return GameText.Key(reward.CosmeticData.NameKey);
            if (reward.CosmeticBundleData != null) return GameText.Key(reward.CosmeticBundleData.NameKey);
            if (reward.EquipmentData != null) return GameText.Key(reward.EquipmentData.NameKey);
            var currency = reward.CurrencyAmount > 0 ? ui.currencyVisualData.ShinesVisualEntry
                : reward.TrinketCurrencyAmount > 0 ? ui.currencyVisualData.TrinketCurrencyVisualEntry : null;
            long amount = reward.CurrencyAmount > 0 ? reward.CurrencyAmount : reward.TrinketCurrencyAmount;
            return currency == null ? "" : Loc.T("logbook.amount", new {
                amount, name = GameText.CurrencyName(currency, amount) });
        }

        // Static cosmetic artwork, matching cosmetic quest rewards and the Cosmetics screen.
        private static string[] CosmeticLines(Data.SeasonRewardData reward)
        {
            if (reward?.CosmeticData != null)
            {
                var cosmetic = reward.CosmeticData;
                return new[] { CosmeticArtwork.Describe(cosmetic.Guid, "normal"), string.IsNullOrEmpty(cosmetic.AssetAddressNameplate) ? ""
                    : Loc.T("cosmetics.nameplate_art", new { text = CosmeticArtwork.Describe(cosmetic.Guid, "nameplate") }) }
                    .Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
            }
            if (reward?.CosmeticBundleData != null)
                return new[] { GameText.Format(reward.CosmeticBundleData.DescriptionKey, null),
                    CosmeticArtwork.Describe(reward.CosmeticBundleData.Guid, "normal") }.Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
            return Array.Empty<string>();
        }

        private static Button AddSeasonReward(ListWidget list, string id, string label, Func<InventoryItemUI> ui,
            Func<Data.SeasonRewardData> reward, Func<string> status)
        {
            var entry = list.Add(new Button("logbook:season:reward:" + id, () => Guard(() =>
            {
                if (Ready && !_pending && Claimable(reward()))
                { _pending = true; _claimRefocus = "logbook:season:reward:" + id; _visual.OnSeasonRewardSelected?.Invoke(reward()); }
            }))
            {
                Label = new Dynamic<string>(() => Message.Join("\n", new[] { label, SeasonRewardName(reward(), ui()), RewardState(reward()) }.Select(part => Message.Raw(part)).ToArray()).Resolve()),
                Hidden = new Dynamic<bool>(() => reward() == null),
                Enabled = new Dynamic<bool>(() => Ready && !_pending && Claimable(reward())),
            });
            Focus(entry, () => Highlight(ui().GetGameUIButton()));
            // The page rebuilds when native season data changes, so the reward kind is fixed per row.
            // The native icon stores the player as its item handle; describe the reward data instead.
            var current = reward();
            Func<string> details = () => Message.Join("\n", CosmeticLines(reward()).Select(line => Message.Raw(line)).ToArray()).Resolve();
            if (current?.EquipmentData != null)
            {
                ItemBufferSources.Equipment(entry, () => reward()?.EquipmentData, () => _context.Player);
                details = entry.DescriptionOverride ?? details;
            }
            else if (current?.CosmeticData != null || current?.CosmeticBundleData != null)
                ItemBufferSources.AttachSnapshot(entry, new[] { new ReviewBuffer("item", SeasonRewardName(current, ui()),
                    () => new[] { SeasonRewardName(reward(), ui()) }.Concat(CosmeticLines(reward())).ToArray()) });
            // The native status repeats general instructions, so it follows the reward details.
            entry.DescriptionOverride = () => Message.Join("\n", Message.Raw(details() ?? ""), Message.Raw(reward() == null ? "" : status())).Resolve();
            return entry;
        }

        private static IEnumerable<ActiveQuestInfo> VictoryQuests() => QuestSets().Where(s => s.ContainsSeasonAchievements())
            .SelectMany(s => s.questCategoryWrappers).SelectMany(c => c.activeQuestInfos);
        private static VictoryReward[] _victoryRewards = Array.Empty<VictoryReward>();

        private static string VictoryProgress()
        {
            var quests = VictoryQuests().ToArray();
            var parts = new List<Message> { Message.Raw(Loc.T("logbook.victory_objectives",
                new { complete = quests.Count(q => q.IsComplete), total = quests.Length })) };
            foreach (var reward in _victoryRewards.Where(VictoryClaimable))
                parts.Add(Message.Raw(Loc.T("logbook.victory_ready", new { name = VictoryRewardName(reward) })));
            var next = _victoryRewards.FirstOrDefault(row => !VictoryClaimed(row) && !VictoryClaimable(row));
            if (next != null)
                parts.Add(Message.Raw(Loc.T("logbook.victory_next_reward", new { name = VictoryRewardName(next), required = next.Threshold })));
            else if (_victoryRewards.Length > 0 && _victoryRewards.All(VictoryClaimed))
                parts.Add(Message.Raw(T("victory_all_claimed")));
            return Message.Join("\n", parts.ToArray()).Resolve();
        }

        private sealed class VictoryReward
        {
            internal string Guid;
            internal int Threshold;
        }
        private static Data.SeasonRewardData RewardData(string guid) => _context.Assets.TryGetData<Data.SeasonRewardData>(guid, out var data) ? data : null;
        private static VictoryGridRewardUI ResolveReward(string guid) => _visual.victoryBoardInnerAreaUI.victoryGridRewards
            .FirstOrDefault(r => r != null && r.gameObject.activeSelf && r.seasonRewardData?.Guid == guid);
        private static bool VictoryClaimable(VictoryReward row) => _context.World.GetSeasonDBRo().IsSeasonRewardClaimed(_context.Player, row.Guid)
            && _context.World.GetSeasonDBRo().IsSeasonRewardPending(_context.Player, row.Guid) && VictoryQuests().Count(q => q.IsComplete) >= row.Threshold;
        private static bool VictoryClaimed(VictoryReward row) => _context.World.GetSeasonDBRo().IsSeasonRewardClaimed(_context.Player, row.Guid)
            && !_context.World.GetSeasonDBRo().IsSeasonRewardPending(_context.Player, row.Guid);
        private static string VictoryRewardState(VictoryReward row) => T(VictoryClaimable(row) ? "claimable" : VictoryClaimed(row) ? "claimed" : "locked");
        private static string VictoryRewardName(VictoryReward row) => GameText.Key(RewardData(row.Guid)?.CosmeticData?.NameKey);
        private static string VictoryRewardLabel(VictoryReward row) => Message.Join("\n",
            Message.Raw(VictoryRewardName(row)), Message.Raw(VictoryRewardState(row)),
            Message.Raw(Loc.T("logbook.victory_required", new
            { complete = Math.Min(VictoryQuests().Count(q => q.IsComplete), row.Threshold), required = row.Threshold }))).Resolve();

        private static Button VictoryRewardButton(VictoryReward row)
        {
            var button = new Button("logbook:victory:rewards:" + row.Guid, () => Guard(() =>
            {
                if (!Ready || _pending || !VictoryClaimable(row)) return;
                var data = RewardData(row.Guid);
                if (data?.CosmeticData == null) return;
                PrepareNativePage();
                _pending = true;
                _visual.OnVictoryBoardRewardSelected?.Invoke(data, data.CosmeticData);
            }))
            {
                Label = new Dynamic<string>(() => VictoryRewardLabel(row)),
                Description = new Dynamic<string>(() => Message.Join("\n", CosmeticLines(RewardData(row.Guid)).Select(line => Message.Raw(line)).ToArray()).Resolve()),
                Enabled = new Dynamic<bool>(() => Ready && !_pending && VictoryClaimable(row)),
            };
            Focus(button, () => Highlight(ResolveReward(row.Guid)?.Item.GetGameUIButton()));
            return button;
        }

        private static void BuildVictory(TabPage page)
        {
            var thresholds = _context.Assets.GetOrLoadGlobalGameData().GetCurrentSeasonData().SeasonAchievementRewardListData.SeasonRewardsForAchievementLevel;
            _victoryRewards = thresholds.Where(t => t.GetReward()?.CosmeticData != null).OrderBy(t => t.Level).Select(t =>
            {
                var row = _victoryRewards.FirstOrDefault(r => r.Guid == t.GetReward().Guid)
                    ?? new VictoryReward { Guid = t.GetReward().Guid };
                row.Threshold = t.Level;
                return row;
            }).ToArray();
            var rewards = page.Children.OfType<ListWidget>().FirstOrDefault();
            var objectives = page.Children.OfType<Tree>().FirstOrDefault();
            if (rewards == null)
            {
                rewards = page.Add(new ListWidget("logbook:victory:rewards") { Label = new Dynamic<string>(() => T("rewards")) });
                objectives = page.Add(new Tree("logbook:victory:objectives") { Label = new Dynamic<string>(VictoryProgress) });
                rewards.QuickNav(Key.R);
                objectives.QuickNav(Key.O);
                Node(objectives, "incomplete", T("incomplete")).Label = new Dynamic<string>(() => T("incomplete"));
                Node(objectives, "complete", T("complete")).Label = new Dynamic<string>(() => T("complete"));
            }
            var rewardIds = _victoryRewards.Select(row => rewards.Id + ":" + row.Guid).ToArray();
            if (!rewards.Children.Select(child => child.Id).SequenceEqual(rewardIds))
                rewards.ReplaceChildren(_victoryRewards.Select(VictoryRewardButton));
            foreach (var button in rewards.Children)
            {
                var row = _victoryRewards.First(r => button.Id == rewards.Id + ":" + r.Guid);
                ItemBufferSources.AttachSnapshot(button, new[] { new ReviewBuffer("item", VictoryRewardName(row),
                    () => new[] { VictoryRewardName(row) }.Concat(CosmeticLines(RewardData(row.Guid))).ToArray()) });
            }
            var quests = VictoryQuests().ToArray();
            var manager = objectives.Manager;
            var capture = manager?.CaptureFocus(objectives);
            void UpdateObjectives()
            {
                foreach (var group in objectives.Children.Cast<TreeItem>())
                {
                    bool completed = group.Id.EndsWith(":complete");
                    var entries = quests.Where(info => info.IsComplete == completed).ToArray();
                    if (group.Children.Select(child => child.Id).SequenceEqual(entries.Select(info => group.Id + ":" + info.QuestData.Guid))) continue;
                    var staging = new TreeItem(group.Id);
                    foreach (var info in entries)
                    {
                        var data = info.QuestData;
                        var item = Node(staging, data.Guid, "");
                        item.Label = new Dynamic<string>(() => GameText.Key(data.NameKey));
                        item.FocusKey = "logbook:victory:objective:" + data.Guid;
                        Focus(item, () =>
                        {
                            var ui = _visual.victoryBoardInnerAreaUI.victoryGridButtons.FirstOrDefault(b => b.Item.VictoryBoardQuestData?.Guid == data.Guid);
                            Highlight(ui?.Item.GetGameUIButton());
                        });
                    }
                    var children = staging.GetChildren();
                    foreach (var child in children) staging.RemoveChild(child);
                    staging.Destroy();
                    group.ReplaceChildren(children, announce: false);
                }
                if (capture != null)
                {
                    var target = manager.FindByFocusKey(objectives, capture.Key);
                    for (var ancestor = target?.Parent; ancestor is TreeItem branch; ancestor = ancestor.Parent)
                        branch.Expand(silent: true, skipAnnouncement: true);
                    manager.RestoreFocus(objectives, capture, announce: false);
                }
            }
            if (manager != null) manager.Batch(UpdateObjectives, announce: false); else UpdateObjectives();
        }

        private static void BuildStatistics(TabPage page)
        {
            var tree = new Tree("logbook:statistics:tree") { Label = GameText.Label(_visual.superlativesButton) };
            Focus(tree, NativeTab.Superlatives);
            foreach (var set in _screen.playerSuperlativesWrapper.superlativeSetWrappers)
            {
                var group = Node(tree, set.superlativeSetData.Guid, GameText.Key(set.superlativeSetData.NameKey));
                Focus(group, () =>
                {
                    _screen.playerSuperlativesWrapper.SelectSuperlativeSet(set.superlativeSetData);
                    _visual.superlativesInnerAreaUI.Set(_screen.playerSuperlativesWrapper);
                }, NativeTab.Superlatives);
                foreach (var value in set.superlativeItemWrappers)
                {
                    var item = Node(group, value.superlativeData.Guid, Loc.T("logbook.stat", new { name = GameText.Key(value.superlativeData.NameKey), amount = value.value }));
                    Focus(item, () =>
                    {
                        _screen.playerSuperlativesWrapper.SelectSuperlativeSet(set.superlativeSetData);
                        _visual.superlativesInnerAreaUI.Set(_screen.playerSuperlativesWrapper);
                    }, NativeTab.Superlatives);
                }
            }
            ReplaceSection(page, 1, 1, new[] { tree });
            tree.QuickNav(Key.R);
        }
    }
}
