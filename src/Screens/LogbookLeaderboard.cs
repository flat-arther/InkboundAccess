using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Events;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares.Networking;
using GameScreen = ShinyShoe.LogbookScreen;
using NativeTab = ShinyShoe.LogbookScreenVisual.Tab;
using Button = InkboundAccess.UI.Widgets.Button;
using Key = UnityEngine.InputSystem.Key;

namespace InkboundAccess.Screens
{
    internal static partial class LogbookScreen
    {
        private sealed class LeaderRow
        {
            internal int Index;
            internal DailyChallengeLeaderboardEntry Entry;
        }
        private static readonly Dictionary<int, DailyChallengeLeaderboardWrapper> LeaderPages = new Dictionary<int, DailyChallengeLeaderboardWrapper>();
        private static string _leaderFilter;
        private static string _leaderPlayerId;
        private static int _leaderCount, _leaderPageSize, _leaderRequest = -1, _leaderWanted = -1, _leaderVersion;
        private static bool _leaderError, _replaying, _allowNativeRequest;
        private static int _leaderDataRevision, _leaderRenderedRevision = -1;

        private static void ClearLeaderboard()
        {
            LeaderPages.Clear();
            _leaderFilter = null; _leaderCount = 0; _leaderPageSize = 0;
            _leaderRequest = -1; _leaderWanted = -1; _leaderError = false; _replaying = false;
            ++_leaderVersion;
            ++_leaderDataRevision; _leaderRenderedRevision = -1;
        }

        private static string LeaderFilter(int players, bool today, bool friends) => players + ":" + today + ":" + friends;
        private static string CurrentLeaderFilter()
        {
            var area = _visual.leaderboardInnerAreaUI;
            return LeaderFilter(area.playerCountDropdown.CurrentOptionIndex + 1, area.timeFilterDropdown.CurrentOptionIndex == 0, area.onlySteamFriendsCheckbox.IsChecked);
        }

        private static void PrimeLeaderboardFilters()
        {
            // Native initialization leaves Solo selected until a response is applied. Direct links
            // can request another party size/date, so establish those filters before mounting and
            // before the guarded initial request compares its response with the current selection.
            var area = _visual.leaderboardInnerAreaUI;
            var options = _screen.openParams;
            area.playerCountDropdown.SetCurrentOption((options?.LeaderboardPlayerCountOption ?? 1) - 1);
            area.timeFilterDropdown.SetCurrentOption((options?.DailyChallengeOffset ?? 0) == 0 ? 0 : 1);
            area.onlySteamFriendsCheckbox.Set(false);
        }

