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
        private static ListWidget _details;
        private static Data.DifficultyTierData _rank, _maxRank;
        private static Data.ChallengeRunData _challenge;
        private static bool _dirty, _closing;
        private static bool _pending, _requestHandled, _refreshCompleted;
        private static int _requestGeneration, _requestedTier;
        private static string _requestedChallenge;
        private static string _rankOptions, _challengeOptions;
        private static readonly Dictionary<Widget, (string, string, bool, bool)> States =
            new Dictionary<Widget, (string, string, bool, bool)>();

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
        private static string RankId(Data.DifficultyTierData rank, Data.ChallengeRunData challenge) => rank.Guid + ":" + (challenge?.Guid ?? "");
        private static AuthoredChallengeEntryUI Entry(string id) => _visual?.authoredChallengeUI.prefabPoolingHelper?.GetInstances()
            .FirstOrDefault(entry => entry != null && entry.gameObject.activeSelf && entry.challengeRunDataGuid == id);
        private static Data.ChallengeRunData Challenge(string id)
        {
            if (!WorldModel.Available) return null;
            return WorldModel.Application.AssetLibrary.TryGetData<Data.ChallengeRunData>(id, out var data) ? data : null;
        }

        private static string Effects(IEnumerable<Data.HelperData> helpers)
        {
            if (!WorldModel.Available) return "";
            var app = WorldModel.Application;
            var context = new GenericLocalizationContext(app.GetNetworkRo().LocalEntityHandleInWorld,
                DamagePreviewType.StageMutator, app.WorldClient.GetWorldStateRo(), app.AssetLibrary);
            return Message.Join("\n", helpers.Select(helper => Message.Raw(GameText.Format(helper.DescriptionKey, context))).ToArray()).Resolve();
        }

        private static string ChallengeDescription(string id)
        {
            var data = Challenge(id);
            var entry = Entry(id);
            if (data == null || entry == null) return "";
            return Message.Join("\n",
                Message.Raw(Loc.T("run_config.required_rank", new { rank = data.TierDefinition })),
                Message.Raw(Effects(data.HelperDatas)), Message.Raw(GameText.Of(entry.currencyLocEvent)),
                Message.Raw(entry.rewardCheckmark.gameObject.activeSelf ? Loc.T("run_config.claimed") : "")).Resolve();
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
            _pending = true;
            _requestHandled = _refreshCompleted = false;
            _requestGeneration++;
            _requestedTier = tier;
            _requestedChallenge = challenge ?? "";
            UIManager.Instance.Batch(() =>
            {
                foreach (var row in _details.GetChildren()) States.Remove(row);
                _details.ReplaceChildren(new[] { new StaticText(_details.Id + ":loading")
                { Label = new Dynamic<string>(() => Loc.T("logbook.loading")) } });
            });
        }

        private static void FinishLoading()
        {
            _pending = _requestHandled = _refreshCompleted = false;
            _dirty = true;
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
            _root = new Panel("run-config")
            {
                Label = new Dynamic<string>(() => GameText.UI("UI_RunDetailsScreen_HeaderLabel")), Layer = 70, TrapInput = true,
                Hidden = new Dynamic<bool>(() => !Ready),
            };
            for (int i = 0; i < 2; i++)
            {
                int index = i;
                Choices[i] = _root.Add(new Dropdown("run-config:choice:" + i)
                {
                    Label = new Dynamic<string>(() => GameText.UI(index == 0 ? "UI_RunDetailsScreen_SelectedRank" : "UI_RunDetailsScreen_AuthoredChallengesLabel")),
                    Value = new Dynamic<string>(() => GameText.Key(index == 0 ? (_challenge == null ? _rank?.NameKey :
                        _visual.rankChoiceOptions.Any(o => o.optionalChallengeRunData?.Guid == _challenge.Guid) ? _challenge.NameKey : null)
                        : _challenge?.NameKey)),
                    Hidden = new Dynamic<bool>(() => !Leader || (index == 1 && !ChallengesAvailable)),
                    Enabled = new Dynamic<bool>(() => CanSelect),
                    ValueSetter = value => { if (index == 0) SelectRank((string)value); else SelectChallenge((string)value); },
                });
            }
            _details = _root.Add(new ListWidget("run-config:details")
            { Label = new Dynamic<string>(() => Loc.T("run_config.details")) });
            _root.Add(new Button("run-config:close", Close)
            { Label = new Dynamic<string>(() => GameText.DialogOption("Close")) }.Mirror(visual.xButton));
            _root.Bind(new InkboundAccess.Input.InputBinding
            {
                Id = "Cancel", Key = UnityEngine.InputSystem.Key.Escape,
                Phase = InkboundAccess.Input.InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
                Action = e => { e.Prevent(); Close(); },
            });
            SyncData();
            Widget target = Choices[visual.authoredChallengeUI.gameObject.activeSelf && ChallengesAvailable ? 1 : 0];
            if (target.IsLocallyHidden()) target = _details;
            UIManager.Instance.Add(_root, focusTarget: target);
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
                    Description = new Dynamic<string>(() => Effects(challenge?.HelperDatas ?? rank.HelperDatas)),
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
                var list = _details;
                var rows = new List<(string Id, Dynamic<string> Text)>
                {
                    ("current", new Dynamic<string>(() => Message.Join("\n", Message.Raw(GameText.UI("UI_RunDetailsScreen_SelectedRank")),
                        Message.Raw(GameText.Of(_visual.currentDiveLocEvent)),
                        Message.Raw(_challenge != null && Entry(_challenge.Guid) != null ? GameText.Key(_challenge.NameKey) : null)).Resolve())),
                    ("max", new Dynamic<string>(() => Message.Join("\n", Message.Raw(GameText.UI("UI_RunDetailsScreen_MaxRank")),
                        Message.Raw(GameText.Of(_visual.maxRankLocEvent))).Resolve())),
                };
                if (_challenge != null && Entry(_challenge.Guid) != null)
                    rows.Add(("challenge-info", new Dynamic<string>(() => Message.Join("\n",
                        Message.Raw(Loc.T("run_config.required_rank", new { rank = _challenge.TierDefinition })),
                        Message.Raw(GameText.Of(Entry(_challenge.Guid)?.currencyLocEvent)),
                        Message.Raw(Entry(_challenge.Guid)?.rewardCheckmark.gameObject.activeSelf == true
                            ? Loc.T("run_config.claimed") : "")).Resolve())));
                foreach (var helper in _challenge?.HelperDatas ?? _rank?.HelperDatas ?? Array.Empty<Data.HelperData>())
                    rows.Add(("effect:" + helper.Guid, new Dynamic<string>(() => Effects(new[] { helper }))));
                var wanted = rows.Select(row => list.Id + ":" + row.Id).ToArray();
                bool changed = !list.Children.Select(row => row.Id).SequenceEqual(wanted);
                var focus = changed ? UIManager.Instance.CaptureFocus(list) : null;
                for (int i = 0; i < rows.Count; i++)
                {
                    var row = list.Children.FirstOrDefault(widget => widget.Id == wanted[i]);
                    if (row == null) row = list.Add(new StaticText(wanted[i]));
                    row.Label = rows[i].Text;
                    if (row.IndexInParent != i) list.ReorderChild(row, i);
                }
                foreach (var row in list.GetChildren())
                    if (!wanted.Any(id => id == row.Id)) { States.Remove(row); list.Remove(row, destroy: true); }
                if (focus != null) UIManager.Instance.RestoreFocus(list, focus, announce: false);
            }
            _dirty = false;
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
                foreach (var widget in _root.Walk())
                {
                    var state = (widget.GetLabel(), widget.GetValue(), widget.IsHidden(), widget.IsEnabled());
                    if (States.TryGetValue(widget, out var old) && old == state) continue;
                    States[widget] = state;
                    widget.Refresh();
                }
            });
        }

        internal static void Shutdown()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null; _visual = null; _details = null; _rank = _maxRank = null; _challenge = null;
            _rankOptions = _challengeOptions = null;
            _pending = _requestHandled = _refreshCompleted = false; _requestedChallenge = null; _requestGeneration++;
            Array.Clear(Choices, 0, 2); States.Clear(); _dirty = _closing = false;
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
        private static void Register(RunDetailsScreenVisual visual) => Guard(() => Build(visual));

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        { if (ReferenceEquals(__instance, _visual)) Shutdown(); });
    }
}
