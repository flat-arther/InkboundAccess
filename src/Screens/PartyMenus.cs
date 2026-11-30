using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Events;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using Button = InkboundAccess.UI.Widgets.Button;

namespace InkboundAccess.Screens
{
    /// <summary>Native member actions and the invitation/matchmaking destination.</summary>
    [HarmonyPatch]
    internal static partial class PartyMenus
    {
        private static PlayerInteractScreenVisual _actions;
        private static PartyInviteScreenVisual _invite;
        private static ListWidget _actionsRoot;
        private static Button _inviteKick;
        private static bool _actionsPending;
        private static string _partyTarget;

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception error) { Plugin.Log.LogError($"[PartyMenus] {error}"); }
        }

        private static bool Ready(BaseScreenVisual visual, Widget root) => visual != null && visual.IsVisible()
            && visual.IsInteractable() && root != null && UIManager.Instance?.ActiveRoot == root;

        private static Panel Root(string id, Func<string> title, BaseScreenVisual visual) => new Panel(id)
        {
            Layer = 60, TrapInput = true, Label = new Dynamic<string>(title),
            Hidden = new Dynamic<bool>(() => visual == null || !visual.IsVisible()),
        };

        private static Button ActionButton(ListWidget list, string key, GameUIButton native, Action action)
        {
            return list.Add(new Button(list.Id + ":" + key, () => Guard(action))
            {
                Label = new Dynamic<string>(() => GameText.Label(native)),
            }.Mirror(native));
        }

        [HarmonyPostfix, HarmonyPatch(typeof(PlayerInteractScreenVisual), nameof(PlayerInteractScreenVisual.Set))]
        private static void SetActions(PlayerInteractScreenVisual __instance, bool inParty, string setPlayerId) => Guard(() =>
        {
            if (_actions == __instance && _actionsRoot != null && !_actionsRoot.Destroyed)
            {
                _actionsPending = false;
                _partyTarget = inParty ? setPlayerId : null;
                _actionsRoot.Refresh();
                return;
            }
            _actionsRoot?.RemoveFromParent(destroy: true);
            _actions = __instance;
            _actionsPending = false;
            _partyTarget = inParty ? setPlayerId : null;
            var visual = __instance;
            _actionsRoot = new ListWidget("party:actions")
            {
                Layer = 60, TrapInput = true,
                Label = new Dynamic<string>(() => GameText.Of(visual.playerNameLabel)),
                Hidden = new Dynamic<bool>(() => visual == null || !visual.IsVisible()),
            };
            var list = _actionsRoot;
            foreach (var native in new GameUIButton[] { visual.inviteButton, visual.blockButton, visual.reportButton })
            {
                var row = ActionButton(list, native == visual.inviteButton ? "invite-kick" : native == visual.blockButton ? "block" : "report", native, () =>
                {
                    if (Ready(visual, _actionsRoot) && !_actionsPending && TargetPresent()
                        && (native != visual.inviteButton || CanInviteOrKick())) _actionsPending = GameButtons.Click(native);
                });
                if (native == visual.inviteButton) _inviteKick = row;
                row.Enabled = new Dynamic<bool>(() => visual.IsInteractable() && native != null && native.CanBeActivated() && TargetPresent()
                    && (native != visual.inviteButton || CanInviteOrKick()));
            }
            SettingsControls.BindClose(_actionsRoot, () => Guard(() =>
            {
                if (Ready(visual, _actionsRoot) && !_actionsPending) _actionsPending = GameButtons.Click(visual.xButton);
            }));
            ScreenLifecycle.Track(visual, _actionsRoot, () => { if (!visual.IsVisible()) _actionsPending = false; });
            UIManager.Instance.Add(_actionsRoot);
        });

        private static bool TargetPresent() => _partyTarget == null || (WorldModel.Available
            && WorldModel.Application.GetPartyRo().Members.Any(member => member.playerId == _partyTarget));

        private static bool IsMember(string playerId) =>
            WorldModel.Application.GetPartyRo().Members.Any(member => member.playerId == playerId);

        // The native handler picks Invite or Kick from current membership, whatever the button says.
        // Accept a press only while the action shown is still the one it would run.
        private static bool CanInviteOrKick() => WorldModel.Application != null && _actions != null
            && IsMember(_actions.playerId) == (_partyTarget != null) && TargetPresent()
            && InviteOrKickAllowed(_partyTarget != null);

        /// <summary>The native Set rule: the leader can kick a member; anyone else can be invited in the Atheneum.</summary>
        private static bool InviteOrKickAllowed(bool member)
        {
            var app = WorldModel.Application;
            return member
                ? app.GetPartyRo().IsPartyLeader(app.PlayerAccount.PlayerId, app.PlayerAccount.CurrentCharacterId)
                : WorldGenerationHelper.IsCurrentWorldHub(app.WorldClient.GetWorldStateRo().GetWorldGenerationDBRo());
        }

        // Native Set runs only on opening, so membership and leadership changes update its button here.
        private static void RefreshInviteOrKick() => Guard(() =>
        {
            if (WorldModel.Application == null || _actions == null || !_actions.IsVisible()
                || _inviteKick == null || _inviteKick.Destroyed) return;
            bool member = IsMember(_actions.playerId);
            // Tick closes the menu when a party member leaves.
            if (_partyTarget != null && !member) { Tick(); return; }
            _partyTarget = member ? _actions.playerId : null;
            var native = _actions.inviteButton;
            string previous = GameText.Label(native);
            bool allowed = InviteOrKickAllowed(member);
            native.Button.interactable = allowed;
            native.SetState(allowed ? GameUIButton.StateType.Enabled : GameUIButton.StateType.Disabled);
            var label = member ? _actions.kickLocString : _actions.inviteLocString;
            if (native.TryGetLabel(out _, out var text) && text.StringReference != label) text.StringReference = label;
            _inviteKick.Refresh();
            // The focused action now does something else.
            if (_inviteKick.HasFocus && UIManager.Instance?.ActiveRoot == _actionsRoot && GameText.Label(native) != previous)
                _inviteKick.Announce();
        });

        [HarmonyPostfix, HarmonyPatch(typeof(PartySystem), "SetParty")]
        private static void PartyChanged() => ScreenLifecycle.Schedule(RefreshInviteOrKick);

        internal static void Tick() => Guard(() =>
        {
            if (_actions == null || !_actions.IsVisible()) _actionsPending = false;
            else if (_partyTarget != null && !TargetPresent() && !_actionsPending)
                _actionsPending = GameButtons.Click(_actions.xButton);
            UIManager.Instance?.Batch(() =>
            {
                SyncInvite();
            });
        });

        internal static void Shutdown()
        {
            _actionsRoot?.RemoveFromParent(destroy: true); _inviteRoot?.RemoveFromParent(destroy: true);
            _actionsRoot = null; _inviteKick = null; _actions = null; ClearInvite(); _partyTarget = null;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        {
            if (ReferenceEquals(__instance, _actions)) { _actionsRoot?.RemoveFromParent(destroy: true); _actionsRoot = null; _inviteKick = null; _actions = null; }
            if (ReferenceEquals(__instance, _invite)) { _inviteRoot?.RemoveFromParent(destroy: true); ClearInvite(); }
        });
    }
}
