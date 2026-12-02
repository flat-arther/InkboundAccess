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

namespace InkboundAccess.Screens
{
    internal static partial class LogbookScreen
    {
        private sealed class SeasonLevel { internal int Rank; }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LogbookScreenVisual, SeasonLevel> SeasonLevels
            = new System.Runtime.CompilerServices.ConditionalWeakTable<LogbookScreenVisual, SeasonLevel>();
        private sealed class MilestoneRow
        {
            internal string Guid, Name, Progress, Xp;
            internal int Index;
            internal double? ProgressFraction;
            internal int? XpAmount;
        }

        private static void BuildMilestones(TabPage page)
        {
            var area = _visual.milestonesInnerAreaUI;
            var section = area.milestoneCategoryWrapper;
            if (section == null)
            {
                Replace(page, new[] { new ListWidget("logbook:milestones:unavailable") });
                var list = (ListWidget)page.Children[0];
                list.Add(new StaticText("logbook:milestones:message") { Label = SettingsControls.TextUnder(area.upsellContainer.transform) });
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
                        Progress = GameText.Of(ui.progressLocEvent), Xp = ui.xpContainer.activeSelf ? GameText.Of(ui.xpLocEvent) : "",
                        Index = i, ProgressFraction = progress, XpAmount = ui.xpContainer.activeSelf ? info.QuestData.CompletionXPReward : (int?)null });
                }
            }
            finally { area.RenderCurrentPage(); }
            var table = Table("logbook:milestones:table", GameText.Label(_visual.milestonesButton), rows,
                r => ((MilestoneRow)r).Guid, r => ((MilestoneRow)r).Name,
                Column("name", "milestone", r => ((MilestoneRow)r).Name, sort: r => ((MilestoneRow)r).Name),
                Column("progress", "progress", r => ((MilestoneRow)r).Progress, sort: r => ((MilestoneRow)r).ProgressFraction),
                Column("xp", "xp", r => ((MilestoneRow)r).Xp, sort: r => ((MilestoneRow)r).XpAmount));
            table.OnRowFocus.Subscribe(e =>
            {
                if (!(e.Row is MilestoneRow row) || !Ready) return;
                Guard(() => { area.paginationHelper.SetPage(row.Index / area.paginationHelper.ItemsPerPage, forceRender: true); area.RenderCurrentPage(); });
            });
            Replace(page, new[] { table });
        }

        private static void BuildSeason(TabPage page)
        {
            var area = _visual.seasonInnerAreaUI;
            var list = new ListWidget("logbook:season:list");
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
            Replace(page, new[] { list });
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
        private static string VictoryProgress()
        {
            var quests = VictoryQuests().ToArray();
            return Loc.T("logbook.victory_objectives", new { complete = quests.Count(q => q.IsComplete), total = quests.Length });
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
        // The native board highlights the next reward to earn only with colour and frame art.
        private static string VictoryRewardState(VictoryReward row) => T(VictoryClaimable(row) ? "claimable"
            : _context.World.GetSeasonDBRo().IsSeasonRewardClaimed(_context.Player, row.Guid)
                && !_context.World.GetSeasonDBRo().IsSeasonRewardPending(_context.Player, row.Guid) ? "claimed"
            : ResolveReward(row.Guid)?.completionState == VictoryGridRewardUI.CompletionState.NextToComplete ? "next_to_unlock" : "locked");
        // The native progress label, hidden once the reward is earned.
        private static string VictoryRewardProgress(VictoryReward row)
        {
            var label = ResolveReward(row.Guid)?.progressLocEvent;
            return label != null && label.gameObject.activeSelf ? GameText.Of(label) : "";
        }
        private static string VictoryRewardName(VictoryReward row) => GameText.Key(RewardData(row.Guid)?.CosmeticData?.NameKey);

        private static void BuildVictory(TabPage page)
        {
            var objectives = new Tree("logbook:victory:objectives") { Label = new Dynamic<string>(VictoryProgress) };
            var complete = Node(objectives, "complete", T("complete"));
            var incomplete = Node(objectives, "incomplete", T("incomplete"));
            foreach (var info in VictoryQuests())
            {
                var item = Node(info.IsComplete ? complete : incomplete, info.QuestData.Guid, GameText.Key(info.QuestData.NameKey));
                item.FocusKey = "logbook:victory:objective:" + info.QuestData.Guid;
                Focus(item, () =>
                {
                    var ui = _visual.victoryBoardInnerAreaUI.victoryGridButtons.FirstOrDefault(b => b.Item.VictoryBoardQuestData?.Guid == info.QuestData.Guid);
                    Highlight(ui?.Item.GetGameUIButton());
                });
            }
            var thresholds = _context.Assets.GetOrLoadGlobalGameData().GetCurrentSeasonData().SeasonAchievementRewardListData.SeasonRewardsForAchievementLevel;
            var rows = thresholds.Where(t => t.GetReward()?.CosmeticData != null).Select(t => new VictoryReward { Guid = t.GetReward().Guid, Threshold = t.Level }).ToArray();
            var rewards = Table("logbook:victory:rewards", T("rewards"), rows,
                r => ((VictoryReward)r).Guid, r => VictoryRewardName((VictoryReward)r),
                Column("name", "reward", r => VictoryRewardName((VictoryReward)r),
                    r => Message.Join("\n", CosmeticLines(RewardData(((VictoryReward)r).Guid)).Select(line => Message.Raw(line)).ToArray()).Resolve(),
                    sort: r => VictoryRewardName((VictoryReward)r)),
                Column("state", "state", r => VictoryRewardState((VictoryReward)r), sort: r => VictoryRewardState((VictoryReward)r)),
                Column("threshold", "required_completions", r => ((VictoryReward)r).Threshold.ToString(), sort: r => ((VictoryReward)r).Threshold),
                Column("progress", "progress", r => VictoryRewardProgress((VictoryReward)r), sort: r => ((VictoryReward)r).Threshold));
            rewards.OnRowFocus.Subscribe(e =>
            { if (e.Row is VictoryReward row && Ready) Guard(() => Highlight(ResolveReward(row.Guid)?.Item.GetGameUIButton())); });
            rewards.OnRowActivation.Subscribe(e =>
            {
                if (!(e.Row is VictoryReward row) || !Ready || _pending) return;
                Guard(() =>
                {
                    if (!VictoryClaimable(row)) return;
                    var data = RewardData(row.Guid);
                    if (data?.CosmeticData == null) return;
                    _pending = true;
                    _visual.OnVictoryBoardRewardSelected?.Invoke(data, data.CosmeticData);
                });
            });
            void SetAvailability()
            {
                foreach (var row in rewards.Children.OfType<DataTableRow>().Where(r => r.Row is VictoryReward))
                {
                    row.Enabled = new Dynamic<bool>(() => Ready && !_pending && VictoryClaimable((VictoryReward)row.Row));
                    var reward = (VictoryReward)row.Row;
                    ItemBufferSources.AttachSnapshot(row, new[] { new ReviewBuffer("item", VictoryRewardName(reward),
                        () => new[] { VictoryRewardName(reward) }.Concat(CosmeticLines(RewardData(reward.Guid))).ToArray()) });
                }
            }
            rewards.OnRebuilt.Subscribe(e => SetAvailability());
            SetAvailability();
            Replace(page, new Widget[] { objectives, rewards });
        }

        private static void BuildStatistics(TabPage page)
        {
            var tree = new Tree("logbook:statistics:tree");
            foreach (var set in _screen.playerSuperlativesWrapper.superlativeSetWrappers)
            {
                var group = Node(tree, set.superlativeSetData.Guid, GameText.Key(set.superlativeSetData.NameKey));
                Focus(group, () =>
                {
                    _screen.playerSuperlativesWrapper.SelectSuperlativeSet(set.superlativeSetData);
                    _visual.superlativesInnerAreaUI.Set(_screen.playerSuperlativesWrapper);
                });
                foreach (var value in set.superlativeItemWrappers)
                {
                    var item = Node(group, value.superlativeData.Guid, Loc.T("logbook.stat", new { name = GameText.Key(value.superlativeData.NameKey), amount = value.value }));
                    Focus(item, () =>
                    {
                        _screen.playerSuperlativesWrapper.SelectSuperlativeSet(set.superlativeSetData);
                        _visual.superlativesInnerAreaUI.Set(_screen.playerSuperlativesWrapper);
                    });
                }
            }
            Replace(page, new[] { tree });
        }
    }
}
