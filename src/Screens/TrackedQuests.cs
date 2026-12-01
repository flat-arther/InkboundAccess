using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Events;
using InkboundAccess.Exploration;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.EcsEventSystem;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;
using NativeLogbook = ShinyShoe.LogbookScreen;

namespace InkboundAccess.Screens
{
    internal static class TrackedQuests
    {
        private sealed class Entry
        {
            internal string Id, QuestId, Label;
        }

        internal static void Initialize()
        {
            ModInput.RegisterGameAction(new InputBinding
            {
                Id = "ReadTrackedQuests", Key = Key.O, Description = "quests.read",
                When = e => WorldModel.Available,
                Action = e =>
                {
                    e.Prevent();
                    if (e.IsRepeat) return;
                    try
                    {
                        var entries = Collect();
                        string objective = ModTutorialScreen.CurrentObjective;
                        var lines = entries.Select(entry => Message.Raw(entry.Label));
                        if (!string.IsNullOrEmpty(objective)) lines = new[] { Message.Raw(objective) }.Concat(lines);
                        var readout = Message.Join("\n", lines.ToArray());
                        ScreenReader.Say(readout.IsEmpty ? Loc.T("quests.empty") : readout.Resolve());
                    }
                    catch (Exception error) { Plugin.Log.LogError($"[TrackedQuests] {error}"); }
                },
            });
        }

        private static List<Entry> Collect()
        {
            var entries = new List<Entry>();
            if (!WorldModel.Available) return entries;
            var app = WorldModel.Application;
            var world = app.WorldClient.GetWorldStateRo();
            var player = app.GetNetworkRo().LocalEntityHandle;
            var quests = world.GetQuestDBRo();
            if (!quests.GetHasEntity(player)) return entries;
            GameText.Localization = app.GetLocalizationRo();
            var ids = new List<string>();
            var infos = new List<ActiveQuestInfo>();
            quests.GetAllTrackedQuests(player, ids);
            ObjectivesHelper.CollectQuestInformation(player, ids, infos, app.WorldClient.GetWorldEngineRo(), world, app.AssetLibrary, quests);
            foreach (var info in infos.OrderBy(info => info.QuestData.Passive || info.QuestData.RunOnly ? 1 : 0))
            {
                var data = info.QuestData;
                var current = info.CurrentObjective;
                var sub = current == null ? null : info.SubObjectiveProgress.FirstOrDefault(s => s.ObjectiveData == current && !s.IsFinished());
                if (sub == null && current != null) sub = info.SubObjectiveProgress.LastOrDefault(s => s.ObjectiveData == current);
                string description = "";
                string state;
                if (current == null)
                {
                    description = GameText.Key(info.IsStarted ? data.TurnInObjectiveText : data.PreObjectiveText);
                    string key = info.IsComplete ? "quests.complete" : !info.IsStarted ? "quests.not_started"
                        : !data.AutoComplete && !string.IsNullOrWhiteSpace(description) ? "quests.turn_in" : null;
                    state = key == null ? "" : Loc.T(key);
                }
                else
                {
                    bool composite = current.IsCompositeObjective;
                    int progress = composite ? info.GetProgressForCompositeObjective(current) : sub?.Progress ?? 0;
                    int required = composite ? info.GetRequiredProgressForCompositeObjective(current) : sub?.RequiredProgressToComplete ?? 0;
                    bool finished = progress >= required;
                    bool blocked = sub != null && !sub.IsCompletionAllowed;
                    bool hidden = !composite && sub?.SubObjectiveData.ObfuscateSubobjectiveUntilCompleted == true && !finished;
                    bool count = composite ? !current.HideCompositveObjectiveCount : sub?.SubObjectiveData.ShowCount == true;
                    description = hidden ? Loc.T("logbook.hidden_objective") : GameText.Key(composite ? current.CompositeObjectiveDescription : sub?.SubObjectiveData.Description);
                    var readout = new QuestProgress(progress, required, blocked, hidden, count);
                    state = readout.ShowCount ? Loc.T("quests.progress", new { current = readout.Current, required = readout.Required })
                        : readout.StatusKey == null ? "" : Loc.T(readout.StatusKey);
                }
                // Name, then objective, then its count or status. Quests whose native name is hidden
                // read only their objective, so it is not spoken twice.
                bool nameless = data.HideDisplayName || (data.Passive && data.UseObjectiveTextIfPassive);
                string name = nameless ? "" : GameText.Key(data.NameKey);
                if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(description)) name = Loc.T("quests.objective");
                if (name == description) description = "";
                entries.Add(new Entry { Id = "quest:" + data.Guid, QuestId = data.Guid,
                    Label = Message.Join("\n", Message.Raw(name), Message.Raw(description), Message.Raw(state)).Resolve() });
            }
            var pending = new List<(ShinyShoe.Ares.SharedSOs.QuestData, EntityHandle)>();
            ObjectivesHelper.CollectPendingItemDraftQuestRewards(player, pending, world, app.AssetLibrary);
            foreach (var reward in pending)
                entries.Add(new Entry { Id = "reward:" + reward.Item1.Guid + ":" + reward.Item2.Handle, QuestId = reward.Item1.Guid,
                    Label = Message.Join("\n", Message.Raw(GameText.Key(reward.Item1.NameKey)), Message.Raw(Loc.T("quests.reward"))).Resolve() });
            return entries;
        }