        private static void BuildLeaderboard(TabPage page)
        {
            var area = _visual.leaderboardInnerAreaUI;
            if (page.Children.Count == 0)
            {
                var filters = page.Add(new ListWidget("logbook:leaderboard:filters") { Label = T("filters") });
                filters.QuickNav(Key.F);
                Action changed = () =>
                {
                    ClearLeaderboard();
                    MarkDirty(NativeTab.Leaderboard);
                    _leaderWanted = 0;
                    RequestLeaderboard(0);
                };
                Choice(filters, "leaderboard:players", T("party_size"), area.playerCountDropdown, changed);
                Choice(filters, "leaderboard:date", T("date"), area.timeFilterDropdown, changed);
                Check(filters, "leaderboard:friends", T("friends_only"), area.onlySteamFriendsCheckbox, changed);
            }
            var table = page.GetChildById("logbook:leaderboard:table") as DataTable;
            var rows = new List<LeaderRow>();
            if (table == null || _leaderRenderedRevision != _leaderDataRevision)
            for (int i = 0; i < _leaderCount; i++)
            {
                int pageIndex = i / Math.Max(1, _leaderPageSize), slot = i % Math.Max(1, _leaderPageSize);
                rows.Add(new LeaderRow { Index = i, Entry = LeaderPages.TryGetValue(pageIndex, out var data) && slot < data.leaderboardEntries.Length ? data.leaderboardEntries[slot] : null });
            }
            string Name(LeaderRow row) => row.Entry == null ? LoadingPage(row.Index) : Message.Join("\n", row.Entry.partyMemberCharacterDisplayNames.Select(name => Message.Raw(name)).ToArray()).Resolve();
            if (table == null)
            {
                table = Table("logbook:leaderboard:table", GameText.Label(_visual.leaderboardButton), rows,
                    r => ((LeaderRow)r).Index, r => Name((LeaderRow)r),
                    Column("rank", "rank", r => ((LeaderRow)r).Entry?.rank.ToString() ?? T("loading"), sort: r => ((LeaderRow)r).Entry?.rank),
                    Column("name", "player_names", r => Name((LeaderRow)r), sort: r => ((LeaderRow)r).Entry == null ? null : Name((LeaderRow)r)),
                    Column("score", "score", r => ((LeaderRow)r).Entry?.score.ToString() ?? T("loading"), sort: r => ((LeaderRow)r).Entry?.score),
                    Column("time", "time", r => ((LeaderRow)r).Entry == null ? T("loading") : TimeSpan.FromSeconds(((LeaderRow)r).Entry.durationSeconds).ToString(@"hh\:mm\:ss"),
                        sort: r => ((LeaderRow)r).Entry?.durationSeconds));
                table.Label = new Dynamic<string>(() => GameText.Label(_visual.leaderboardButton));
                foreach (var column in table.Columns)
                {
                    string key = column.Key == "name" ? "player_names" : column.Key;
                    column.Header = new Dynamic<string>(() => T(key));
                }
                table.Hidden = new Dynamic<bool>(() => _leaderError);
                table.Description = new Dynamic<string>(() => Message.Join("\n",
                    Message.Raw(_leaderRequest >= 0 || !area.hasReceivedFirstSet ? T("loading") : _leaderCount == 0 ? T("no_results") : ""),
                    Message.Raw(T("cached_sort"))).Resolve());
                table.OnRowFocus.Subscribe(e =>
                {
                    if (!(e.Row is LeaderRow row) || !Ready) return;
                    Guard(() => FocusLeaderboard(row.Index / Math.Max(1, _leaderPageSize)));
                });
                page.Add(table).QuickNav(Key.R);
                _leaderRenderedRevision = _leaderDataRevision;
            }
            var retry = page.GetChildById("logbook:leaderboard:retry") as Button;
            if (retry == null)
            {
                retry = page.Add(new Button("logbook:leaderboard:retry", () => Guard(() =>
                {
                    if (!Ready || !_leaderError || _leaderRequest >= 0) return;
                    _leaderError = false;
                    RequestLeaderboard(Math.Max(0, _leaderWanted));
                    MarkDirty(NativeTab.Leaderboard);
                }))
                {
                    Label = new Dynamic<string>(() => T("retry")), Description = new Dynamic<string>(() => T("error")),
                    Hidden = new Dynamic<bool>(() => !_leaderError),
                    Enabled = new Dynamic<bool>(() => Ready && _leaderError && _leaderRequest < 0),
                });
            }
            var manager = page.Manager;
            bool tableHadFocus = table.HasFocus, retryHadFocus = retry.HasFocus;
            void Refresh()
            {
                if (_leaderRenderedRevision != _leaderDataRevision)
                {
                    var snapshot = rows.ToArray();
                    table.RowsProvider = () => snapshot;
                    table.Rebuild();
                    _leaderRenderedRevision = _leaderDataRevision;
                }
                // A failed focused result becomes Retry; retrying returns to the remembered table row.
                // Filters and unrelated roots retain their own focus throughout background requests.
                if (manager != null && tableHadFocus && _leaderError) manager.SetFocus(retry);
                else if (manager != null && retryHadFocus && !_leaderError) manager.SetFocus(table);
                table.Refresh(); retry.Refresh();
            }
            if (manager != null) manager.Batch(Refresh); else Refresh();
        }

        private static string LoadingPage(int index) => Loc.T("logbook.loading_page", new { amount = index / Math.Max(1, _leaderPageSize) + 1 });

        private static void FocusLeaderboard(int page)
        {
            _leaderWanted = page;
            if (_leaderRequest >= 0) return;
            var area = _visual.leaderboardInnerAreaUI;
            if (LeaderPages.TryGetValue(page, out var wrapper))
            {
                if (area.currentPage == page) return;
                _replaying = true;
                try { _visual.SetLeaderboardEntries(wrapper, area.playerCountDropdown.CurrentOptionIndex + 1, _leaderPlayerId ?? "", area.timeFilterDropdown.CurrentOptionIndex == 0); }
                finally { _replaying = false; }
                return;
            }
            RequestLeaderboard(page);
        }

        private static void RequestLeaderboard(int page)
        {
            if (_leaderRequest >= 0 || !Ready) return;
            var area = _visual.leaderboardInnerAreaUI;
            area.SetLeaderboardSpinnerActive(true);
            area.OnLeaderboardRefreshPageRequested?.Invoke(area.playerCountDropdown.CurrentOptionIndex + 1, false,
                area.onlySteamFriendsCheckbox.IsChecked, page, area.GetNumUIEntriesPerPage(area.playerCountDropdown.CurrentOptionIndex + 1), area.timeFilterDropdown.CurrentOptionIndex == 0);
        }

