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
            internal string Id, QuestId, Label, Description;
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
                        ScreenReader.Say(entries.Count == 0 ? Loc.T("quests.empty")
                            : Message.Join("\n", entries.Select(entry => Message.Raw(entry.Label)).ToArray()).Resolve());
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
                    state = Loc.T(info.IsComplete ? "quests.complete" : !info.IsStarted ? "quests.not_started"
                        : !data.AutoComplete && !string.IsNullOrWhiteSpace(description) ? "quests.turn_in" : "quests.in_progress");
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
                    state = Message.Join("\n", Message.Raw(Loc.T(readout.StatusKey)),
                        Message.Raw(readout.ShowCount ? Loc.T("quests.progress", new { current = readout.Current, required = readout.Required }) : "")).Resolve();
                }
                string name = data.HideDisplayName || (data.Passive && data.UseObjectiveTextIfPassive) ? description : GameText.Key(data.NameKey);
                if (string.IsNullOrWhiteSpace(name)) name = Loc.T("quests.objective");
                entries.Add(new Entry { Id = "quest:" + data.Guid, QuestId = data.Guid,
                    Label = Message.Join("\n", Message.Raw(name), Message.Raw(state)).Resolve(), Description = description });
            }
            var pending = new List<(ShinyShoe.Ares.SharedSOs.QuestData, EntityHandle)>();
            ObjectivesHelper.CollectPendingItemDraftQuestRewards(player, pending, world, app.AssetLibrary);
            foreach (var reward in pending)
                entries.Add(new Entry { Id = "reward:" + reward.Item1.Guid + ":" + reward.Item2.Handle, QuestId = reward.Item1.Guid,
                    Label = Message.Join("\n", Message.Raw(GameText.Key(reward.Item1.NameKey)), Message.Raw(Loc.T("quests.reward"))).Resolve() });
            return entries;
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
            var branch = LivePartyBuild.Row(self, "tracked-quests", () => Loc.T("quests.tracked"));
            var entries = Collect();
            var keep = new HashSet<string>();
            foreach (var entry in entries)
            {
                string id = entry.Id;
                var row = LivePartyBuild.Row(branch, id, () => Resolve(id)?.Label, () => Resolve(id)?.Description);
                keep.Add(row.Id);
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
