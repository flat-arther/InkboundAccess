using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.Networking;

namespace InkboundAccess.Screens
{
    internal static partial class ChatScreen
    {
        // Keep copied identities, never the mutable native roster or pooled Components.
        private static Dictionary<string, string> _partyMembers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static string _partyId, _partyLeader, _partyTitle, _presenceServer;
        private sealed class PartyName { internal string Name; }
        private static readonly ConditionalWeakTable<PartyMember[], PartyName> PartyNames = new ConditionalWeakTable<PartyMember[], PartyName>();
        private static readonly HashSet<string> Disconnected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> Departed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static bool IsRosterNotice(MsgLocalizedText text, int depth = 0)
        {
            if (text == null || depth > 16) return false;
            return text.textKey == MsgLocKey.JoinedParty.GetKey() || text.textKey == MsgLocKey.LeftParty.GetKey()
                || (text.textArgs?.Any(arg => arg != null && IsRosterNotice(arg.valueLoc, depth + 1)) ?? false);
        }

        private static void PartyEntry(string text)
        {
            string clean = TextUtil.StripRichText(text);
            if (string.IsNullOrWhiteSpace(clean)) return;
            Record(Category.System, clean, new ChatUIEntry());
            if (Spoken(Category.System)) ScreenReader.Say(clean);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(PartySystem), "SetParty")]
        private static void PartyChanged(PartySystem.Components comps) => Guard(() =>
            UpdateParty(comps.party.PartyId, comps.party.Members, comps.playerAccount.PlayerId,
                PartyNameFor(comps.party.Members),
                (key, name) => comps.localizationRo.Localize(MsgLocalizedText.Create(key, MsgLocArg.PlayerName, name))));

        // The native State drops PartyWrapper.name. Associate a copied name with the returned
        // roster before the native completion handler schedules SetParty on the game thread.
        [HarmonyPrefix, HarmonyPatch(typeof(BackendPartyService), nameof(BackendPartyService.CreateParty))]
        private static void CapturePartyName(ref Action<RequestResult, PartyWrapper> onComplete)
            => onComplete = WithPartyName(onComplete);

        [HarmonyPrefix, HarmonyPatch(typeof(BackendPartyService), nameof(BackendPartyService.GetParty))]
        private static void CaptureRefreshedPartyName(ref Action<RequestResult, PartyWrapper> onComplete)
            => onComplete = WithPartyName(onComplete);

        [HarmonyPrefix, HarmonyPatch(typeof(BackendPartyService), nameof(BackendPartyService.ChangeParty))]
        private static void CaptureJoinedPartyName(ref Action<RequestResult, PartyWrapper> onComplete)
            => onComplete = WithPartyName(onComplete);

        [HarmonyPrefix, HarmonyPatch(typeof(BackendPartyService), nameof(BackendPartyService.RemovePartyMember))]
        private static void CaptureRemainingPartyName(ref Action<RequestResult, PartyWrapper> onComplete)
            => onComplete = WithPartyName(onComplete);

        [HarmonyPrefix, HarmonyPatch(typeof(BackendPartyService), nameof(BackendPartyService.KickPartyMember))]
        private static void CaptureKickedPartyName(ref Action<RequestResult, PartyWrapper> onComplete)
            => onComplete = WithPartyName(onComplete);

        private static Action<RequestResult, PartyWrapper> WithPartyName(Action<RequestResult, PartyWrapper> complete)
            => (result, party) =>
            {
                Guard(() => {
                    if (result.Success && party?.members != null)
                        PartyNames.GetValue(party.members, _ => new PartyName()).Name = party.name;
                });
                complete?.Invoke(result, party);
            };

        private static string PartyNameFor(PartyMember[] members)
            => PartyNames.TryGetValue(members, out var info) ? info.Name : null;

        private static string PartyTitle(string name, PartyMember[] members)
        {
            string clean = TextUtil.StripRichText(name ?? "").Trim();
            if (!string.IsNullOrWhiteSpace(clean)) return clean;
            string leader = members.FirstOrDefault(m => m.isLeader)?.characterDisplayName;
            if (string.IsNullOrWhiteSpace(leader)) leader = members.FirstOrDefault(m => !string.IsNullOrWhiteSpace(m.characterDisplayName))?.characterDisplayName;
            return string.IsNullOrWhiteSpace(leader) ? Loc.T("chat.party_unnamed")
                : Loc.T("chat.party_player_name", new { player = TextUtil.StripRichText(leader) });
        }

