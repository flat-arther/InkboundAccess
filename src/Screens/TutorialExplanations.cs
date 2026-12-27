using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Tutorials;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using Key = UnityEngine.InputSystem.Key;

namespace InkboundAccess.Screens
{
    // Tutorials shown once when they become relevant, independent of the guided lessons.
    internal static class TutorialExplanations
    {
        // Game panels where focus can offer a contextual tutorial.
        private static readonly HashSet<string> PanelRoots = new HashSet<string>
        {
            "upgradedraft", "stats", "logbook", "store", "run-config", "trinkets", "classselect",
            "appearance", "equipmentswap", "endrun"
        };
        private static ConfigEntry<string> _saved;
        private static ConfigEntry<string> _pendingSaved;
        private static HashSet<string> _seen = new HashSet<string>();
        private static readonly List<string> Pending = new List<string>();
        private static Dialog _dialog;
        private static bool _covered;
        private static Widget _owner;
        private static string _key;

        internal static void SetProfile(ConfigFile config, string profile)
        {
            Close(); Pending.Clear();
            _saved = config.Bind("Tutorial progress", "Explanations2." + profile, "", "Acknowledged tutorials outside the guided lessons.");
            _seen = new HashSet<string>(_saved.Value.Split('|').Where(TutorialCatalog.IsPopup));
            SaveSeen();
            _pendingSaved = config.Bind("Tutorial progress", "Pending2." + profile, "", "Tutorials waiting to be shown.");
            foreach (string key in _pendingSaved.Value.Split('|').Where(TutorialCatalog.IsPopup))
                // Older profiles queued Vestiges after picking up an item.
                if (key != "vestiges" && !_seen.Contains(key) && !Pending.Contains(key)) Pending.Add(key);
            SavePending();
        }

        internal static void Queue(string key)
        {
            if (!Needs(key)) return;
            Pending.Add(key);
            SavePending();
        }

        internal static bool Needs(string key) => _saved != null && !_seen.Contains(key) && _key != key && !Pending.Contains(key);
        internal static bool Seen(string key) => _seen.Contains(key);

        internal static void Acknowledge(string key)
        {
            if (_saved == null) return;
            _seen.Add(key);
            SaveSeen();
            if (Pending.Remove(key)) SavePending();
        }

        private static void SaveSeen()
        {
            string value = string.Join("|", _seen.OrderBy(k => k, StringComparer.Ordinal));
            if (_saved.Value != value) _saved.Value = value;
        }

        private static void SavePending()
        {
            string value = string.Join("|", Pending);
            if (_pendingSaved.Value != value) _pendingSaved.Value = value;
        }

        internal static bool Tick(bool concepts = true)
        {
            var manager = UIManager.Instance;
            if (_dialog != null)
            {
                if (_owner?.Manager != manager || _owner.IsHidden()) Close();
                else if (manager.ActiveRoot != _dialog) _covered = true;
                else if (_covered)
                {
                    TutorialDialogContent.Refresh(_dialog, TutorialText.Rows(_key));
                    _covered = false;
                }
                return _dialog != null;
            }
            if (_saved == null || WorldModel.Application == null || !WorldModel.Application.Input.AppHasFocus
                || WorldModel.Application.Input.IsInSkippableCutscene) return false;
            var root = manager?.ActiveRoot;
            if (root == null || !root.IsEnabled() || root.IsHidden()) return false;
            if (!WorldModel.Available && !SupportsNonWorldScreen(WorldModel.Application.GetGameFsmRo().GetGameState(), root.Id)) return false;
            string tip = FocusTip(root, manager.FocusedWidget, concepts);
            if (tip != null) Show(tip, root);
            else if (root == GameViewScreen.Root && GameViewScreen.View.HasFocus
                && !WorldModel.Application.RunSim.IsMovementInputLocked
                && ConceptReady()
                && !WorldModel.Application.Screens.IsAnyScreenBlockingInput(WorldModel.Application.Screens))
            {
                string next = TutorialCatalog.Next(Pending, concepts)
                    ?? (concepts && Needs("pings") && HasTeammate() ? "pings" : null);
                if (next != null) Show(next, root);
            }
            return _dialog != null;
        }

        internal static bool SupportsNonWorldScreen(GameState state, string root) =>
            state == GameState.EndRun && (root == "endrun" || root == "logbook");

