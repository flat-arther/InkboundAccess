using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Events;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using UnityEngine.InputSystem;
using Data = ShinyShoe.Ares.SharedSOs;
using GameScreen = ShinyShoe.LogbookScreen;
using NativeTab = ShinyShoe.LogbookScreenVisual.Tab;
using InputBinding = InkboundAccess.Input.InputBinding;
using Button = InkboundAccess.UI.Widgets.Button;

namespace InkboundAccess.Screens
{
    /// <summary>Accessible logbook. Native state owns actions; widget focus owns browsing.</summary>
    [HarmonyPatch]
    internal static partial class LogbookScreen
    {
        private static GameScreen _screen;
        private static LogbookScreenVisual _visual;
        private static MenuBarScreenVisual _menu;
        private static Panel _root;
        private static TabControl _tabs;
        private static readonly Dictionary<NativeTab, TabPage> Pages = new Dictionary<NativeTab, TabPage>();
        private static readonly NativeTab[] TabOrder = { NativeTab.Quests, NativeTab.Season, NativeTab.Collection,
            NativeTab.VictoryBoard, NativeTab.Leaderboard };
        private static readonly HashSet<NativeTab> Dirty = new HashSet<NativeTab>();
        private static readonly List<Action> SyncFilters = new List<Action>();
        private static ReadContext _context;
        private static bool _building, _pending, _presented;
        private static bool _animationWasPlaying;
        private static NativeTab _selectedTab;
        private static int _generation;
        private static int _collectionFilterHash;

        // Never retain the screen's pooled Components.
        private sealed class ReadContext
        {
            internal WorldState.IReadonly World;
            internal ShinyShoe.SharedDataLoader.AssetLibrary Assets;
            internal LocalizationSystem.State.IReadonly Localization;
            internal EntityHandle Player;
        }

