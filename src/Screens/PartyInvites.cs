using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using UnityEngine.InputSystem;
using Button = InkboundAccess.UI.Widgets.Button;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    internal static partial class PartyMenus
    {
        private static Panel _inviteRoot;
        private static TabControl _inviteTabs;
        private static ListWidget _friends;
        private static bool _syncingInviteTab;
        private static string _inviteParty;
        private static readonly Dictionary<string, (string Label, string Value)> FriendStates = new Dictionary<string, (string, string)>();

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.PartyInviteScreen), "OnRegisterVisual")]
        private static void RegisterInvite(PartyInviteScreenVisual visual) => Guard(() =>
        {
            _inviteRoot?.RemoveFromParent(destroy: true);
            ClearInvite();
            _invite = visual;
            _inviteRoot = Root("party:invite", () => GameText.UI("UI_PartyInviteScreen_Invite"), visual);
            _inviteTabs = _inviteRoot.Add(new TabControl("party:invite:tabs"));
            var parties = _inviteTabs.AddPage(new TabPage("party:invite:parties")
            { Label = new Dynamic<string>(() => GameText.Label(visual.partiesButton)) });
            var friends = _inviteTabs.AddPage(new TabPage("party:invite:friends")
            { Label = new Dynamic<string>(() => GameText.Label(visual.friendsButton)) });
            var area = visual.partiesInnerAreaUI;
            parties.Add(new StaticText(parties.Id + ":restriction")
            {
                Label = new Dynamic<string>(() => SettingsControls.TextUnder(area.inPartyObject.transform)),
                Hidden = new Dynamic<bool>(() => !area.inPartyObject.activeSelf),
            });
            var pools = parties.Add(new ListWidget(parties.Id + ":pools")
            { Label = new Dynamic<string>(() => GameText.UI("UI_PartyInviteScreen_SelectRunType")) });
            int pool = 0;
            foreach (var frame in new[] { area.matchmakingUnranked, area.matchmakingRanked, area.matchmakingDaily })
                pools.Add(new Checkbox(pools.Id + ":" + pool++)
                {
                    Label = new Dynamic<string>(() => GameText.Of(frame.runTypeLabel)),
                    ValueGetter = () => frame.IsChecked,
                    ValueSetter = value => Guard(() => { if (Ready(visual, _inviteRoot) && value != frame.IsChecked) GameButtons.Click(frame.Button); }),
                }.Mirror(frame.Button));
            var sizes = parties.Add(new ListWidget(parties.Id + ":sizes")
            { Label = new Dynamic<string>(() => GameText.UI("UI_PartyInviteScreen_SelectPartySizes")) });
            int size = 2;
            foreach (var checkbox in new[] { area.partyControl2P, area.partyControl3P, area.partyControl4P })
            {
                int count = size++;
                sizes.Add(new Checkbox(sizes.Id + ":" + count)
                {
                    Label = new Dynamic<string>(() => GameText.UI(count == 2 ? "UI_Logbook_Leaderboard_TwoPlayers"
                        : count == 3 ? "UI_Logbook_Leaderboard_ThreePlayers" : "UI_Logbook_Leaderboard_FourPlayers")),
                    ValueGetter = () => checkbox.IsChecked,
                    ValueSetter = value => Guard(() => { if (Ready(visual, _inviteRoot) && value != checkbox.IsChecked) GameButtons.Click(checkbox.Button); }),
                }.Mirror(checkbox.Button));
            }
            InviteButton(parties, "search", area.searchButton);
            _friends = friends.Add(new ListWidget(friends.Id + ":list")
            { Label = new Dynamic<string>(() => GameText.Label(visual.friendsButton)) });
            _friends.Add(new StaticText(_friends.Id + ":loading")
            {
                Label = new Dynamic<string>(() => Loc.T("logbook.loading")),
                Hidden = new Dynamic<bool>(() => !visual.friendsInnerAreaUI.joinSpinner.gameObject.activeSelf),
            });
            _friends.Add(new StaticText(_friends.Id + ":empty")
            {
                Label = new Dynamic<string>(() => Loc.T("logbook.no_results")),
                Hidden = new Dynamic<bool>(() => visual.friendsInnerAreaUI.joinSpinner.gameObject.activeSelf || FriendStates.Count != 0),
            });
            InviteButton(friends, "refresh", visual.friendsInnerAreaUI.refreshButton);
            foreach (var page in new[] { parties, friends })
            {
                var close = InviteButton(page, "close", visual.xButton);
                close.Label = new Dynamic<string>(() => GameText.DialogOption("Close"));
            }
            _inviteRoot.Bind(new InputBinding
            {
                Id = "Cancel", Key = Key.Escape, Phase = InkboundAccess.Input.InputPhase.Press,
                AllowRepeat = false, Description = "action.cancel",
                Action = e => { e.Prevent(); ((Button)_inviteTabs.ActivePage.Children.Last()).Activate(e); },
            });
            _inviteTabs.OnSelectionChanged.Subscribe(e => Guard(() =>
            {
                if (_syncingInviteTab) return;
                var button = e.Index == 0 ? visual.partiesButton : visual.friendsButton;
                button.PlaySelectAudio();
                // Select synchronously so native visibility/eligibility is ready before page entry.
                visual.SetTab(e.Index == 0 ? PartyInviteScreenVisual.Tab.Parties : PartyInviteScreenVisual.Tab.Friends);
            }));
            for (int i = 0; i < 2; i++)
            {
                var native = i == 0 ? visual.partiesButton : visual.friendsButton;
                _inviteTabs.GetPage(i).Enabled = new Dynamic<bool>(() => native != null && native.Button.IsInteractable()
                    && (native.State == GameUIButton.StateType.Enabled || native.State == GameUIButton.StateType.Activated));
                _inviteTabs.TabStrip.Children[i].SetFocusSound(() => native.PlayHoverAudio());
            }
            // Both pages exist before the native opening selects its initial tab and mounts the root.
        });

        private static Button InviteButton(TabPage page, string key, GameUIButton native) => page.Add(
            new Button(page.Id + ":" + key, () => Guard(() =>
            {
                if (Ready(_invite, _inviteRoot)) GameButtons.Click(native);
            })) { Label = new Dynamic<string>(() => GameText.Label(native)) }.Mirror(native));

        private static void SyncInvite()
        {
            if (_inviteRoot == null || _invite == null) return;
            var manager = UIManager.Instance;
            if (!_invite.IsVisible())
            {
                // Detach only for an actual native closure, never for a data refresh.
                if (_inviteRoot.Manager != null) manager.Remove(_inviteRoot.Id, destroy: false);
                _inviteParty = null;
                return;
            }
            int index = _invite.lastTab == PartyInviteScreenVisual.Tab.Friends ? 1 : 0;
            if (_inviteTabs.ActiveIndex != index)
            {
                _syncingInviteTab = true;
                try { _inviteTabs.SetActivePage(index, focus: _inviteRoot.Manager != null); }
                finally { _syncingInviteTab = false; }
            }
            RefreshFriends();
            if (_inviteRoot.Manager == null)
            {
                SettingsControls.ResetFocus(_inviteRoot, _inviteTabs);
                manager.Add(_inviteRoot, focusTarget: _inviteTabs.TabStrip.Children[index]);
            }
            if (WorldModel.Available)
            {
                var party = WorldModel.Application.GetPartyRo();
                string signature = party.PartyId + ":" + string.Join("|", party.Members.Select(member => member.playerId).OrderBy(id => id));
                bool changed = _inviteParty != null && _inviteParty != signature;
                _inviteParty = signature;
                // Native friend eligibility otherwise remains at the last friends-list response.
                if (changed) _invite.Friends_OnRequestFriendListsRefresh?.Invoke();
            }
        }

        private static FriendEntryUI Friend(string id) => _invite == null ? null : _invite.friendsInnerAreaUI.prefabPoolingHelper?.GetInstances()
            .FirstOrDefault(entry => entry != null && entry.gameObject.activeSelf && entry.Friend?.playerId == id);

        private static void RefreshFriends()
        {
            var instances = _invite.friendsInnerAreaUI.prefabPoolingHelper?.GetInstances();
            if (instances == null) return;
            var manager = UIManager.Instance;
            var focus = manager.CaptureFocus(_friends);
            bool structureChanged = false;
            var keep = new HashSet<string> { _friends.Id + ":loading", _friends.Id + ":empty" };
            int index = 2;
            foreach (var native in instances.Where(entry => entry != null && entry.gameObject.activeSelf && entry.Friend.HasValue))
            {
                string id = native.Friend.Value.playerId;
                string widgetId = _friends.Id + ":" + id;
                keep.Add(widgetId);
                var row = _friends.Children.FirstOrDefault(w => w.Id == widgetId);
                if (row == null)
                {
                    structureChanged = true;
                    row = _friends.Add(new Button(widgetId, () => Guard(() =>
                    {
                        if (Ready(_invite, _inviteRoot) && CanInviteFriend(id)) GameButtons.Click(Friend(id)?.InviteButton);
                    }))
                    {
                        Label = new Dynamic<string>(() => GameText.Of(Friend(id)?.friendLabel)),
                        Value = new Dynamic<string>(() => FriendActivity(id)),
                        Enabled = new Dynamic<bool>(() => CanInviteFriend(id)),
                        Hidden = new Dynamic<bool>(() => Friend(id) == null),
                    });
                    row.SetFocusSound(() => Friend(id)?.FallbackButton?.PlayHoverAudio());
                }
                if (_friends.GetChildIndex(row) != index)
                {
                    _friends.ReorderChild(row, index);
                    structureChanged = true;
                }
                index++;
                var state = (row.GetLabel(), row.GetValue());
                if (!FriendStates.TryGetValue(id, out var previous) || previous != state)
                {
                    FriendStates[id] = state;
                    row.Refresh();
                }
            }
            foreach (var row in _friends.GetChildren())
                if (!keep.Contains(row.Id))
                {
                    _friends.Remove(row, destroy: true);
                    structureChanged = true;
                }
            foreach (var id in FriendStates.Keys.Where(id => !keep.Contains(_friends.Id + ":" + id)).ToArray()) FriendStates.Remove(id);
            // Restoring unchanged focus every frame continually postpones its queued announcement.
            // Text/state refreshes keep the same widgets and need no focus operation.
            if (structureChanged && focus != null) manager.RestoreFocus(_friends, focus, announce: false);
        }

        private static bool CanInviteFriend(string id)
        {
            var entry = Friend(id);
            if (entry?.InviteButton?.CanBeActivated() != true || !WorldModel.Available) return false;
            var party = WorldModel.Application.GetPartyRo();
            return party.Members.Count() < 4 && party.Members.All(member => member.playerId != id)
                && entry.Friend?.partyId != party.PartyId;
        }

        private static string FriendActivity(string id)
        {
            if (!(Friend(id)?.Friend is PlatformFriend friend)) return "";
            return Message.Join("\n", Message.Raw(Loc.T(friend.isOnline ? "party.online" : "party.offline")),
                Message.Raw(friend.isPlayingArtemis ? Loc.T(friend.isInHub ? "party.in_hub" : "party.in_run") : "")).Resolve();
        }

        private static void ClearInvite()
        {
            _inviteRoot = null; _inviteTabs = null; _friends = null; _invite = null;
            _inviteParty = null; _syncingInviteTab = false; FriendStates.Clear();
        }
    }
}
