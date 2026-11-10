using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Exploration;
using InkboundAccess.Buffers;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using Button = InkboundAccess.UI.Widgets.Button;

namespace InkboundAccess.Screens
{
    [HarmonyPatch]
    internal static class DailyChallengeDetailsScreen
    {
        private static DailyChallengeDetailsScreenVisual _visual;
        private static Panel _root;
        private static Dropdown _players;
        private static ListWidget _details;
        private static int _playerCount;
        private static bool _pending, _dirty, _closing;
        private static readonly List<(string Id, string Text)> Rows = new List<(string, string)>();
        private static readonly Dictionary<string, ShinyShoe.Ares.SharedSOs.TrinketData> Trinkets = new Dictionary<string, ShinyShoe.Ares.SharedSOs.TrinketData>();
        private static EntityHandle _owner;
        private static readonly Dictionary<Widget, (string, string, bool, bool)> States =
            new Dictionary<Widget, (string, string, bool, bool)>();

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[DailyChallengeDetailsScreen] {e}"); }
        }

        private static bool Ready => _visual != null && !_closing && SettingsControls.Usable(_visual);
        private static bool CanSelect => Ready && !_pending && _visual.playerCountDropdown.CanBeActivated();

        private static void SelectPlayers(int count) => Guard(() =>
        {
            if (!CanSelect || count < 1 || count > 4 || count == _playerCount
                || _visual.OnPlayerCountChanged == null) return;
            BeginLoading();
            // Keep the native Update observer in sync so it does not submit this choice twice.
            _visual.currentPlayerCountOption = count - 1;
            _visual.playerCountDropdown.SetCurrentOption(count - 1);
            _visual.OnPlayerCountChanged.Invoke(count - 1);
        });

        private static void BeginLoading()
        {
            _pending = true;
            UIManager.Instance.Batch(() =>
            {
                foreach (var row in _details.GetChildren()) States.Remove(row);
                _details.ReplaceChildren(new[] { new StaticText(_details.Id + ":loading")
                { Label = new Dynamic<string>(() => Loc.T("logbook.loading")) } });
            });
        }

        private static void Close() => Guard(() =>
        {
            if (Ready && GameButtons.Click(_visual.xButton))
            { _closing = true; _pending = false; _root.Refresh(); }
        });

        private static void Leaderboard() => Guard(() =>
        {
            if (!Ready || _pending || !GameButtons.Click(_visual.leaderboardButton)) return;
            _closing = true; _root.Refresh();
        });

        private static void Build(DailyChallengeDetailsScreenVisual visual)
        {
            if (UIManager.Instance == null || _root != null) return;
            _visual = visual;
            _root = new Panel("daily-challenge")
            {
                Label = new Dynamic<string>(() => GameText.Of(_visual.titleLabelLocEvent)),
                Layer = 70, TrapInput = true, Hidden = new Dynamic<bool>(() => !Ready),
            };
            var keys = new[] { "UI_Logbook_Leaderboard_SoloParty", "UI_Logbook_Leaderboard_TwoPlayers",
                "UI_Logbook_Leaderboard_ThreePlayers", "UI_Logbook_Leaderboard_FourPlayers" };
            _players = _root.Add(new Dropdown("daily-challenge:players", keys.Select((key, index) =>
                new DropdownOption { Id = (index + 1).ToString(), Value = index + 1,
                    Label = new Dynamic<string>(() => GameText.Key(key)),
                    Enabled = new Dynamic<bool>(() => CanSelect) }))
            {
                Label = new Dynamic<string>(() => Loc.T("daily_challenge.players")),
                Enabled = new Dynamic<bool>(() => CanSelect),
                ValueSetter = value => SelectPlayers((int)value),
            });
            _players.SetValue(_playerCount, silent: true);
            _details = _root.Add(new ListWidget("daily-challenge:details")
            { Label = new Dynamic<string>(() => Loc.T("run_config.details")) });
            _root.Add(new Button("daily-challenge:leaderboard", Leaderboard)
            {
                Label = new Dynamic<string>(() => GameText.Label(_visual.leaderboardButton)),
                Hidden = new Dynamic<bool>(() => !_visual.leaderboardButton.gameObject.activeInHierarchy),
                Enabled = new Dynamic<bool>(() => Ready && !_pending && _visual.leaderboardButton.CanBeActivated()),
            });
            _root.Add(new Button("daily-challenge:close", Close)
            { Label = new Dynamic<string>(() => GameText.DialogOption("Close")) }.Mirror(visual.xButton));
            _root.Bind(new InkboundAccess.Input.InputBinding
            {
                Id = "Cancel", Key = UnityEngine.InputSystem.Key.Escape,
                Phase = InkboundAccess.Input.InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
                Action = e => { e.Prevent(); Close(); },
            });
            SyncDetails();
            UIManager.Instance.Add(_root, focusTarget: _players);
        }