        private static void UpdateParty(string partyId, PartyMember[] members, string localId, string partyName,
            Func<MsgLocKey, string, string> localize)
        {
            var current = members.Where(m => !string.IsNullOrEmpty(m.playerId))
                .GroupBy(m => m.playerId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().characterDisplayName, StringComparer.OrdinalIgnoreCase);
            string leader = members.FirstOrDefault(m => m.isLeader)?.playerId;
            bool same = string.Equals(_partyId, partyId, StringComparison.OrdinalIgnoreCase);
            string title = PartyTitle(partyName, members);
            var messages = new List<string>();
            if (!same)
            {
                if (_partyMembers.Count > 1) messages.Add(Loc.T("chat.party_you_left", new { party = _partyTitle }));
                if (current.Count > 1) messages.Add(Loc.T("chat.party_you_joined", new { party = title }));
                Disconnected.Clear(); Departed.Clear();
            }
            else
            {
                foreach (var member in current.Where(m => !_partyMembers.ContainsKey(m.Key)))
                    if (!string.Equals(member.Key, localId, StringComparison.OrdinalIgnoreCase))
                        messages.Add(localize(MsgLocKey.JoinedParty, member.Value));
                foreach (var member in _partyMembers.Where(m => !current.ContainsKey(m.Key)))
                {
                    messages.Add(localize(MsgLocKey.LeftParty, member.Value));
                    Disconnected.Remove(member.Key); Departed.Remove(member.Key);
                }
                if (current.Count > 1 && !string.IsNullOrEmpty(_partyLeader) && leader != null
                    && !string.Equals(leader, _partyLeader, StringComparison.OrdinalIgnoreCase))
                    messages.Add(Loc.T("chat.party_leader", new { player = current[leader] }));
            }
            _partyId = partyId; _partyMembers = current; _partyLeader = leader; _partyTitle = title;
            foreach (string message in messages) PartyEntry(message);
        }

        private static bool PartyConnection(UnitCombatDB database, EntityHandle handle, out string player, out string name)
        {
            player = name = null;
            if (!ThreadUtil.IsCurrentlyInMainThread()) return false;
            var app = WorldModel.Application;
            if (!WorldModel.Available || !ReferenceEquals(database, app.GetWorldClientRo().GetWorldStateRo().GetUnitCombatDBRo())
                || !database.GetHasEntity(handle)) return false;
            string server = app.GetNetworkRo().CurrentServerInstanceId;
            if (_presenceServer != server)
            {
                _presenceServer = server; Disconnected.Clear(); Departed.Clear();
            }
            player = database.GetPlayerId(handle);
            if (string.Equals(player, app.GetPlayerAccountRo().PlayerId, StringComparison.OrdinalIgnoreCase)) return false;
            string playerId = player;
            var member = app.GetPartyRo().Members.FirstOrDefault(m => string.Equals(m.playerId, playerId, StringComparison.OrdinalIgnoreCase));
            if (member == null) return false;
            name = member.characterDisplayName;
            return true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(UnitCombatDB), nameof(UnitCombatDB.SetIsUnitSuspended))]
        private static void PartySuspended(UnitCombatDB __instance, EntityHandle entHandle, bool setIsUnitSuspended) => Guard(() =>
        {
            if (!PartyConnection(__instance, entHandle, out string player, out string name)) return;
            bool changed = setIsUnitSuspended ? Disconnected.Add(player) : Disconnected.Remove(player);
            if (changed) PartyEntry(Loc.T(setIsUnitSuspended ? "chat.party_disconnected" : "chat.party_reconnected", new { player = name }));
        });

        [HarmonyPrefix, HarmonyPatch(typeof(SpawnUnitHelper), nameof(SpawnUnitHelper.RemoveUnit))]
        private static void PartyWorldDeparture(EntityHandle unitHandle, WorldState worldState) => Guard(() =>
        {
            if (!ThreadUtil.IsCurrentlyInMainThread()) return;
            if (!PartyConnection(worldState.GetUnitCombatDB(), unitHandle, out string player, out string name)) return;
            if (Departed.Add(player) && !Disconnected.Contains(player))
                PartyEntry(Loc.T("chat.party_left_world", new { player = name }));
        });

        [HarmonyPostfix, HarmonyPatch(typeof(UnitCombatDB), nameof(UnitCombatDB.SetPlayerIdCharacterId))]
        private static void PartyWorldReturn(UnitCombatDB __instance, EntityHandle entHandle) => Guard(() =>
        {
            if (!PartyConnection(__instance, entHandle, out string player, out string name)) return;
            bool departed = Departed.Remove(player);
            bool disconnected = Disconnected.Remove(player);
            if (departed || disconnected)
                PartyEntry(Loc.T(disconnected ? "chat.party_reconnected" : "chat.party_returned_world", new { player = name }));
        });
    }
}
