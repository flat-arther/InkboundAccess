using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.EcsEventSystem;
using Data = ShinyShoe.Ares.SharedSOs;
using Button = InkboundAccess.UI.Widgets.Button;

namespace InkboundAccess.Screens
{
    [HarmonyPatch]
    internal static class RunConfigScreen
    {
        private static RunDetailsScreenVisual _visual;
        private static Panel _root;
        private static readonly Dropdown[] Choices = new Dropdown[2];
        private static Tree _details;
        private static Data.DifficultyTierData _rank, _maxRank;
        private static Data.ChallengeRunData _challenge;
        private static bool _dirty, _closing, _overt;
        private static bool _pending, _requestHandled, _refreshCompleted;
        private static int _requestGeneration, _requestedTier;
        private static string _requestedChallenge;
        private static string _rankOptions, _challengeOptions;

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[RunConfigScreen] {e}"); }
        }

        private static bool Leader => WorldModel.Available && WorldModel.Application.GetPartyRo().IsPartyLeader(
            WorldModel.Application.PlayerAccount.PlayerId, WorldModel.Application.PlayerAccount.CurrentCharacterId);
        private static bool Ready => _visual != null && !_closing && SettingsControls.Usable(_visual);
        private static bool CanSelect => Ready && Leader && !_pending && !WorldModel.Application.Party.RankedModeOverrideProcessing
            && WorldGenerationHelper.IsCurrentWorldHub(WorldModel.Application.WorldClient.GetWorldStateRo().GetWorldGenerationDBRo());
        private static bool ChallengesAvailable => _visual != null && _visual.rankChoiceOptions.Count > 2;
        private static bool AuthoredChallengeSelected => _challenge != null && Entry(_challenge.Guid) != null;
        private static string RankId(Data.DifficultyTierData rank, Data.ChallengeRunData challenge) => rank.Guid + ":" + (challenge?.Guid ?? "");
        private static AuthoredChallengeEntryUI Entry(string id) => _visual?.authoredChallengeUI.prefabPoolingHelper?.GetInstances()
            .FirstOrDefault(entry => entry != null && entry.gameObject.activeSelf && entry.challengeRunDataGuid == id);
        private static Data.ChallengeRunData Challenge(string id)
        {
            if (!WorldModel.Available) return null;
            return WorldModel.Application.AssetLibrary.TryGetData<Data.ChallengeRunData>(id, out var data) ? data : null;
        }

        private static string Effects(IEnumerable<Data.HelperData> helpers, bool heading = false, bool names = false)
        {
            if (!WorldModel.Available) return "";
            var app = WorldModel.Application;
            var context = new GenericLocalizationContext(app.GetNetworkRo().LocalEntityHandleInWorld,
                DamagePreviewType.StageMutator, app.WorldClient.GetWorldStateRo(), app.AssetLibrary);
            string text = Message.Join("\n", helpers.Select(helper => Message.Join("\n",
                Message.Raw(names ? GameText.Key(helper.NameKey) : ""),
                Message.Raw(GameText.Format(helper.DescriptionKey, context)))).ToArray()).Resolve();
            return heading && !string.IsNullOrEmpty(text) ? Loc.T("run_config.modifiers", new { text }) : text;
        }

        private static string ChallengeDescription(string id)
        {
            var data = Challenge(id);
            var entry = Entry(id);
            if (data == null || entry == null) return "";
            return Message.Join("\n",
                Message.Raw(Loc.T("run_config.required_rank", new { rank = data.TierDefinition })),
                Message.Raw(Effects(data.HelperDatas, heading: true, names: true)),
                Message.Raw(entry.rewardCheckmark.gameObject.activeSelf ? Loc.T("run_config.claimed") : "")).Resolve();
        }

        private static string ChallengeReward(Data.ChallengeRunData data) => data?.OptionalSeasonRewardData != null
            ? Loc.T("run_config.completion_reward", new {
                amount = data.OptionalSeasonRewardData.CurrencyAmount,
                currency = GameText.UI("UI_Currency_VaultDust") }) : "";

