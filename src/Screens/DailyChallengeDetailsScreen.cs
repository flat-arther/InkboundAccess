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
        private static Tree _details;
        private static int _playerCount;
        private static bool _pending, _dirty, _closing, _overt;
        private sealed class Detail
        {
            internal string Id, Text, Description;
            internal readonly List<Detail> Children = new List<Detail>();
            internal ShinyShoe.Ares.SharedSOs.TrinketData Trinket;
            internal ShinyShoe.Ares.SharedSOs.AbilityData Binding;
            internal Detail(string id, string text, string description = "")
            { Id = id; Text = text; Description = description; }
        }
        private static readonly List<Detail> Rows = new List<Detail>();
        private static EntityHandle _owner;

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
            _pending = _overt = true;
            // Keep the mounted rows and their expansion paths while the native request finishes.
            _details.Refresh();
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
            _details = _root.Add(new Tree("daily-challenge:details")
            { Label = new Dynamic<string>(() => Loc.T("run_config.details")) });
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
            _root.Add(new Button("daily-challenge:leaderboard", Leaderboard)
            {
                Label = new Dynamic<string>(() => GameText.Label(_visual.leaderboardButton)),
                Hidden = new Dynamic<bool>(() => !_visual.leaderboardButton.gameObject.activeInHierarchy),
                Enabled = new Dynamic<bool>(() => Ready && !_pending && _visual.leaderboardButton.CanBeActivated()),
            });
            _root.Bind(new InkboundAccess.Input.InputBinding
            {
                Id = "Cancel", Key = UnityEngine.InputSystem.Key.Escape,
                Phase = InkboundAccess.Input.InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
                Action = e => { e.Prevent(); Close(); },
            });
            SyncDetails();
            ScreenLifecycle.Track(visual, _root);
            UIManager.Instance.Add(_root, focusTarget: _details);
        }

        private static void SyncDetails()
        {
            var manager = UIManager.Instance;
            var focus = manager.CaptureFocus(_details);
            var loading = _details.Children.FirstOrDefault(row => row.Id == _details.Id + ":loading");
            if (loading == null) loading = _details.Add(new TreeItem(_details.Id + ":loading")
            {
                Label = new Dynamic<string>(() => Loc.T("logbook.loading")),
                Hidden = new Dynamic<bool>(() => !_pending),
            });
            SyncRows(_details, Rows);
            if (loading.IndexInParent != 0) _details.ReorderChild(loading, 0);
            manager.RestoreFocus(_details, focus, announce: _overt);
            _dirty = _overt = false;
        }

        private static void SyncRows(Container parent, IReadOnlyList<Detail> data)
        {
            var wanted = new HashSet<string>();
            for (int i = 0; i < data.Count; i++)
            {
                var detail = data[i];
                string id = parent.Id + ":" + detail.Id;
                wanted.Add(id);
                var row = parent.Children.FirstOrDefault(widget => widget.Id == id) as TreeItem;
                if (row == null) row = parent.Add(new TreeItem(id));
                row.Label = detail.Text;
                row.Description = detail.Description;
                row.Hidden = new Dynamic<bool>(() => _pending);
                if (detail.Trinket != null)
                    ItemBufferSources.Trinket(row, () => detail.Trinket, () => _owner);
                if (detail.Binding != null)
                {
                    BindingArtwork.Bind(row, () => detail.Binding, owner: () => _owner);
                    row.UnbindGameAction("PingEquipment");
                }
                SyncRows(row, detail.Children);
                int position = i + (parent == _details ? 1 : 0);
                if (row.IndexInParent != position) parent.ReorderChild(row, position);
            }
            foreach (var row in parent.GetChildren())
                if (!wanted.Contains(row.Id) && row.Id != _details.Id + ":loading")
                    parent.Remove(row, destroy: true);
        }

        internal static void Tick()
        {
            if (_root == null) return;
            if (_visual == null) { Shutdown(); return; }
            UIManager.Instance.Batch(() =>
            {
                if (_dirty && !_pending) SyncDetails();
                if (!_pending && !_players.IsOpen) _players.SetValue(_playerCount, silent: true);
            });
        }

        internal static void Shutdown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null; _visual = null; _players = null; _details = null;
            _playerCount = 0; _pending = _dirty = _closing = _overt = false; Rows.Clear();
            _owner = EntityHandle.InvalidEntity;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(DailyChallengeDetailsScreenVisual), nameof(DailyChallengeDetailsScreenVisual.SetDailyChallenge))]
        private static void DataReady(DailyChallengeDetailsScreenVisual __instance, ActiveDailyChallengeWrapper dailyChallengeWrapper,
            EntityHandle entityHandle, int playerCount) => Guard(() =>
        {
            if (_visual != __instance) Shutdown();
            _visual = __instance;
            if (_closing) return;
            _playerCount = playerCount; _pending = false; Rows.Clear();
            _owner = entityHandle;
            var app = WorldModel.Application;
            GameText.Localization = app.GetLocalizationRo();
            void Add(string id, string text) { if (!string.IsNullOrWhiteSpace(text)) Rows.Add(new Detail(id, text)); }
            Add("description", Message.Join("\n",
                Message.Raw(GameText.Of(__instance.descriptionLabelLocEvent)),
                Message.Raw(__instance.unscoredRt.gameObject.activeSelf ? GameText.Of(__instance.unscoredLabel) : ""),
                Message.Raw(__instance.boostedRt.gameObject.activeSelf ? GameText.Of(__instance.boostedLabel) : "")).Resolve());
            var world = app.WorldClient.GetWorldStateRo();
            var active = world.GetWorldGenerationDBRo().GetActiveDailyChallenge(playerCount);
            var loadouts = new Detail("loadouts", Loc.T("daily_challenge.loadouts"));
            // Resolve authored slots independently: wrappers filter missing data, which can shift pairs.
            if (active != null)
            {
                var aspects = active.GetCharacterClassGuids();
                var trinkets = active.GetTrinketGuids();
                for (int i = 0; i < aspects.Count; i++)
                {
                    if (!app.AssetLibrary.TryGetData<ShinyShoe.Ares.SharedSOs.CharacterClassData>(aspects[i], out var aspect)) continue;
                    ShinyShoe.Ares.SharedSOs.TrinketData trinket = null;
                    if (i < trinkets.Count && !string.IsNullOrEmpty(trinkets[i]))
                        app.AssetLibrary.TryGetData(trinkets[i], out trinket);
                    if (trinket != null && trinket.IsWorkInProgress) trinket = null;
                    string name = GameText.Key(aspect.NameKey);
                    var item = new Detail("slot:" + i + ":" + aspect.Guid,
                        trinket == null ? Loc.T("daily_challenge.aspect", new { name, description = "" })
                            : Loc.T("daily_challenge.loadout", new { aspect = name, trinket = GameText.Key(trinket.NameKey) }),
                        GameText.Format(aspect.DescriptionKey, null));
                    string passive = AspectPresentation.Passive(aspect, entityHandle, world, app.AssetLibrary, out var passiveName);
                    if (!string.IsNullOrEmpty(passiveName)) item.Children.Add(new Detail("passive", passiveName, passive));
                    for (int j = 0; j < aspect.StarterAbilities.Count; j++)
                    {
                        var ability = aspect.StarterAbilities[j];
                        if (ability == null) continue;
                        item.Children.Add(new Detail("binding:" + j + ":" + ability.Guid, GameText.Key(ability.NameKey),
                            AspectPresentation.Ability(ability, entityHandle, world, app.GetLocalizationRo(), app.AssetLibrary))
                        { Binding = ability });
                    }
                    if (trinket != null) item.Children.Add(new Detail("trinket:" + trinket.Guid,
                        Loc.T("daily_challenge.trinket", new { name = GameText.Key(trinket.NameKey), description = "" }))
                    { Trinket = trinket });
                    loadouts.Children.Add(item);
                }
            }
            Rows.Add(loadouts);
            var modifiers = new Detail("modifiers", Loc.T("daily_challenge.modifiers"),
                Message.Join("\n", dailyChallengeWrapper.StageMutators.Select(m => Message.Raw(GameText.Key(m.NameKey))).ToArray()).Resolve());
            var mutatorContext = new GenericLocalizationContext(entityHandle, DamagePreviewType.StageMutator, world, app.AssetLibrary);
            for (int i = 0; i < dailyChallengeWrapper.StageMutators.Count; i++)
            {
                var mutator = dailyChallengeWrapper.StageMutators[i];
                modifiers.Children.Add(new Detail("modifier:" + i + ":" + mutator.Guid, GameText.Key(mutator.NameKey),
                    GameText.Format(mutator.HelperData.DescriptionKey, mutatorContext)));
            }
            Rows.Add(modifiers);
            var books = new List<Message>();
            for (int i = 0; i < dailyChallengeWrapper.StageBooks.Count; i++)
                books.Add(Message.Raw(Loc.T("daily_challenge.book", new { number = i + 1,
                    name = GameText.Key(dailyChallengeWrapper.StageBooks[i].TargetStage.NameKey) })));
            var villain = dailyChallengeWrapper.VillainData;
            if (villain != null) books.Add(Message.Raw(Loc.T("daily_challenge.villain", new { name = GameText.Key(villain.NameKey),
                description = GameText.Format(villain.DescriptionKey, null) })));
            Rows.Add(new Detail("books", Loc.T("daily_challenge.books"), Message.Join("\n", books.ToArray()).Resolve()));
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
            Rows.Clear(); Rows.Add(new Detail("unavailable", Loc.T("daily_challenge.unavailable"))); _dirty = true;
            ScreenLifecycle.Schedule(Tick);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.DailyChallengeDetailsScreen), "OnRegisterVisual")]
        internal static void Register(DailyChallengeDetailsScreenVisual visual) => Guard(() => Build(visual));

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        { if (ReferenceEquals(__instance, _visual)) Shutdown(); });
    }
}