        // Matches the Logbook's Tracked quests list: "Tracked quests, 2 of 5".
        private static string BranchLabel()
        {
            if (!WorldModel.Available) return Loc.T("quests.tracked");
            var app = WorldModel.Application;
            var quests = app.WorldClient.GetWorldStateRo().GetQuestDBRo();
            var player = app.GetNetworkRo().LocalEntityHandle;
            if (!quests.GetHasEntity(player)) return Loc.T("quests.tracked");
            var ids = new List<string>();
            quests.GetAllTrackedQuests(player, ids);
            int max = app.AssetLibrary.GetOrLoadGlobalGameData().GetMaxTrackedQuests();
            return max > 0 ? Loc.T("logbook.tracked_quests", new { count = ids.Count, max })
                : Loc.T("logbook.tracked_quests_unlimited", new { count = ids.Count });
        }

        private static Entry Resolve(string id) => Collect().FirstOrDefault(entry => entry.Id == id);

        private static void Open(string id)
        {
            try
            {
                var fresh = Resolve(id);
                if (fresh == null) return;
                var app = WorldModel.Application;
                if (app.AssetLibrary.TryGetData<ShinyShoe.Ares.SharedSOs.QuestData>(fresh.QuestId, out var data))
                    app.EventSystemState.AddEvent(EventOpenLogbookScreen.Create(NativeLogbook.OpenReason.PlayerInput,
                        LogbookScreenVisual.Tab.Quests, data.QuestType, data, 1, false, 0));
            }
            catch (Exception error) { Plugin.Log.LogError($"[TrackedQuests] Open: {error}"); }
        }

        internal static void Refresh(TreeItem self)
        {
            var branch = LivePartyBuild.Row(self, "tracked-quests", BranchLabel);
            var entries = Collect();
            var keep = new HashSet<string>();
            int index = 0;
            foreach (var entry in entries)
            {
                string id = entry.Id;
                var row = LivePartyBuild.Row(branch, id, () => Resolve(id)?.Label);
                keep.Add(row.Id);
                // Follow the native order when quests are tracked, untracked or rewarded mid-session.
                if (branch.GetChildIndex(row) != index) branch.ReorderChild(row, index);
                index++;
                if (row.GetBinding("OpenQuest") != null) continue;
                row.Unbind("Activate");
                row.Bind(new InputBinding
                {
                    Id = "OpenQuest", Key = Key.Enter, Phase = InputPhase.Press, AllowRepeat = false, Description = "quests.open",
                    Action = e =>
                    {
                        e.Prevent();
                        Open(id);
                    },
                });
            }
            if (entries.Count == 0)
            {
                var empty = LivePartyBuild.Row(branch, "empty", () => Loc.T("quests.empty"));
                keep.Add(empty.Id);
            }
            foreach (var row in branch.GetChildren()) if (!keep.Contains(row.Id)) branch.Remove(row, destroy: true);
        }
    }
}