        private static string ChoiceDescription(int index)
        {
            var reward = index == 1 ? _visual?.authoredChallengeUI.prefabPoolingHelper?.GetInstances()
                .Where(entry => entry != null && entry.gameObject.activeSelf)
                .Select(entry => Challenge(entry.challengeRunDataGuid)?.OptionalSeasonRewardData)
                .FirstOrDefault(data => data != null) : null;
            return Message.Join("\n",
                Message.Raw(!Leader ? Loc.T("run_config.leader_only") : ""),
                Message.Raw(index == 0 ? Message.Join("\n",
                    Message.Raw(GameText.UI("UI_RunDetailsScreen_MaxRank")),
                    Message.Raw(GameText.Key(_maxRank?.NameKey))).Resolve() : ""),
                Message.Raw(reward != null ? Loc.T("run_config.challenge_rewards", new {
                    amount = reward.CurrencyAmount, currency = GameText.UI("UI_Currency_VaultDust") }) : "")).Resolve();
        }

        private static bool EligibleChallenge(string id)
        {
            var entry = Entry(id);
            return CanSelect && entry != null && entry.Checkbox.Button.State == GameUIButton.StateType.Enabled
                && entry.Checkbox.Button.Button.interactable;
        }

        private static void SelectRank(string id) => Guard(() =>
        {
            if (!CanSelect) return;
            foreach (var option in _visual.rankChoiceOptions)
                if (RankId(option.difficultyTierData, option.optionalChallengeRunData) == id)
                {
                    if (_visual.OnRankChoiceChanged == null || (_rank?.TierNumber == option.difficultyTierData.TierNumber
                        && (_challenge?.Guid ?? "") == (option.optionalChallengeRunData?.Guid ?? ""))) return;
                    BeginLoading(option.difficultyTierData.TierNumber, option.optionalChallengeRunData?.Guid);
                    _visual.OnRankChoiceChanged?.Invoke(option.difficultyTierData, option.optionalChallengeRunData);
                    return;
                }
        });

        private static void SelectChallenge(string id) => Guard(() =>
        {
            if (!EligibleChallenge(id) || _challenge?.Guid == id || _visual.OnAuthoredChallengeSelected == null) return;
            var data = Challenge(id);
            if (data == null) return;
            BeginLoading(data.TierDefinition, id);
            _visual.OnAuthoredChallengeSelected.Invoke(id);
        });

        private static void BeginLoading(int tier, string challenge)
        {
            _overt = true;
            _pending = true;
            _requestHandled = _refreshCompleted = false;
            _requestGeneration++;
            _requestedTier = tier;
            _requestedChallenge = challenge ?? "";
            UIManager.Instance.Batch(() =>
            {
                foreach (var row in _details.Children) row.Hidden = new Dynamic<bool>(() => _pending);
                var loading = _details.Children.FirstOrDefault(row => row.Id == _details.Id + ":loading")
                    ?? _details.Add(new TreeItem(_details.Id + ":loading")
                    { Label = new Dynamic<string>(() => Loc.T("logbook.loading")) });
                loading.Hidden = new Dynamic<bool>(() => !_pending);
                if (loading.IndexInParent != 0) _details.ReorderChild(loading, 0);
            });
        }

        private static void FinishLoading()
        {
            _pending = _requestHandled = _refreshCompleted = false;
            _dirty = true;
            // A pick keeps its list open while pending; closing now announces the applied value.
            foreach (var choice in Choices) choice?.Close();
            ScreenLifecycle.Schedule(Tick);
        }

        private static void Close() => Guard(() =>
        {
            if (!Ready) return;
            if (GameButtons.Click(_visual.xButton))
            {
                _closing = true; _pending = false; _requestGeneration++; _root.Refresh();
            }
        });