        private static void SyncDetails()
        {
            var wanted = Rows.Select(row => _details.Id + ":" + row.Id).ToArray();
            bool changed = !_details.Children.Select(row => row.Id).SequenceEqual(wanted);
            var focus = changed ? UIManager.Instance.CaptureFocus(_details) : null;
            for (int i = 0; i < Rows.Count; i++)
            {
                var row = _details.Children.FirstOrDefault(widget => widget.Id == wanted[i]);
                if (row == null) row = _details.Add(new StaticText(wanted[i]));
                row.Label = Rows[i].Text;
                string key = Rows[i].Id;
                if (Trinkets.ContainsKey(key)) ItemBufferSources.Trinket(row, () => Trinkets.TryGetValue(key, out var trinket) ? trinket : null, () => _owner);
                if (row.IndexInParent != i) _details.ReorderChild(row, i);
            }
            foreach (var row in _details.GetChildren())
                if (!wanted.Any(id => id == row.Id)) { States.Remove(row); _details.Remove(row, destroy: true); }
            if (focus != null) UIManager.Instance.RestoreFocus(_details, focus, announce: false);
            _dirty = false;
        }

        internal static void Tick()
        {
            if (_root == null) return;
            if (_visual == null) { Shutdown(); return; }
            UIManager.Instance.Batch(() =>
            {
                if (_dirty && !_pending) SyncDetails();
                if (!_pending && !_players.IsOpen) _players.SetValue(_playerCount, silent: true);
                foreach (var widget in _root.Walk())
                {
                    var state = (widget.GetLabel(), widget.GetValue(), widget.IsHidden(), widget.IsEnabled());
                    if (States.TryGetValue(widget, out var old) && old == state) continue;
                    States[widget] = state; widget.Refresh();
                }
            });
        }

        internal static void Shutdown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null; _visual = null; _players = null; _details = null;
            _playerCount = 0; _pending = _dirty = _closing = false; Rows.Clear(); States.Clear();
            Trinkets.Clear(); _owner = EntityHandle.InvalidEntity;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(DailyChallengeDetailsScreenVisual), nameof(DailyChallengeDetailsScreenVisual.SetDailyChallenge))]
        private static void DataReady(DailyChallengeDetailsScreenVisual __instance, ActiveDailyChallengeWrapper dailyChallengeWrapper,
            EntityHandle entityHandle, int playerCount) => Guard(() =>
        {
            if (_visual != __instance) Shutdown();
            _visual = __instance;
            if (_closing) return;
            _playerCount = playerCount; _pending = false; Rows.Clear();
            Trinkets.Clear(); _owner = entityHandle;
            var app = WorldModel.Application;
            GameText.Localization = app.GetLocalizationRo();
            void Add(string id, string text) { if (!string.IsNullOrWhiteSpace(text)) Rows.Add((id, text)); }
            Add("description", GameText.Of(__instance.descriptionLabelLocEvent));
            if (__instance.unscoredRt.gameObject.activeSelf) Add("unscored", GameText.Of(__instance.unscoredLabel));
            if (__instance.boostedRt.gameObject.activeSelf) Add("boosted", GameText.Of(__instance.boostedLabel));
            foreach (var aspect in dailyChallengeWrapper.CharacterClasses)
                Add("aspect:" + aspect.Guid, Loc.T("daily_challenge.aspect", new { name = GameText.Key(aspect.NameKey),
                    description = GameText.Format(aspect.DescriptionKey, null) }));
            foreach (var trinket in dailyChallengeWrapper.Trinkets)
            {
                Trinkets["trinket:" + trinket.Guid] = trinket;
                // StaticText folds the shared item tooltip into this label; do not embed a second copy.
                Add("trinket:" + trinket.Guid, Loc.T("daily_challenge.trinket", new { name = GameText.Key(trinket.NameKey), description = "" }));
            }
            for (int i = 0; i < dailyChallengeWrapper.StageBooks.Count; i++)
                Add("book:" + i, Loc.T("daily_challenge.book", new { number = i + 1,
                    name = GameText.Key(dailyChallengeWrapper.StageBooks[i].TargetStage.NameKey) }));
            var villain = dailyChallengeWrapper.VillainData;
            Add("villain", Loc.T("daily_challenge.villain", new { name = GameText.Key(villain.NameKey),
                description = GameText.Format(villain.DescriptionKey, null) }));
            var mutatorContext = new GenericLocalizationContext(entityHandle, DamagePreviewType.StageMutator,
                app.WorldClient.GetWorldStateRo(), app.AssetLibrary);
            foreach (var mutator in dailyChallengeWrapper.StageMutators)
                Add("mutator:" + mutator.Guid, Loc.T("daily_challenge.modifier", new { name = GameText.Key(mutator.NameKey),
                    description = GameText.Format(mutator.HelperData.DescriptionKey, mutatorContext) }));
            _dirty = true;
        });

        // The native refresh is local and synchronous once its deferred callback runs. Missing data
        // produces no SetDailyChallenge call; end the loading state explicitly in that case.
        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.DailyChallengeDetailsScreen), "UpdateVisualsForPlayerCount")]
        private static void RefreshFinished(DailyChallengeDetailsScreenVisual visual, int playerCount) => Guard(() =>
        {
            if (_visual == null) _visual = visual;
            if (_visual != visual || _closing || (!_pending && _playerCount != 0)) return;
            _playerCount = playerCount; _pending = false;
            Rows.Clear(); Rows.Add(("unavailable", Loc.T("daily_challenge.unavailable"))); _dirty = true;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.DailyChallengeDetailsScreen), "OnRegisterVisual")]
        private static void Register(DailyChallengeDetailsScreenVisual visual) => Guard(() => Build(visual));

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        { if (ReferenceEquals(__instance, _visual)) Shutdown(); });
    }
}