        // Own requests after registration so stale responses cannot overwrite a newer filter or closed screen.
        [HarmonyPrefix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.GetLeaderboardSlice))]
        private static bool LeaderboardRequest(GameScreen __instance, int playerCountOption, bool focusPlayer, bool onlySteamFriends,
            int page, int entriesPerPage, bool isTodaysChallenge, GameScreen.Components comps)
        {
            if (_allowNativeRequest || UIManager.Instance == null) return true;
            if (__instance != _screen || _root == null)
            {
                // Initial leaderboard loading can begin inside native OnRegisterVisual, before our
                // registration postfix has attached. Defer it so the first request has the same guards.
                var openingScreen = __instance;
                openingScreen.AddCallback((GameScreen.Components current) => Guard(() =>
                {
                    if (openingScreen == _screen && _root != null)
                        LeaderboardRequest(openingScreen, playerCountOption, focusPlayer, onlySteamFriends, page, entriesPerPage, isTodaysChallenge, current);
                    else
                    {
                        _allowNativeRequest = true;
                        try { openingScreen.GetLeaderboardSlice(playerCountOption, focusPlayer, onlySteamFriends, page, entriesPerPage, isTodaysChallenge, current); }
                        finally { _allowNativeRequest = false; }
                    }
                }));
                return false;
            }
            Guard(() =>
            {
                string filter = LeaderFilter(playerCountOption, isTodaysChallenge, onlySteamFriends);
                if (_leaderFilter != filter)
                {
                    ClearLeaderboard(); _leaderFilter = filter;
                }
                _leaderPageSize = entriesPerPage;
                _leaderRequest = page; _leaderError = false;
                _visual.SetLeaderboardSpinnerActive(true);
                int generation = _generation, version = ++_leaderVersion;
                var screen = _screen;
                var friends = onlySteamFriends ? comps.platform.GetFriends().Select(f => f.playerId).ToArray() : null;
                var service = comps.network.ChallengeService;
                var request = new BackendChallengeService.GetDailyChallengeLeaderboardRequestData
                {
                    offset = isTodaysChallenge ? 0 : -1, partySize = playerCountOption,
                    limit = entriesPerPage, targetPlayerId = focusPlayer ? comps.playerAccount.PlayerId : string.Empty, friendPlayerIds = friends,
                };
                request.page = focusPlayer ? 0 : page;
                if (service == null)
                { _leaderRequest = -1; _leaderError = true; _visual.SetLeaderboardErrorState(); MarkDirty(NativeTab.Leaderboard); return; }
                service.GetDailyChallengeLeaderboard(request, (result, wrapper) =>
                {
                    // Only queue here; native UI and all mod state are accessed on the game thread.
                    screen.AddCallback((GameScreen.Components current) => Guard(() =>
                    {
                        if (_screen != screen || generation != _generation || version != _leaderVersion || CurrentLeaderFilter() != filter) return;
                        _leaderRequest = -1;
                        if (result.Success && wrapper != null)
                            _visual.SetLeaderboardEntries(wrapper, playerCountOption, current.playerAccount.PlayerId, isTodaysChallenge);
                        else
                        { _leaderError = true; _visual.SetLeaderboardErrorState(); MarkDirty(NativeTab.Leaderboard); }
                    }));
                });
                MarkDirty(NativeTab.Leaderboard);
            });
            return false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(LogbookScreenVisual), nameof(LogbookScreenVisual.SetLeaderboardEntries))]
        private static void LeaderboardReceived(LogbookScreenVisual __instance, DailyChallengeLeaderboardWrapper wrapper,
            int playerCountOption, string localPlayerId, bool isTodaysChallenge) => Guard(() =>
        {
            if (__instance != _visual || _replaying) return;
            _leaderPlayerId = localPlayerId;
            var area = _visual.leaderboardInnerAreaUI;
            string filter = LeaderFilter(playerCountOption, isTodaysChallenge, area.onlySteamFriendsCheckbox.IsChecked);
            if (_leaderFilter != filter) { ClearLeaderboard(); _leaderFilter = filter; }
            _leaderPageSize = area.GetNumUIEntriesPerPage(playerCountOption);
            _leaderCount = checked((int)wrapper.leaderboardEntryCount);
            LeaderPages[wrapper.currentPage] = wrapper;
            ++_leaderDataRevision;
            _leaderRequest = -1; _leaderError = false;
            MarkDirty(NativeTab.Leaderboard);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(LogbookScreenVisual), nameof(LogbookScreenVisual.SetLeaderboardErrorState))]
        private static void LeaderboardFailed(LogbookScreenVisual __instance) => Guard(() =>
        {
            if (__instance != _visual) return;
            _leaderError = true; _leaderRequest = -1;
            MarkDirty(NativeTab.Leaderboard);
        });
    }
}