        private static void Build(RunDetailsScreenVisual visual)
        {
            if (UIManager.Instance == null || _root != null) return;
            _visual = visual;
            // Reload can reattach an existing visual without replaying SetRankedRun.
            // Seed the adapter from the same authoritative party state as the native screen.
            var app = WorldModel.Application;
            var party = app.GetPartyRo();
            int difficulty = DifficultyHelper.CalculateTeamRunDifficultyLevel(party.PartyId,
                party.GetNumPartyMembers(), party.RankedModeDifficultyLevelOverride, app.WorldClient.GetWorldStateRo());
            _rank = DifficultyHelper.GetDifficultyTierData(app.AssetLibrary.GetOrLoadGlobalGameData(), difficulty, out _);
            _challenge = DifficultyHelper.GetChallengeRunData(party.OptionalChallengeRunDataGuid, app.AssetLibrary);
            _maxRank = visual.rankChoiceOptions.LastOrDefault().difficultyTierData;
            _root = new Panel("run-config")
            {
                Label = new Dynamic<string>(() => GameText.UI("UI_RunDetailsScreen_HeaderLabel")), Layer = 70, TrapInput = true,
                Hidden = new Dynamic<bool>(() => !Ready),
            };
            _details = _root.Add(new Tree("run-config:details")
            { Label = new Dynamic<string>(() => Loc.T("run_config.current_configuration")) });
            for (int i = 0; i < 2; i++)
            {
                int index = i;
                Choices[i] = _root.Add(new Dropdown("run-config:choice:" + i)
                {
                    Label = new Dynamic<string>(() => GameText.UI(index == 0 ? "UI_RunDetailsScreen_SelectedRank" : "UI_RunDetailsScreen_AuthoredChallengesLabel")),
                    Value = new Dynamic<string>(() => GameText.Key(index == 0 ? (_challenge == null ? _rank?.NameKey :
                        _visual.rankChoiceOptions.Any(o => o.optionalChallengeRunData?.Guid == _challenge.Guid) ? _challenge.NameKey : null)
                        : _challenge?.NameKey)),
                    Hidden = new Dynamic<bool>(() => index == 1 && !ChallengesAvailable),
                    Enabled = new Dynamic<bool>(() => CanSelect),
                    Description = new Dynamic<string>(() => ChoiceDescription(index)),
                    // The list stays open until the party request resolves, so focus returns
                    // once to the enabled dropdown with the applied value.
                    CloseOnSelect = false,
                    ValueSetter = value =>
                    {
                        if (index == 0) SelectRank((string)value); else SelectChallenge((string)value);
                        if (!_pending) Choices[index]?.Close();
                    },
                });
            }
            _root.Bind(new InkboundAccess.Input.InputBinding
            {
                Id = "Cancel", Key = UnityEngine.InputSystem.Key.Escape,
                Phase = InkboundAccess.Input.InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
                Action = e => { e.Prevent(); Close(); },
            });
            SyncData();
            ScreenLifecycle.Track(visual, _root);
            UIManager.Instance.Add(_root, focusTarget: _details);
        }

