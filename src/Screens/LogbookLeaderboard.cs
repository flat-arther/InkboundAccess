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

        private static void ClearLeaderboard()
        {
            LeaderPages.Clear();
            _leaderFilter = null; _leaderCount = 0; _leaderPageSize = 0;
            _leaderRequest = -1; _leaderWanted = -1; _leaderError = false; _replaying = false;
            ++_leaderVersion;
        }

        private static string LeaderFilter(int players, bool today, bool friends) => players + ":" + today + ":" + friends;
        private static string CurrentLeaderFilter()
        {
            var area = _visual.leaderboardInnerAreaUI;
            return LeaderFilter(area.playerCountDropdown.CurrentOptionIndex + 1, area.timeFilterDropdown.CurrentOptionIndex == 0, area.onlySteamFriendsCheckbox.IsChecked);
        }

        private static void BuildLeaderboard(TabPage page)
        {
            var area = _visual.leaderboardInnerAreaUI;
            if (page.Children.Count == 0)
            {
                var filters = page.Add(new ListWidget("logbook:leaderboard:filters") { Label = T("filters") });
                Action changed = () =>
                {
                    ClearLeaderboard();
                    Dirty.Add(NativeTab.Leaderboard);
                    _leaderWanted = 0;
                    RequestLeaderboard(0);
                };
                Choice(filters, "leaderboard:players", T("party_size"), area.playerCountDropdown, changed);
                Choice(filters, "leaderboard:date", T("date"), area.timeFilterDropdown, changed);
                Check(filters, "leaderboard:friends", T("friends_only"), area.onlySteamFriendsCheckbox, changed);
            }
            var rows = new List<LeaderRow>();
            for (int i = 0; i < _leaderCount; i++)
            {
                int pageIndex = i / Math.Max(1, _leaderPageSize), slot = i % Math.Max(1, _leaderPageSize);
                rows.Add(new LeaderRow { Index = i, Entry = LeaderPages.TryGetValue(pageIndex, out var data) && slot < data.leaderboardEntries.Length ? data.leaderboardEntries[slot] : null });
            }
            string Name(LeaderRow row) => row.Entry == null ? LoadingPage(row.Index) : Message.Join("\n", row.Entry.partyMemberCharacterDisplayNames.Select(name => Message.Raw(name)).ToArray()).Resolve();
            var table = Table("logbook:leaderboard:table", GameText.Label(_visual.leaderboardButton), rows,
                r => ((LeaderRow)r).Index, r => Name((LeaderRow)r),
                Column("rank", "rank", r => ((LeaderRow)r).Entry?.rank.ToString() ?? T("loading"), sort: r => ((LeaderRow)r).Entry?.rank),
                Column("name", "player_names", r => Name((LeaderRow)r), sort: r => ((LeaderRow)r).Entry == null ? null : Name((LeaderRow)r)),
                Column("score", "score", r => ((LeaderRow)r).Entry?.score.ToString() ?? T("loading"), sort: r => ((LeaderRow)r).Entry?.score),
                Column("time", "time", r => ((LeaderRow)r).Entry == null ? T("loading") : TimeSpan.FromSeconds(((LeaderRow)r).Entry.durationSeconds).ToString(@"hh\:mm\:ss"),
                    sort: r => ((LeaderRow)r).Entry?.durationSeconds));
            table.Description = T("cached_sort");
            table.OnRowFocus.Subscribe(e =>
            {
                if (!(e.Row is LeaderRow row) || !Ready) return;
                Guard(() => FocusLeaderboard(row.Index / Math.Max(1, _leaderPageSize)));
            });
            var status = new ListWidget("logbook:leaderboard:status")
            {
                Label = T("status"),
                Hidden = new Dynamic<bool>(() => !_leaderError && _leaderRequest < 0 && area.hasReceivedFirstSet && _leaderCount > 0),
            };
            status.Add(new StaticText("logbook:leaderboard:message")
            {
                Label = new Dynamic<string>(() => _leaderError ? T("error") : _leaderRequest >= 0 || !area.hasReceivedFirstSet ? T("loading") : _leaderCount == 0 ? T("no_results") : ""),
                Hidden = new Dynamic<bool>(() => !_leaderError && _leaderRequest < 0 && area.hasReceivedFirstSet && _leaderCount > 0),
            });
            status.Add(new Button("logbook:leaderboard:retry", () => Guard(() =>
            {
                _leaderError = false;
                RequestLeaderboard(Math.Max(0, _leaderWanted));
            })) { Label = T("retry"), Hidden = new Dynamic<bool>(() => !_leaderError) });
            // Keep filters mounted while replacing their sibling results/status.
            var manager = page.Manager;
            var capture = manager?.CaptureFocus(page);
            Action replace = () =>
            {
                foreach (var child in page.Children.Skip(1).ToArray()) page.RemoveChild(child, destroy: true);
                page.Add(table);
                page.Add(status);
                if (capture != null) manager.RestoreFocus(page, capture, announce: false);
            };
            if (manager != null) manager.Batch(replace, announce: false); else replace();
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
                { _leaderRequest = -1; _leaderError = true; _visual.SetLeaderboardErrorState(); Dirty.Add(NativeTab.Leaderboard); return; }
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
                        { _leaderError = true; _visual.SetLeaderboardErrorState(); Dirty.Add(NativeTab.Leaderboard); }
                    }));
                });
                Dirty.Add(NativeTab.Leaderboard);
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
            _leaderRequest = -1; _leaderError = false;
            Dirty.Add(NativeTab.Leaderboard);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(LogbookScreenVisual), nameof(LogbookScreenVisual.SetLeaderboardErrorState))]
        private static void LeaderboardFailed(LogbookScreenVisual __instance) => Guard(() =>
        {
            if (__instance != _visual) return;
            _leaderError = true; _leaderRequest = -1;
            Dirty.Add(NativeTab.Leaderboard);
        });
    }
}