        internal static bool BlocksWorldInput => _screen != null && _screen.IsOpen() && _visual != null && _visual.IsVisible();
        private static bool Ready => BlocksWorldInput && _visual.IsInteractable();
        private static readonly Dictionary<string, string> NativeLabels = new Dictionary<string, string>
        {
            ["title"] = "UI_MenuBar_LogbookTitle", ["filters"] = "UI_Logbook_CollectionsFiltersHeader",
            ["aspect"] = "UI_Logbook_CollectionsClassHeader", ["rarity"] = "UI_Logbook_CollectionsRarityHeader",
            ["mastered_only"] = "UI_Logbook_CollectionsOnlyMastered",
            ["friends_only"] = "UI_Logbook_LeaderboardSteamFriendsFilter", ["rank"] = "UI_Logbook_LeaderboardRankHeader",
            ["player_names"] = "UI_Logbook_LeaderboardPlayerNameHeader", ["score"] = "UI_Logbook_LeaderboardScoreHeader",
            ["time"] = "UI_Logbook_LeaderboardTimeHeader", ["error"] = "UI_Logbook_LeaderboardError",
            ["complete"] = "UI_Logbook_MilestonesComplete", ["cosmetic_reward"] = "UI_Logbook_CosmeticRewardLabel",
            ["progression_reward"] = "UI_Logbook_SeasonProgressionRewardLabel",
        };
        private static string T(string key) => key == "close" ? GameText.DialogOption("Close")
            : NativeLabels.TryGetValue(key, out var native) ? GameText.UI(native) : Loc.T("logbook." + key);
        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception error) { Plugin.Log.LogError($"[LogbookScreen] {error}"); }
        }

        internal static void Initialize()
        {
            ModInput.RegisterGameAction(new InputBinding
            {
                Id = "OpenLogbook", Key = Key.F1, Phase = InputPhase.Press, AllowRepeat = false, Description = "logbook.open",
                When = e => _menu != null && _menu.IsVisible() && _menu.canReadInputs && _menu.logbookButton.CanBeActivated(),
                Action = e => { e.Prevent(); Guard(() => GameButtons.Click(_menu.logbookButton)); },
            });
            // Equipment children also bubble to the bottom gameplay panel.
            GameViewScreen.Root.BindGameAction("OpenLogbook");
        }

        private static void Build(GameScreen screen, LogbookScreenVisual visual, GameScreen.Components comps)
        {
            Shutdown();
            if (UIManager.Instance == null) return;
            _screen = screen;
            _visual = visual;
            PrimeLeaderboardFilters();
            _selectedTab = PageTab(visual.currentTab);
            if (screen.openParams?.QuestData != null) _selectedTab = NativeTab.Quests;
            else if (screen.FromEndRunFlow && comps.worldGenerationDbRo.GetIsDailyChallenge() && !visual.isOfflineMode)
                _selectedTab = NativeTab.Leaderboard;
            _animationWasPlaying = visual.animationController.IsAnimationInProgress;
            ScreenOpening.Mark(ScreenName.Logbook, "native data ready");
            GameText.Localization = comps.localizationRo;
            _context = new ReadContext { World = comps.worldStateRo, Assets = comps.assetLibrary,
                Localization = comps.localizationRo, Player = comps.networkRo.LocalEntityHandleInWorld };
            _collectionFilterHash = visual.collectionInnerAreaUI.lastFilterHash;
            _root = new Panel("logbook")
            {
                Layer = 50, Label = new Dynamic<string>(() => T("title")),
                Hidden = new Dynamic<bool>(() => !BlocksWorldInput || (!_presented && !_visual.IsInteractable())),
            };
            _tabs = _root.Add(new TabControl("logbook:tabs") {
                Hidden = new Dynamic<bool>(() => !_presented && !Ready) });
            foreach (NativeTab tab in TabOrder)
            {
                var native = TabButton(tab);
                var page = _tabs.AddPage(new TabPage("logbook:" + tab)
                {
                    Label = new Dynamic<string>(() => TabLabel(tab)),
                    Hidden = new Dynamic<bool>(() => tab == NativeTab.Leaderboard && _visual.isOfflineMode),
                }, new Dynamic<string>(() => Message.Join("\n", new[] { TabLabel(tab), Attention(tab) ? T("attention") : "" }.Select(part => Message.Raw(part)).ToArray()).Resolve()));
                Pages.Add(tab, page);
                var stripTab = _tabs.GetTab(_tabs.PageCount - 1);
                stripTab.Enabled = new Dynamic<bool>(() => Ready && (tab != NativeTab.Leaderboard || native.State != GameUIButton.StateType.Disabled));
                stripTab.SetFocusSound(() => native.PlayHoverAudio());
                MarkDirty(tab);
            }
            MarkDirty(NativeTab.Milestones);
            MarkDirty(NativeTab.Superlatives);
            // Prime the native initial page before mounting or announcing the UI.
            _tabs.OnSelectionChanged.Subscribe(e =>
            {
                if (_building) return;
                Guard(() => SelectTab(TabOrder[e.Index]));
            });
            SettingsControls.BindClose(_root, () => Guard(Close));
            _root.BindGameAction("OpenLogbook", e => { e.Prevent(); Guard(Close); }, "logbook.close");
            SettingsControls.ResetFocus(_root, _tabs);
            if (Ready) Present();
        }

        private static void Present()
        {
            if (_selectedTab == NativeTab.Leaderboard) _visual.InitializeLeaderboardEntries();
            _building = true;
            try { _tabs.SetActivePage(PageIndex(_selectedTab), focus: false); }
            finally { _building = false; }
            BuildPage(_selectedTab);
            _presented = true;
            ScreenLifecycle.Track(_visual, _root);
            string focusKey = _selectedTab == NativeTab.Quests ? QuestFocusKey(Pages[NativeTab.Quests]) : null;
            if (focusKey == null && _screen.openParams?.InitialTab == NativeTab.Milestones)
                focusKey = (Pages[NativeTab.Quests].GetChildById("logbook:milestones:list")
                    ?? Pages[NativeTab.Quests].GetChildById("logbook:milestones:unavailable"))?.EffectiveFocusKey;
            else if (focusKey == null && _screen.openParams?.InitialTab == NativeTab.Superlatives)
                focusKey = "logbook:statistics:tree";
            UIManager.Instance.Add(_root, focusKey: focusKey);
            ScreenOpening.Mark(ScreenName.Logbook, "accessible focus");
        }

        private static ArtemisTextButton TabButton(NativeTab tab)
        {
            switch (tab)
            {
                case NativeTab.Quests: return _visual.questsButton;
                case NativeTab.Season: return _visual.seasonButton;
                case NativeTab.Milestones: return _visual.milestonesButton;
                case NativeTab.Collection: return _visual.collectionButton;
                case NativeTab.VictoryBoard: return _visual.victoryBoardButton;
                case NativeTab.Leaderboard: return _visual.leaderboardButton;
                default: return _visual.superlativesButton;
            }
        }

        private static NativeTab PageTab(NativeTab tab) => tab == NativeTab.Milestones ? NativeTab.Quests
            : tab == NativeTab.Superlatives ? NativeTab.Season : tab;
        private static int PageIndex(NativeTab tab) => Array.IndexOf(TabOrder, PageTab(tab));
        private static string TabLabel(NativeTab tab) => tab == NativeTab.Quests ? T("quests_and_milestones")
            : tab == NativeTab.Collection ? T("glossary") : GameText.Label(TabButton(tab));

        private static bool Attention(NativeTab tab) => _visual != null &&
            (tab == NativeTab.Quests ? _visual.showQuestsGleam : tab == NativeTab.Season ? _visual.showSeasonGleam
                : tab == NativeTab.VictoryBoard && _visual.showVictoryBoardGleam);

        private static void Close()
        {
            if (!BlocksWorldInput || !_visual.IsInteractable() || _pending) return;
            _pending = true;
            _visual.OnXButtonSelected?.Invoke(_visual.xButton.GetButtonSelectedAudioEvent());
        }

        private static void SelectTab(NativeTab tab)
        {
            _selectedTab = tab;
            if (_visual.currentTab != tab) _visual.SetNextTab(tab);
            if (tab == NativeTab.Leaderboard) _visual.InitializeLeaderboardEntries();
            BuildPage(tab);
        }

        private static void PrepareNativePage(NativeTab? contentTab = null)
        {
            var tab = contentTab ?? _selectedTab;
            if (_visual.currentTab != tab) _visual.SetNextTab(tab);
        }

        private static bool NativeButtonReady(GameUIButton button)
        {
            if (button == null) return false;
            if (!_visual.animationController.IsAnimationInProgress || _visual.currentTab == _selectedTab)
                return button.CanBeActivated();
            // The animation may have hidden the entire native page. Retain local button restrictions;
            // explicit interaction prepares that page before calling the ordinary native handler.
            return button.gameObject.activeSelf && button.Button.interactable && button.State == GameUIButton.StateType.Enabled;
        }

        private static void BuildPage(NativeTab nativeTab)
        {
            var tab = PageTab(nativeTab);
            if (_building || !Pages.TryGetValue(tab, out var page)) return;
            var extra = tab == NativeTab.Quests ? NativeTab.Milestones : tab == NativeTab.Season ? NativeTab.Superlatives : NativeTab.NONE;
            bool contentDirty = Dirty.Remove(tab);
            bool extraDirty = extra != NativeTab.NONE && Dirty.Remove(extra);
            if (!contentDirty && !extraDirty) return;
            _building = true;
            try
            {
                switch (tab)
                {
                    case NativeTab.Quests:
                        if (contentDirty) BuildQuests(page);
                        if (extraDirty) BuildMilestones(page);
                        break;
                    case NativeTab.Season:
                        if (contentDirty) BuildSeason(page);
                        if (extraDirty) BuildStatistics(page);
                        break;
                    case NativeTab.Collection: BuildCollection(page); break;
                    case NativeTab.VictoryBoard: BuildVictory(page); break;
                    case NativeTab.Leaderboard: BuildLeaderboard(page); break;
                }
            }
            catch
            {
                if (contentDirty) MarkDirty(tab);
                if (extraDirty) MarkDirty(extra);
                throw;
            }
            finally { _building = false; }
        }

        private static void Replace(Container parent, IEnumerable<Widget> children)
        {
            var expanded = new HashSet<string>(parent.Walk().OfType<TreeItem>().Where(i => i.Expanded).Select(i => i.Id));
            var items = children.ToList();
            foreach (var item in items.SelectMany(i => i.Walk()).OfType<TreeItem>())
                if (expanded.Contains(item.Id)) item.Expand(silent: true, skipAnnouncement: true);
            parent.ReplaceChildren(items);
        }

        // Refresh one part of a shared page without removing its other mounted controls.
        private static void ReplaceSection(Container parent, int index, int count, IEnumerable<Widget> children)
        {
            var old = parent.Children.Skip(index).Take(count).ToArray();
            var oldNodes = old.SelectMany(child => child.Walk()).ToArray();
            var expanded = new HashSet<string>(oldNodes.OfType<TreeItem>().Where(item => item.Expanded).Select(item => item.Id));
            var remembered = oldNodes.Where(item => item.LastFocusedKey != null)
                .ToDictionary(item => item.EffectiveFocusKey, item => item.LastFocusedKey);
            var items = children.ToArray();
            foreach (var item in items.SelectMany(child => child.Walk()).OfType<TreeItem>())
                if (expanded.Contains(item.Id)) item.Expand(silent: true, skipAnnouncement: true);
            var manager = parent.Manager;
            var capture = manager?.CaptureFocus(parent);
            void Update()
            {
                foreach (var child in old) parent.RemoveChild(child, destroy: true);
                foreach (var child in items) parent.AddChild(child, index++);
                foreach (var item in items.SelectMany(child => child.Walk()))
                    if (remembered.TryGetValue(item.EffectiveFocusKey, out var key)) item.LastFocusedKey = key;
                if (capture != null) manager.RestoreFocus(parent, capture);
            }
            if (manager != null) manager.Batch(Update); else Update();
        }

        private static TreeItem Node(Container parent, string id, string label, string description = "") =>
            parent.Add(new TreeItem(parent.Id + ":" + id) { Label = label, Description = description });

        private static void DeferChildren(TreeItem item, Action<TreeItem> build)
        {
            item.ChildrenProvider = () =>
            {
                var staging = new TreeItem(item.Id);
                build(staging);
                var children = staging.GetChildren();
                foreach (var child in children) staging.RemoveChild(child);
                staging.Destroy();
                return children;
            };
        }

        private static void Focus(Widget widget, Action action, NativeTab? contentTab = null) => widget.OnFocus.Subscribe(e =>
        { if (e.When == EventWhen.Before && e.Direction == FocusDirection.Enter && !_building && Ready)
            Guard(() => { PrepareNativePage(contentTab); action(); }); });

        private static void Focus(Widget widget, NativeTab contentTab) => Focus(widget, () => { }, contentTab);

        private static void Activate(TreeItem item, Action action, Func<bool> available)
        {
            item.GetBinding("Activate").When = e => item.IsFocused && available();
            item.OnActivation.Subscribe(e => { if (e.When == EventWhen.After && Ready && available())
                Guard(() => { PrepareNativePage(); action(); }); });
        }

        private static DataTable Table(string id, string label, IEnumerable<object> rows, Func<object, object> key,
            Func<object, string> name, params DataTableColumn[] columns)
        {
            var snapshot = rows.ToArray();
            var table = new DataTable(id) { Label = label, RowsProvider = () => snapshot, RowKeyGetter = key, RowLabelGetter = name };
            table.SetColumns(columns);
            var previous = _root?.Find(widget => widget.Id == id) as DataTable;
            if (previous != null) table.SetDefaultSort(previous.SortColumnKey, previous.SortAscending);
            table.Rebuild();
            return table;
        }

        private static DataTableColumn Column(string key, string header, Func<object, string> cell,
            Func<object, string> tooltip = null, Func<object, object> sort = null) =>
            new DataTableColumn { Key = key, Header = T(header), GetCell = cell, GetDescription = tooltip,
                SortKey = sort, SortAscendingDescription = "table.sort_ascending", SortDescendingDescription = "table.sort_descending" };

        private static void MarkDirty(NativeTab tab)
        {
            Dirty.Add(tab);
            ScreenLifecycle.Schedule(Tick);
        }

        internal static void Tick() => Guard(() =>
        {
            if (_root == null) return;
            if (_visual == null || _screen == null) { Shutdown(); return; }
            if (_screen.screenStateHelper.LastLockedTime < 0) _pending = false;
            bool animating = _visual.animationController.IsAnimationInProgress;
            // Reward cinematics own visual tabs, but must not move accessible selection/focus.
            // Rejoin the player's selected page when the cinematic finishes.
            if (_animationWasPlaying && !animating) _visual.SetNextTab(_selectedTab);
            else if (!animating) _selectedTab = PageTab(_visual.currentTab);
            _animationWasPlaying = animating;
            if (Ready)
            {
                if (!_presented) Present();
                if (_tabs.ActiveIndex != PageIndex(_selectedTab))
                {
                    _building = true;
                    try { _tabs.SetActivePage(PageIndex(_selectedTab), focus: false); }
                    finally { _building = false; }
                }
                BuildPage(_selectedTab);
                foreach (var sync in SyncFilters.ToArray()) sync();
                if (_selectedTab == NativeTab.Leaderboard && _leaderWanted >= 0 && _leaderRequest < 0 && !_leaderError)
                    FocusLeaderboard(_leaderWanted);
            }
        });

        internal static void Shutdown()
        {
            ++_generation;
            if (_root != null && !_root.Destroyed) _root.Destroy();
            _root = null; _tabs = null; _screen = null; _visual = null; _context = null;
            _pending = false; _building = false; _presented = false; _tracking = null; _claimRefocus = null;
            _animationWasPlaying = false; _selectedTab = NativeTab.NONE;
            Pages.Clear(); Dirty.Clear(); SyncFilters.Clear();
            CollectionBranches.Clear();
            _collectionKeywordRevision = -1; _collectionLanguage = null;
            _collectionPreviewing = false; _collectionOvertRefresh = false;
            _victoryRewards = Array.Empty<VictoryReward>();
            _milestoneRows = Array.Empty<MilestoneRow>(); _milestoneSort = 0;
            ClearLeaderboard();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.OnRegisterVisual))]
        internal static void Register(GameScreen __instance, LogbookScreenVisual visual, GameScreen.Components comps) => Guard(() => { Build(__instance, visual, comps); ScreenLifecycle.Schedule(Tick); });

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.MenuBarScreen), nameof(ShinyShoe.MenuBarScreen.OnRegisterVisual))]
        internal static void RegisterMenu(MenuBarScreenVisual visual) => _menu = visual;

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        { if (ReferenceEquals(__instance, _visual)) Shutdown(); if (ReferenceEquals(__instance, _menu)) _menu = null; });

        [HarmonyPostfix, HarmonyPatch(typeof(LogbookScreenVisual), nameof(LogbookScreenVisual.SetQuestsWrapper))]
        private static void QuestsChanged(LogbookScreenVisual __instance) => Guard(() =>
        { if (__instance == _visual && !_building) { MarkDirty(NativeTab.Quests); MarkDirty(NativeTab.Milestones); MarkDirty(NativeTab.VictoryBoard); _pending = false; } });

        [HarmonyPostfix, HarmonyPatch(typeof(LogbookScreenVisual), nameof(LogbookScreenVisual.SetSeasonWrapper))]
        private static void SeasonChanged(LogbookScreenVisual __instance, PlayerSeasonWrapper playerSeasonWrapper) => Guard(() =>
        {
            SeasonLevels.GetValue(__instance, _ => new SeasonLevel()).Rank = playerSeasonWrapper.seasonRankProgressWrapper.currentProgress.rank;
            if (__instance == _visual && !_building) { MarkDirty(NativeTab.Season); _pending = false; }
        });

        [HarmonyPostfix, HarmonyPatch(typeof(LogbookScreenVisual), nameof(LogbookScreenVisual.SetSuperlativesWrapper))]
        private static void StatsChanged(LogbookScreenVisual __instance) => Guard(() =>
        { if (__instance == _visual && !_building) MarkDirty(NativeTab.Superlatives); });

        [HarmonyPostfix, HarmonyPatch(typeof(LogbookScreenVisual), nameof(LogbookScreenVisual.SetCollectionsWrapper))]
        private static void CollectionChanged(LogbookScreenVisual __instance) => Guard(() =>
        { if (__instance == _visual && !_building) MarkDirty(NativeTab.Collection); });

        [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.HandleEventOnCurrentLanguageChanged))]
        private static void LanguageChanged(GameScreen __instance) => Guard(() =>
        {
            if (__instance != _screen) return;
            foreach (var pair in Pages)
            {
                MarkDirty(pair.Key);
            }
            MarkDirty(NativeTab.Milestones);
            MarkDirty(NativeTab.Superlatives);
        });
    }
}