        private static void SyncData()
        {
            GameText.Localization = WorldModel.Application.GetLocalizationRo();
            string rankOptions = string.Join("|", _visual.rankChoiceOptions.Select(option =>
                RankId(option.difficultyTierData, option.optionalChallengeRunData)));
            if (_rankOptions != rankOptions) Choices[0].SetOptions(_visual.rankChoiceOptions.Select(option =>
            {
                var rank = option.difficultyTierData;
                var challenge = option.optionalChallengeRunData;
                string id = RankId(rank, challenge);
                return new DropdownOption
                {
                    Id = id, Value = id, Label = new Dynamic<string>(() => GameText.Key(challenge?.NameKey ?? rank.NameKey)),
                    Description = new Dynamic<string>(() => Effects(challenge?.HelperDatas ?? rank.HelperDatas, heading: true, names: true)),
                    Enabled = new Dynamic<bool>(() => CanSelect && _visual.rankChoiceOptions.Any(o => RankId(o.difficultyTierData, o.optionalChallengeRunData) == id)),
                };
            }));
            _rankOptions = rankOptions;
            var entries = _visual.authoredChallengeUI.prefabPoolingHelper?.GetInstances();
            var challenges = (entries ?? Enumerable.Empty<AuthoredChallengeEntryUI>())
                .Where(entry => entry != null && entry.gameObject.activeSelf).ToArray();
            string challengeOptions = string.Join("|", challenges.Select(entry => entry.challengeRunDataGuid));
            if (_challengeOptions != challengeOptions) Choices[1].SetOptions(challenges.Select(entry =>
                {
                    string id = entry.challengeRunDataGuid;
                    return new DropdownOption
                    {
                        Id = id, Value = id, Label = new Dynamic<string>(() => GameText.Key(Challenge(id)?.NameKey)),
                        Description = new Dynamic<string>(() => ChallengeDescription(id)),
                        Enabled = new Dynamic<bool>(() => EligibleChallenge(id)),
                    };
                }));
            _challengeOptions = challengeOptions;
            SyncSelection();
            if (!_pending)
            {
                var rows = new List<(string Id, Dynamic<string> Text)>
                {
                    ("current", new Dynamic<string>(() => Message.Join("\n",
                        Message.Raw(AuthoredChallengeSelected ? Loc.T("run_config.selected_challenge") : GameText.UI("UI_RunDetailsScreen_SelectedRank")),
                        Message.Raw(GameText.Key(_challenge?.NameKey ?? _rank?.NameKey)),
                        Message.Raw(AuthoredChallengeSelected ? Loc.T("run_config.required_rank", new { rank = _challenge.TierDefinition }) : ""),
                        Message.Raw(AuthoredChallengeSelected ? ChallengeReward(_challenge) : ""),
                        Message.Raw(AuthoredChallengeSelected && Entry(_challenge.Guid)?.rewardCheckmark.gameObject.activeSelf == true
                            ? Loc.T("run_config.claimed") : "")).Resolve())),
                };
                var effects = (_challenge?.HelperDatas ?? _rank?.HelperDatas ?? Array.Empty<Data.HelperData>()).ToArray();
                if (effects.Length > 0)
                    rows.Add(("modifiers", new Dynamic<string>(() => Loc.T("run_config.modifiers_heading"))));
                SyncTreeRows(_details, rows);
                var modifiers = _details.Children.OfType<TreeItem>().FirstOrDefault(row => row.Id == _details.Id + ":modifiers");
                if (modifiers != null)
                {
                    modifiers.Description = new Dynamic<string>(() => Message.Join("\n",
                        effects.Select(helper => Message.Raw(GameText.Key(helper.NameKey))).ToArray()).Resolve());
                    SyncTreeRows(modifiers, effects.Select(helper => ("effect:" + helper.Guid,
                        new Dynamic<string>(() => Message.Join("\n", Message.Raw(GameText.Key(helper.NameKey)),
                            Message.Raw(Effects(new[] { helper }))).Resolve()))).ToArray());
                }
                _overt = false;
            }
            _dirty = false;
        }

        private static void SyncTreeRows(Container parent, IReadOnlyList<(string Id, Dynamic<string> Text)> rows)
        {
            var wanted = rows.Select(row => parent.Id + ":" + row.Id).ToArray();
            bool changed = !parent.Children.Select(row => row.Id).SequenceEqual(wanted);
            var focus = changed ? UIManager.Instance.CaptureFocus(parent) : null;
            for (int i = 0; i < rows.Count; i++)
            {
                var row = parent.Children.FirstOrDefault(widget => widget.Id == wanted[i]);
                if (row == null) row = parent.Add(new TreeItem(wanted[i]));
                row.Label = rows[i].Text;
                row.Hidden = new Dynamic<bool>(() => _pending);
                if (row.IndexInParent != i) parent.ReorderChild(row, i);
            }
            foreach (var row in parent.GetChildren())
                if (!wanted.Any(id => id == row.Id)) parent.Remove(row, destroy: true);
            if (focus != null) UIManager.Instance.RestoreFocus(parent, focus, announce: _overt);
        }

