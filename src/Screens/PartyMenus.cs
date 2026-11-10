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
        private static bool _actionsPending;
        private static string _partyTarget;
        private static readonly Dictionary<Widget, (bool Hidden, bool Enabled)> States = new Dictionary<Widget, (bool, bool)>();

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
            Enabled = new Dynamic<bool>(() => visual != null && visual.IsInteractable()),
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
                var manager = UIManager.Instance;
                var focus = manager.CaptureFocus(_actionsRoot);
                manager.Batch(() =>
                {
                    foreach (var widget in _actionsRoot.Walk()) widget.Refresh();
                    if (focus != null) manager.RestoreFocus(_actionsRoot, focus, announce: false);
                });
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
                Enabled = new Dynamic<bool>(() => visual != null && visual.IsInteractable()),
            };
            var list = _actionsRoot;
            foreach (var native in new GameUIButton[] { visual.inviteButton, visual.blockButton, visual.reportButton })
            {
                var row = ActionButton(list, native == visual.inviteButton ? "invite-kick" : native == visual.blockButton ? "block" : "report", native, () =>
                {
                    if (Ready(visual, _actionsRoot) && !_actionsPending && TargetPresent()
                        && (native != visual.inviteButton || CanKick())) _actionsPending = GameButtons.Click(native);
                });
                row.Enabled = new Dynamic<bool>(() => native != null && native.CanBeActivated() && TargetPresent()
                    && (native != visual.inviteButton || CanKick()));
            }
            var close = ActionButton(list, "close", visual.xButton, () =>
            {
                if (Ready(visual, _actionsRoot) && !_actionsPending) _actionsPending = GameButtons.Click(visual.xButton);
            });
            close.Label = new Dynamic<string>(() => GameText.DialogOption("Close"));
            SettingsControls.BindClose(_actionsRoot, close);
            UIManager.Instance.Add(_actionsRoot);
        });

        private static bool TargetPresent() => _partyTarget == null || (WorldModel.Available
            && WorldModel.Application.GetPartyRo().Members.Any(member => member.playerId == _partyTarget));

        private static bool CanKick()
        {
            if (_partyTarget == null) return true;
            if (!TargetPresent()) return false;
            var app = WorldModel.Application;
            return app.GetPartyRo().IsPartyLeader(app.PlayerAccount.PlayerId, app.PlayerAccount.CurrentCharacterId);
        }

        internal static void Tick() => Guard(() =>
        {
            if (_actions == null || !_actions.IsVisible()) _actionsPending = false;
            else if (_partyTarget != null && !TargetPresent() && !_actionsPending)
                _actionsPending = GameButtons.Click(_actions.xButton);
            UIManager.Instance?.Batch(() =>
            {
                SyncInvite();
                foreach (var root in new Widget[] { _actionsRoot, _inviteRoot })
                {
                    if (root == null || root.Destroyed) continue;
                    foreach (var widget in root.Walk())
                    {
                        var state = (widget.IsHidden(), widget.IsEnabled());
                        if (States.TryGetValue(widget, out var previous) && previous == state) continue;
                        States[widget] = state;
                        widget.Refresh();
                    }
                }
                foreach (var widget in States.Keys.Where(w => w.Destroyed).ToArray()) States.Remove(widget);
            });
        });

        internal static void Shutdown()
        {
            _actionsRoot?.RemoveFromParent(destroy: true); _inviteRoot?.RemoveFromParent(destroy: true);
            _actionsRoot = null; _actions = null; ClearInvite(); _partyTarget = null; States.Clear();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        {
            if (ReferenceEquals(__instance, _actions)) { _actionsRoot?.RemoveFromParent(destroy: true); _actionsRoot = null; _actions = null; }
            if (ReferenceEquals(__instance, _invite)) { _inviteRoot?.RemoveFromParent(destroy: true); ClearInvite(); }
        });
    }
}