        private static string FocusTip(Widget root, Widget focus, bool concepts)
        {
            bool hud = root == GameViewScreen.Root;
            if (focus == null || (!hud && !PanelRoots.Contains(root.Id))) return null;
            string screenTip = root.Id == "appearance" && Needs("appearance") ? "appearance"
                : root.Id == "upgradedraft" && Needs("vestiges") && root.GetChildById("upgradedraft:choices") is Tree
                    ? "vestiges" : null;
            // A dialog would cancel typing and close an open list.
            for (var widget = focus; widget != null; widget = widget.Parent)
            {
                if ((widget is EditBox box && box.IsEditing) || (widget is Dropdown list && list.IsOpen)) return null;
                if (root.Id != "logbook" || !(widget is TabControl tabs)) continue;
                string tip = tabs.ActivePage?.Id == "logbook:Quests" ? "trackingquests"
                    : tabs.ActivePage?.Id == "logbook:Season" ? "progression"
                    : tabs.ActivePage?.Id == "logbook:VictoryBoard" ? "victoryboard" : null;
                if (tip != null && Needs(tip) && tabs.GetTab(tabs.ActiveIndex).IsEnabled()) screenTip = tip;
            }
            // Screen tutorials also apply during prologue customization and the post-run Logbook.
            if (screenTip != null) return screenTip;
            if (!concepts) return null;
            // The focused control must be one these input bindings work on.
            if (hud && Needs("managingitems") && Works(focus, "Drop")) return "managingitems";
            if (root.Id == "trinkets" && Needs("managingtrinkets") && Works(focus, "Favorite")) return "managingtrinkets";
            if (Needs("pings") && !(focus is GameView) && HasTeammate() && ChatScreen.CanPingItem(focus)) return "pings";
            return null;
        }

        private static bool Works(Widget focus, string id)
        {
            var binding = focus.GetBinding(id);
            return binding != null && focus.IsEnabled()
                && (binding.When == null || binding.When(new Input.InputEvent { Target = focus, CurrentTarget = focus }))
                && (binding.Available == null || binding.Available());
        }

        private static bool HasTeammate() => WorldModel.Available && WorldModel.Application.GetPartyRo().Members.Length > 1;

        private static bool ConceptReady()
        {
            var app = WorldModel.Application;
            var world = app.WorldClient.GetWorldStateRo();
            var player = app.GetNetworkRo().LocalEntityHandleInWorld;
            var units = world.GetUnitCombatDBRo();
            if (!units.GetHasEntity(player) || units.GetIsDead(player) || !app.Movement.IsMovementAllowed
                || app.GamepadUIContextSystem.Mode.BlocksWorldInputs()) return false;
            var phase = WorldEngineHelper.GetTurnPhase(world, player);
            return phase?.IsCombatActive() != true || (phase == TurnPhase.PlayerTurn && !units.GetHasEndedTurnState(player));
        }

        private static void Show(string key, Widget owner)
        {
            var manager = UIManager.Instance;
            // Refresh finds rows by the dialog's ID.
            var rows = TutorialDialogContent.Create("explanation:" + key, TutorialText.Rows(key));
            if (rows.Length == 0) return; // Native text is not loaded yet.
            _key = key; _owner = owner;
            _covered = false;
            // Each tutorial is its own control, so one opening straight after another speaks its title.
            _dialog = Dialog.Make("explanation:" + key, new Dynamic<string>(() => TutorialText.Title(key)), rows,
                new[] { new Button("explanation:continue", () =>
                {
                    if (manager.ActiveRoot != _dialog || _owner?.Manager != manager) return;
                    var screen = _owner;
                    string finished = _key;
                    Acknowledge(finished);
                    // Hazard audio follows area attacks without returning to gameplay in between.
                    manager.Batch(() =>
                    {
                        Close();
                        if (finished == "areaattacks" && Pending.Contains("hazardaudio")) Show("hazardaudio", screen);
                    });
                }) { Label = new Dynamic<string>(() => Loc.T("tutorial.continue")) } });
            _dialog.SetActionShortcuts(Key.C);
            _dialog.Layer = Math.Max(80, owner.GetLayer() + 1);
            _dialog.BlockCancel();
            manager.Add(_dialog, focusTarget: rows[0]);
        }

        internal static void Close()
        {
            if (_dialog == null) return;
            var dialog = _dialog; _dialog = null;
            _covered = false;
            dialog.RemoveFromParent(destroy: true);
            _key = null; _owner = null;
        }
    }
}