        private static void SyncSelection()
        {
            if (_pending) return;
            // The party response, rather than the local dropdown activation, owns the applied value.
            // Also undo an unconfirmed selection when a native request is rejected.
            if (!Choices[0].IsOpen) Choices[0].SetValue(_rank != null && _visual.rankChoiceOptions.Any(o =>
                RankId(o.difficultyTierData, o.optionalChallengeRunData) == RankId(_rank, _challenge))
                ? RankId(_rank, _challenge) : null, silent: true);
            if (!Choices[1].IsOpen) Choices[1].SetValue(_challenge != null && Entry(_challenge.Guid) != null
                ? _challenge.Guid : null, silent: true);
        }

        internal static void Tick()
        {
            if (_root == null) return;
            if (_visual == null) { Shutdown(); return; }
            UIManager.Instance.Batch(() =>
            {
                if (_dirty && WorldModel.Available) SyncData();
                SyncSelection();
            });
        }

        internal static void Shutdown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null; _visual = null; _details = null; _rank = _maxRank = null; _challenge = null;
            _rankOptions = _challengeOptions = null;
            _pending = _requestHandled = _refreshCompleted = false; _requestedChallenge = null; _requestGeneration++;
            Array.Clear(Choices, 0, 2); _dirty = _closing = _overt = false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(RunDetailsScreenVisual), nameof(RunDetailsScreenVisual.SetRankedRun))]
        private static void DataReady(RunDetailsScreenVisual __instance, Data.DifficultyTierData currentDifficultyTierData,
            Data.ChallengeRunData optionalChallengeRunData, Data.DifficultyTierData maxDifficultyTierData) => Guard(() =>
        {
            if (_visual != __instance) Shutdown();
            _visual = __instance; _rank = currentDifficultyTierData; _challenge = optionalChallengeRunData;
            _maxRank = maxDifficultyTierData;
            if (_pending && _requestHandled && !WorldModel.Application.Party.RankedModeOverrideProcessing
                && (_refreshCompleted || (_rank.TierNumber == _requestedTier
                    && (_challenge?.Guid ?? "") == _requestedChallenge))) FinishLoading();
            _dirty = true;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(PartySystem), "HandleEventPartyRankSet")]
        private static void RequestHandled(EventPartyRankSet ev, PartySystem.Components comps) => Guard(() =>
        {
            if (!_pending || ev.DifficultyTierData.TierNumber != _requestedTier
                || (ev.OptionalChallengeRunData?.Guid ?? "") != _requestedChallenge) return;
            _requestHandled = true;
            // Invalid/no-op requests do not start a transaction or produce refreshed visual data.
            if (!comps.party.RankedModeOverrideProcessing) FinishLoading();
        });

        [HarmonyPrefix, HarmonyPatch(typeof(PartySystem), "RefreshParty")]
        private static void RefreshRequested(PartySystem.Components comps, ref Action<bool> onRefresh)
        {
            try
            {
                if (!_pending || !_requestHandled || comps.party.RankedModeOverrideProcessing) return;
                var original = onRefresh;
                int generation = _requestGeneration;
                onRefresh = success =>
                {
                    try { original?.Invoke(success); }
                    finally
                    {
                        Guard(() =>
                        {
                            // Restore authoritative details even after a failed refresh/rejected change.
                            // An old response cannot affect a closed or replacement panel/request.
                            if (!_pending || generation != _requestGeneration) return;
                            if (success) _refreshCompleted = true; // Wait for the screen's refreshed data event.
                            else FinishLoading();
                        });
                    }
                };
            }
            catch (Exception e) { Plugin.Log.LogError($"[RunConfigScreen] {e}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.RunDetailsScreen), nameof(ShinyShoe.RunDetailsScreen.OnRegisterVisual))]
        internal static void Register(RunDetailsScreenVisual visual) => Guard(() => Build(visual));

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        { if (ReferenceEquals(__instance, _visual)) Shutdown(); });
    }
}
