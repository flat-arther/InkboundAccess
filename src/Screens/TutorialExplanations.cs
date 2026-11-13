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

namespace InkboundAccess.Screens
{
    // First-encounter explanations have acknowledgement only, independent of guided lessons.
    internal static class TutorialExplanations
    {
        private static ConfigEntry<string> _saved;
        private static ConfigEntry<string> _pendingSaved;
        private static HashSet<string> _seen = new HashSet<string>();
        private static readonly Queue<string> Pending = new Queue<string>();
        private static Dialog _dialog;
        private static bool _covered;
        private static Widget _owner;
        private static Widget _context;
        private static UIManager.FocusCapture _focus;
        private static string _key, _body;

        internal static void SetProfile(ConfigFile config, string profile)
        {
            Close(); Pending.Clear();
            _saved = config.Bind("Tutorial progress", "Explanations2." + profile, "", "Acknowledged first-screen and concept explanations.");
            _seen = new HashSet<string>(_saved.Value.Split('|').Where(key => key.Length > 0));
            foreach (string screen in FirstUseTutorials.Screens)
            {
                var plan = FirstUseTutorials.Get(screen);
                if (_seen.Contains(plan.Layout) && plan.Concept != null) _seen.Add(plan.Concept);
            }
            _pendingSaved = config.Bind("Tutorial progress", "Pending2." + profile, "", "Unacknowledged concept explanations.");
            if (_seen.Contains("fish")) _seen.Add("consumables");
            foreach (string stored in _pendingSaved.Value.Split('|').Where(key => key.Length > 0))
            {
                string key = stored == "blight" ? "groundeffects" : stored == "stats" ? "playerstats" : stored;
                // Screen concepts are now introduced in their combined screen tutorial.
                if (key != "vestiges" && FirstUseTutorials.ScreenConcept(key)) continue;
                if (!_seen.Contains(key) && !Pending.Contains(key)) Pending.Enqueue(key);
            }
            SavePending();
        }

        internal static void Queue(string key)
        {
            if (Needs(key))
            { Pending.Enqueue(key); SavePending(); }
        }
        internal static bool Needs(string key) => _saved != null && !_seen.Contains(key) && _key != key && !Pending.Contains(key);
        internal static bool IsPending(string key) => _key == key || Pending.Contains(key);
        private static void SavePending() { if (_pendingSaved != null) _pendingSaved.Value = string.Join("|", Pending); }

        internal static void AcknowledgeScreen(string key)
        {
            if (_saved == null) return;
            bool changed = _seen.Add(key);
            string concept = FirstUseTutorials.ConceptFor(key);
            if (concept != null) changed |= _seen.Add(concept);
            if (changed) _saved.Value = string.Join("|", _seen.OrderBy(k => k));
        }

        internal static bool Tick(bool concepts = true, string allowedConcept = null)
        {
            var manager = UIManager.Instance;
            if (_dialog != null)
            {
                if (_owner?.Manager != manager || _owner.IsHidden()
                    || (_context != null && (_context.Manager != manager || _context.IsHidden()))
                    || !RoomTutorials.IsReady(_key)) Close();
                else if (manager.ActiveRoot != _dialog) _covered = true;
                else if (_covered)
                {
                    string body = Body(_key);
                    if (body != _body) TutorialDialogContent.Refresh(_dialog, body);
                    _body = body;
                    _covered = false;
                }
                return _dialog != null;
            }
            if (_saved == null || WorldModel.Application == null || !WorldModel.Application.Input.AppHasFocus
                || WorldModel.Application.Input.IsInSkippableCutscene) return false;
            var root = manager?.ActiveRoot;
            if (root == null || !root.IsEnabled() || root.IsHidden() || root.Id == "modtutorial") return false;
            if (!WorldModel.Available && !SupportsNonWorldScreen(WorldModel.Application.GetGameFsmRo().GetGameState(), root.Id)) return false;
            // One screen tutorial introduces its concept, then its structure and controls.
            if (TryScreenTutorial(root)) return true;
            if (root == GameViewScreen.Root && GameViewScreen.View.HasFocus
                && !WorldModel.Application.RunSim.IsMovementInputLocked
                && ConceptReady()
                && !WorldModel.Application.Screens.IsAnyScreenBlockingInput(WorldModel.Application.Screens))
            {
                while (Pending.Count > 0 && _seen.Contains(Pending.Peek())) Pending.Dequeue();
                if (Pending.Contains("cooprevival") && CombatTutorials.IsCooperativeCombat(NavigationCursor.World, NavigationCursor.Player))
                    Show("cooprevival", root);
                else if (allowedConcept != null && !_seen.Contains(allowedConcept) && Pending.Contains(allowedConcept)) Show(allowedConcept, root);
                else if (concepts)
                {
                    string next = RoomTutorials.SelectPending(Pending.Where(key => key != "cooprevival"));
                    if (next != null) Show(next, root);
                }
            }
            return _dialog != null;
        }

        internal static bool SupportsNonWorldScreen(GameState state, string root) => state == GameState.EndRun && root == "endrun";

