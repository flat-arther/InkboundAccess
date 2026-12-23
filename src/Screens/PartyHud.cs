using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Buffers;
using InkboundAccess.Events;
using InkboundAccess.Exploration;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.Networking;
using ShinyShoe.EcsEventSystem;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    [HarmonyPatch]
    internal static class PartyHud
    {
        // The separate invitation screen owns the root ID party:invite.
        private const string InviteActionKey = "invite-action";
        private static Tree _tree;
        private static PartyScreenVisual _visual;

        private static bool Available => WorldModel.Available && GameViewScreen.Root?.Manager != null;
        private static EntityHandle Player => WorldModel.Application.GetNetworkRo().LocalEntityHandleInWorld;
        private static WorldState.IReadonly World => LivePartyBuild.World;
        private static bool CanAct => Available && UIManager.Instance.ActiveRoot == GameViewScreen.Root && GameViewScreen.View.IsEnabled();
        private static string MemberKey(PartyMember member) => member.playerId + ":" + member.characterId;
        private static IEnumerable<PartyMember> Members => WorldModel.Application.GetPartyRo().Members;
        private static PartyMember Member(string key) => Available ? Members.FirstOrDefault(m => MemberKey(m) == key) : null;
        private static EntityHandle Resolve(string key)
        {
            var member = Member(key);
            return member == null ? EntityHandle.InvalidEntity
                : World.GetUnitCombatDBRo().GetEntityHandleByPlayerIdCharacterId(member.playerId, member.characterId);
        }

        internal static void Initialize()
        {
            TrackedQuests.Initialize();
            _tree = GameViewScreen.Root.Add(new Tree("party")
            {
                Label = new Dynamic<string>(() => Loc.T("party.title")),
                Hidden = new Dynamic<bool>(() => !Available),
            });
            _tree.QuickNav(Key.P);
            _tree.Bind(new InputBinding
            {
                Id = "ReturnToGame", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false, Description = "hud.return",
                Action = e => { e.Prevent(); UIManager.Instance.SetFocus(GameViewScreen.View); },
            });
        }

        private static string Label(string key) => LivePartyBuild.Read(() =>
        {
            var member = Member(key);
            if (member == null) return "";
            var parts = new List<Message> { Message.Raw(TextUtil.StripRichText(member.characterDisplayName)) };
            var owner = Resolve(key);
            if (owner == Player) parts.Add(Message.Raw(Loc.T("party.you")));
            if (member.isLeader) parts.Add(Message.Raw(Loc.T("party.leader")));
            if (LivePartyBuild.Valid(owner))
            {
                var units = World.GetUnitCombatDBRo();
                if (units.GetIsDead(owner)) parts.Add(Message.Raw(Loc.T("party.dead")));
                else
                {
                    var zone = units.GetCombatZoneEntityHandle(owner);
                    if (zone.IsValid && World.GetCombatZoneDBRo().TryGetCombatStateRo(zone, out var combat)
                        && combat.GetTurnPhaseStateMachineRo().GetCurrentTurnPhase() == TurnPhase.PlayerTurn)
                        parts.Add(Message.Raw(Loc.T(units.GetHasEndedTurnState(owner) ? "party.turn_ended" : "party.turn_active")));
                }
            }
            return Message.Join("\n", parts.ToArray()).Resolve();
        });

        private static string Description(string key) => MemberDescription(Resolve(key));

        /// <summary>The party member tooltip, also used by run results.</summary>
        internal static string MemberDescription(EntityHandle owner) => LivePartyBuild.Read(() =>
        {
            if (!LivePartyBuild.Valid(owner)) return Loc.T("party.unavailable");
            var units = World.GetUnitCombatDBRo();
            var lines = new List<string>();
            lines.Add(GameBufferSources.IdentityLine(owner, World));
            GameBufferSources.AddCurrencies(owner, World, lines);
            GameBufferSources.AddHealth(owner, World, lines, true);
            lines.Add(GameBufferSources.WillLine(owner, World));
            var zone = units.GetCombatZoneEntityHandle(owner);
            if (zone.IsValid && World.GetCombatZoneDBRo().TryGetCombatStateRo(zone, out var combat)
                && combat.GetTurnPhaseStateMachineRo().GetCurrentTurnPhase() == TurnPhase.PlayerTurn)
                lines.Add(units.GetGodModeEnabled(owner) ? Loc.T("buffers.movement_unlimited") : GameBufferSources.MovementLine(owner, World));
            GameBufferSources.AddStatuses(owner, World, lines, true);
            return Message.Join("\n", lines.Select(line => Message.Raw(line)).ToArray()).Resolve();
        });

        private static void Actions(string key)
        {
            if (!CanAct) return;
            var member = Member(key);
            if (member == null || Resolve(key) == Player) return;
            GameButtons.Click(MemberButton(member.playerId));
        }

        private static GameUIButton MemberButton(string playerId) => _visual == null ? null : _visual.characterDisplayUIs
            .FirstOrDefault(ui => ui != null && ui.gameObject.activeInHierarchy && ui.playerId == playerId && !ui.isPlayer)?.playerInteractButton;

        internal static string InviteLabel => UtilityLabel(false);

        private static string UtilityLabel(bool cancel)
        {
            string label = GameText.Label(Utility(cancel));
            if (label.Length == 0)
                label = GameText.UI(cancel ? "UI_PartyScreen_CancelSearch" : "UI_PartyScreen_FindParty");
            // Native action captions can stack words for layout.
            return label.Replace('\n', ' ');
        }

        private static GameUIButton Utility(bool cancel) => _visual == null ? null : _visual.characterDisplayUIs
            .Where(ui => ui != null && ui.gameObject.activeInHierarchy)
            .Select(ui => cancel ? ui.cancelSearchButton : ui.plusButton)
            .FirstOrDefault(button => button != null && button.gameObject.activeInHierarchy);

        internal static void Refresh()
        {
            try
            {
                if (_tree == null || !Available) return;
                var manager = UIManager.Instance;
                var focus = manager.CaptureFocus(_tree);
                manager.Batch(() =>
                {
                    var keep = new HashSet<string>();
                    var runDetails = RefreshRunDetails();
                    keep.Add(runDetails.Id);
                    if (_tree.GetChildIndex(runDetails) != 0) _tree.ReorderChild(runDetails, 0);
                    int index = 1;
                    foreach (var member in Members.OrderBy(m => Resolve(MemberKey(m)) == Player ? 0 : 1).ThenBy(m => m.characterDisplayName, StringComparer.InvariantCultureIgnoreCase))
                    {
                        string key = MemberKey(member);
                        var row = LivePartyBuild.Row(_tree, "member:" + key, () => Label(key), () => Description(key));
                        row.SetFocusSound(() => { var current = Member(key); if (current != null) MemberButton(current.playerId)?.PlayHoverAudio(); });
                        keep.Add(row.Id);
                        if (_tree.GetChildIndex(row) != index) _tree.ReorderChild(row, index);
                        index++;
                        bool self = Resolve(key) == Player;
                        if (self)
                        {
                            TrackedQuests.Refresh(row);
                            LivePartyBuild.RefreshSets(row, () => Resolve(key));
                        }
                        else if (!LivePartyBuild.Valid(Resolve(key))) row.ClearChildren();
                        else LivePartyBuild.Refresh(row, () => Resolve(key));
                        if (row.GetBinding("MemberActions") == null)
                        {
                            // Descendant rows have no activation handler, so Enter reaches this member.
                            row.Unbind("Activate");
                            row.Bind(new InputBinding
                            {
                                Id = "MemberActions", Key = UnityEngine.InputSystem.Key.Enter, Phase = InputPhase.Press, AllowRepeat = false,
                                Description = "party.actions", When = e => Resolve(key) != Player,
                                Action = e => { e.Prevent(); Actions(key); },
                            });
                        }
                    }
                    foreach (bool cancel in new[] { false, true })
                    {
                        var row = LivePartyBuild.Row(_tree, cancel ? "cancel-search" : InviteActionKey, () => UtilityLabel(cancel));
                        keep.Add(row.Id);
                        row.Hidden = new Dynamic<bool>(() => Utility(cancel) == null);
                        row.Enabled = new Dynamic<bool>(() => CanAct && Utility(cancel)?.CanBeActivated() == true);
                        if (row.GetBinding("Utility") == null)
                        {
                            row.Unbind("Activate");
                            row.Bind(new InputBinding
                            {
                                Id = "Utility", Key = UnityEngine.InputSystem.Key.Enter, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.activate",
                                Action = e => { e.Prevent(); if (CanAct) GameButtons.Click(Utility(cancel)); },
                            });
                            row.SetFocusSound(() => Utility(cancel)?.PlayHoverAudio());
                        }
                    }
                    foreach (var row in _tree.GetChildren()) if (!keep.Contains(row.Id)) _tree.Remove(row, destroy: true);
                    if (focus != null) manager.RestoreFocus(_tree, focus, announce: false);
                }, announce: false);
            }
            catch (Exception error) { Plugin.Log.LogError($"[PartyHud] {error}"); }
        }

        private static TreeItem RefreshRunDetails()
        {
            var branch = LivePartyBuild.Row(_tree, "run-details", () => GameText.UI("UI_MainMenuScreen_ResumeRunUI_RunDetails"));
            var keep = new HashSet<string>();
            int index = 0;
            foreach (var entry in GameBufferSources.RunEntries())
            {
                if (string.IsNullOrWhiteSpace(TextUtil.StripRichText(entry.Text))) continue;
                string id = entry.Id;
                var row = LivePartyBuild.Row(branch, id,
                    () => GameBufferSources.RunEntries().FirstOrDefault(current => current.Id == id).Text);
                keep.Add(row.Id);
                if (branch.GetChildIndex(row) != index) branch.ReorderChild(row, index);
                index++;
            }
            foreach (var row in branch.GetChildren())
                if (!keep.Contains(row.Id)) branch.Remove(row, destroy: true);
            return branch;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.PartyScreen), "OnRegisterVisual")]
        internal static void Register(PartyScreenVisual visual) { _visual = visual; ScreenLifecycle.Schedule(Refresh); }

        internal static void Reset() { _tree?.ClearChildren();  }
    }
}