        private static string ScreenIdentity(Widget root)
        {
            if (root.Id == "equipmentswap") return EquipmentSwapScreen.TutorialKind;
            if (root.Id == "logbook" && _seen.Contains("screen.logbook")) return LogbookPage(root)?.Id;
            if (root.Id == "upgradedraft")
            {
                string kind = UpgradeDraftScreen.TutorialKind;
                return kind == null ? null : "upgradedraft" + (kind.Length == 0 ? "" : "." + kind);
            }
            if (root == GameViewScreen.Root && UIManager.Instance.FocusedWidget?.Id.StartsWith("equipment:", StringComparison.Ordinal) == true)
                return "equipment";
            return root.Id;
        }

        private static Widget LogbookPage(Widget root)
        {
            var page = (root.Find(w => w.Id == "logbook:tabs") as TabControl)?.ActivePage;
            return page != null && page.IsEnabled() && !page.IsHidden() && page.Children.Count > 0 ? page : null;
        }

        private static bool TryScreenTutorial(Widget root)
        {
            string next = FirstUseTutorials.Next(ScreenIdentity(root), key => _seen.Contains(key));
            if (next == null) return false;
            Show(next, root);
            return true;
        }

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

        private static string Binding(string action) => ModSettingsScreen.ChordText(
            Input.ModInput.GetActionBinding(action) ?? Input.ModInput.GetActionBinding(action, 1));

        private static string Body(string key) => Loc.T("tutorial.explanation." + key, new { stats = Binding("OpenPlayerStats"),
                zones = Binding("CursorReadZones"), preview = Binding("BindingReadPreview"),
                incoming = Binding("IncomingSummary"), confirm = Binding("WorldConfirm"),
                binding = Binding("AimAbility1"),
                consumable = Binding("UseConsumable1"), hazards = Binding("ScannerReviewNextCombat"),
                enemies = Binding("ScannerReviewNextEnemies"), health = Binding("ReadHealth"),
                details = Binding("IncomingDetails"),
                reset = Binding("CursorReset"), subsetNext = Binding("ScannerNextSubcategory"),
                subsetPrevious = Binding("ScannerPreviousSubcategory"),
                hazardAudio = key == "attackareas" ? HazardAudioSystem.TutorialDescription() : "",
                hazardToggle = Binding("HazardAudioToggle"), listener = Binding("ListenerToggle"),
                cursor = Binding("CursorReadPosition"), items = Binding("ScannerReviewNextItems"),
                currencies = Binding("ReadCurrencies"), end = Binding("WorldEndTurn"),
                hub = GameText.Key("Stage_stageName-hT44YBMe-1702929278d56e64fbc6f912bb51baea"),
                travel = Binding("ScannerReviewNextTravel"), chat = Binding("OpenChat"),
                carver = GameText.Key("InteractableData_interactableName-ghabyFx9-31d890ace47188f4381703af8e517b4b") });

        private static void Show(string key, Widget owner)
        {
            _key = key; _owner = owner;
            _context = key.StartsWith("screen.logbook.", StringComparison.Ordinal) ? LogbookPage(owner) : owner;
            var title = key == "screen.equipment" ? owner.Find(w => w.Id == "equipment") : _context;
            var manager = UIManager.Instance;
            _focus = manager.CaptureFocus(owner);
            _body = Body(key);
            _covered = false;
            var rows = TutorialDialogContent.Create("explanation", _body);
            _dialog = Dialog.Make("explanation", new Dynamic<string>(() => key.StartsWith("screen.", StringComparison.Ordinal)
                ? title?.Label.Get()
                : key == "atheneum" ? GameText.Key("Stage_stageName-hT44YBMe-1702929278d56e64fbc6f912bb51baea")
                : Loc.T("tutorial.concept_heading." + key)), rows,
                new[] { new Button("explanation:continue", () =>
                {
                    if (manager.ActiveRoot != _dialog || _owner?.Manager != manager) return;
                    AcknowledgeScreen(_key);
                    // Fish teaching includes the general consumable controls and commitment.
                    if (_key == "fish") AcknowledgeScreen("consumables");
                    var remaining = Pending.Where(k => !_seen.Contains(k)).ToArray();
                    Pending.Clear();
                    foreach (string pending in remaining) Pending.Enqueue(pending);
                    SavePending();
                    var screen = _owner;
                    bool logbookIntro = _key == "screen.logbook";
                    Close();
                    if (logbookIntro && screen?.Manager == manager && manager.ActiveRoot == screen
                        && screen.IsEnabled() && !screen.IsHidden()) TryScreenTutorial(screen);
                }) { Label = new Dynamic<string>(() => Loc.T("tutorial.continue")) } });
            _dialog.Layer = Math.Max(80, owner.GetLayer() + 1);
            _dialog.OnCancel.Subscribe(e => { if (e.When == EventWhen.Before) e.Prevent(); });
            manager.Add(_dialog, focusTarget: rows[0]);
        }

        internal static void Close()
        {
            if (_dialog == null) return;
            var dialog = _dialog; _dialog = null;
            _covered = false;
            var manager = UIManager.Instance;
            bool restore = manager?.ActiveRoot == dialog;
            dialog.RemoveFromParent(destroy: true);
            if (restore && _owner?.Manager == manager && manager.ActiveRoot == _owner
                && (_context == null || (_context.Manager == manager && !_context.IsHidden())))
                manager.RestoreFocus(_owner, _focus, announce: false);
            _key = _body = null; _owner = _context = null; _focus = null;
        }
    }
}
