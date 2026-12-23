using InkboundAccess.Buffers;
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Events;
using InkboundAccess.Exploration;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.SharedDataLoader;
using Button = InkboundAccess.UI.Widgets.Button;
using GameScreen = ShinyShoe.EndRunScreen;
using Data = ShinyShoe.Ares.SharedSOs;
using Key = UnityEngine.InputSystem.Key;

namespace InkboundAccess.Screens
{
    /// <summary>End-run review: summary, accolades, party builds, Continue and Emotes.</summary>
    [HarmonyPatch]
    public static class EndRunScreen
    {
        private sealed class State
        {
            internal Panel Root;
            internal Tree Tree;
            internal GameScreen Screen;
            internal bool Mounted, Pending;
            internal UIManager.FocusCapture Focus;
            internal HashSet<string> Expanded;
            internal List<EntityHandle> Party;
        }

        private static readonly Dictionary<BaseScreenVisual, State> Open = new Dictionary<BaseScreenVisual, State>();

        private static State Get(BaseScreenVisual visual)
        {
            if (!Open.TryGetValue(visual, out var state)) Open.Add(visual, state = new State());
            return state;
        }

        private static bool Ready(BaseScreenVisual visual, State state) => visual != null && visual.IsVisible()
            && visual.IsInteractable()
            && (state.Screen == null || state.Screen.IsOpen()) && !state.Pending
            && state.Root != null && !state.Root.Destroyed && UIManager.Instance?.ActiveRoot == state.Root;

        private static State Begin(BaseScreenVisual visual, string id, string title, float layer)
        {
            var state = Get(visual);
            if (state.Root != null)
            {
                state.Focus = state.Focus ?? UIManager.Instance?.CaptureFocus(state.Root);
                if (state.Expanded == null)
                    state.Expanded = new HashSet<string>(state.Tree.Walk().OfType<TreeItem>().Where(w => w.Expanded).Select(w => w.Id));
                state.Tree.ClearChildren();
                state.Pending = false;
                state.Root.Label = title;
                return state;
            }
            state.Root = new Panel(id)
            {
                Layer = layer, Label = title, TrapInput = true,
                Hidden = new Dynamic<bool>(() => visual == null || !visual.IsVisible()
                    || (state.Screen != null && !state.Screen.IsOpen())),
            };
            // The panel carries the title; an unlabeled tree avoids reading it twice.
            state.Tree = state.Root.Add(new Tree(id + ":tree"));
            ScreenLifecycle.Track(visual, state.Root);
            return state;
        }

        private static TreeItem Row(Container parent, string id, string label, string description = "") =>
            parent.Add(new TreeItem(parent.Id + ":" + id) { Label = label, Description = description });

        private static void DailyScores(Tree tree, string explanation, List<Message> lines)
        {
            // Blank lines separate rules. Single breaks keep threshold lists with their headings.
            var rules = explanation.Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(rule => rule.Trim()).Where(rule => rule.Length > 0).ToArray();
            if (rules.Length > 0)
                lines.Add(Message.Raw(Loc.T("endrun.expand_rules")));
            var branch = Row(tree, "daily", Loc.T("endrun.daily_scores"), Message.Join("\n", lines.ToArray()).Resolve());
            for (int i = 0; i < rules.Length; i++)
                Row(branch, "rule:" + i, rules[i]);
        }

        private static void Action(Panel root, BaseScreenVisual visual, State state, string id,
            GameUIButton native, Func<string> fallback, bool leaves = false)
        {
            if (root.Children.Any(w => w.Id == root.Id + ":" + id)) return;
            var button = new Button(root.Id + ":" + id, () => Guard(() =>
            {
                if (state.Root != root || !Ready(visual, state) || native == null) return;
                if (GameButtons.Click(native) && leaves) state.Pending = true;
            }))
            {
                Label = new Dynamic<string>(() => string.IsNullOrEmpty(GameText.Label(native)) ? fallback() : GameText.Label(native)),
            }.Mirror(native);
            button.Enabled = new Dynamic<bool>(() => Ready(visual, state) && native != null && native.CanBeActivated());
            root.Add(button).QuickNav(leaves ? Key.R : Key.E);
        }

        internal static void Tick() => Guard(() =>
        {
            foreach (var pair in Open.ToArray())
            {
                var visual = pair.Key;
                var state = pair.Value;
                if (visual == null || (state.Screen != null && !state.Screen.IsOpen()))
                {
                    Remove(state); Open.Remove(visual); continue;
                }
                if (state.Root == null) continue;
                if (state.Expanded != null)
                {
                    foreach (var row in state.Tree.Walk().OfType<TreeItem>())
                        if (state.Expanded.Contains(row.Id)) row.Expand(silent: true, skipAnnouncement: true);
                    if (state.Focus != null) UIManager.Instance?.RestoreFocus(state.Root, state.Focus, announce: false);
                    state.Focus = null; state.Expanded = null;
                }
                // Visibility can precede native input readiness during the opening transition.
                // Mounting gives focus and announces the path, so wait until it is usable.
                if (!state.Mounted && visual.IsVisible() && visual.IsInteractable() && UIManager.Instance != null)
                {
                    state.Mounted = true;
                    UIManager.Instance.Add(state.Root);
                }

            }
        });

        private static void Remove(State state)
        {
            if (state.Root != null && !state.Root.Destroyed) state.Root.RemoveFromParent(destroy: true);
            state.Root = null; state.Tree = null; state.Mounted = state.Pending = false;
            state.Focus = null; state.Expanded = null;
        }

        private static void Guard(System.Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError("[EndRunScreen] " + e); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), "OnRegisterVisual")]
        internal static void Register(GameScreen __instance, EndRunScreenVisual visual, GameScreen.Components comps) => Guard(() =>
        {
            Get(visual).Screen = __instance;
            GameText.Localization = comps.localizationRo;
        });

        [HarmonyPostfix, HarmonyPatch(typeof(EndRunScreenVisual), nameof(EndRunScreenVisual.Set))]
        private static void Set(EndRunScreenVisual __instance, EntityHandle playerEntHandle, WorldState.IReadonly worldStateRo,
            LocalizationSystem.State.IReadonly localizationRo, AssetLibrary assetLibrary,
            IReadOnlyList<PlayerSuperlativeEndRunEntry> superlativeEndRunEntries) => Guard(() =>
        {
            var visual = __instance;
            GameText.Localization = localizationRo;
            var state = Begin(visual, "endrun", Loc.T("endrun.title"), 50);
            var summaryLines = new List<Message>();
            if (visual.victoryLabel.gameObject.activeSelf)
                summaryLines.Add(Message.Raw(GameText.Of(visual.victoryLabel)));
            if (visual.defeatLabel.gameObject.activeSelf)
                summaryLines.Add(Message.Raw(GameText.Of(visual.defeatLabel)));
            // Native subtitles wrap the sentence before the dynamic boss/stage name for layout.
            string subtitle = GameText.Of(visual.subtitleTextLocEvent).Replace('\n', ' ');
            if (!string.IsNullOrWhiteSpace(subtitle))
                summaryLines.Add(Message.Raw(subtitle));
            bool daily = visual.dailyChallengeVictoryScoreContainer.activeSelf || visual.dailyChallengeDefeatScoreContainer.activeSelf;
            if (!daily)
            {
                // The native default rank text is the bare tier number beside an icon.
                string rank = GameText.Of(visual.currentDiveLocEvent);
                summaryLines.Add(Message.Raw(visual.currentDiveLocEvent.StringReference == visual.defaultRankLocString
                    ? Loc.T("endrun.rank", new { rank }) : rank));
            }
            if (visual.authoredChallengeContainer.activeSelf)
                summaryLines.Add(Message.Raw(GameText.Of(visual.authoredChallengeLocEvent)));
            Row(state.Tree, "summary", Loc.T("endrun.summary", new { lines = Message.Join("\n", summaryLines.ToArray()) }));
            if (daily)
            {
                var lines = new List<Message>();
                void Score(string label, string score) =>
                    lines.Add(Message.Raw(Loc.T("endrun.score_line", new { label, score })));
                var total = visual.dailyChallengeScoreLocEvents.FirstOrDefault(e => e != null);
                if (total != null) Score(GameText.UI("UI_EndRunScreen_TotalScore"), GameText.Of(total));
                if (visual.dailyChallengeVictoryScoreContainer.activeSelf)
                {
                    Score(Loc.T("endrun.victory_bonus"), GameText.Of(visual.dailyChallengeVictoryScoreLocEvent));
                    Score(Loc.T("icon.glyphs"), GameText.Of(visual.dailyChallengeGlyphsScoreLocEvent));
                    Score(Loc.T("icon.kwillings"), GameText.Of(visual.dailyChallengeKwillingsScoreLocEvent));
                    Score(Loc.T("icon.hp"), GameText.Of(visual.dailyChallengeHpScoreLocEvent));
                }
                DailyScores(state.Tree, GameText.Key(visual.dailyDescriptionKey), lines);
            }
            var accolades = Row(state.Tree, "accolades", Loc.T("endrun.accolades"));
            var owners = new List<EntityHandle>();
            var players = new Dictionary<EntityHandle, (string name, List<Message> lines)>();
            int personalBests = 0, teamBests = 0;
            // Match native entry/UI indices; never retain the game's pooled entry list.
            int accoladeCount = Math.Min(visual.superlativeUIs.Count, Math.Max(1, superlativeEndRunEntries.Count));
            for (int index = 0; index < accoladeCount; index++)
            {
                var accolade = visual.superlativeUIs[index];
                if (accolade == null || !accolade.gameObject.activeSelf) continue;
                if (superlativeEndRunEntries.Count > 0 && accolade.fullDisplayContainer.activeSelf)
                {
                    var entry = superlativeEndRunEntries[index];
                    if (entry.accoladeType == SuperlativeUI.AccoladeType.PersonalBest) personalBests++; else teamBests++;
                    if (!players.TryGetValue(entry.entityHandle, out var player))
                    {
                        players.Add(entry.entityHandle, player = (GameText.Of(accolade.playerNameLabel), new List<Message>()));
                        owners.Add(entry.entityHandle);
                    }
                    player.lines.Add(Message.Raw(Loc.T("endrun.accolade", new
                    {
                        accolade = GameText.Of(accolade.accoladeLocEvent), explanation = GameText.Of(accolade.explainerLocEvent),
                    })));
                }
                else accolades.Description = GameText.Of(accolade.noRecordLocEvent);
            }
            for (int index = 0; index < owners.Count; index++)
            {
                var player = players[owners[index]];
                var lines = new List<Message> { Message.Raw(Loc.T("endrun.accolade_player", new { name = player.name })) };
                lines.AddRange(player.lines);
                Row(accolades, "player:" + index, Message.Join("\n", lines.ToArray()).Resolve());
            }
            accolades.Label = Message.Join("\n", Message.Raw(Loc.T("endrun.accolades")),
                Message.Raw(personalBests > 0 ? Loc.T("endrun.personal_bests", new { count = personalBests }) : ""),
                Message.Raw(teamBests > 0 ? Loc.T("endrun.team_bests", new { count = teamBests }) : "")).Resolve();
            // SetPlayerPreview supplies each player after Set; the party summary reads them live.
            var party = state.Party = new List<EntityHandle>();
            Row(state.Tree, "party", Loc.T("endrun.party")).Description = new Dynamic<string>(() => LivePartyBuild.Read(() =>
                Message.Join("\n", party.Where(LivePartyBuild.Valid).Select(owner => Message.Raw(Loc.T("endrun.party_member", new
                {
                    name = TextUtil.StripRichText(LivePartyBuild.World.GetUnitCombatDBRo().GetDisplayName(owner)),
                    aspect = GameText.Key(LivePartyBuild.Aspect(owner)?.NameKey),
                }))).ToArray()).Resolve()));
            Action(state.Root, visual, state, "continue", visual.hubButton, () => GameText.DialogOption("Continue"), leaves: true);
            Action(state.Root, visual, state, "emotes", visual.emoteButton, () => GameText.UI("UI_MenuBar_EmoteTitle"));
            state.Root.BindGameAction("OpenEmotes", e => { e.Prevent(); Guard(() => GameButtons.Click(visual.emoteButton)); },
                "emotes.open", e => Ready(visual, state) && visual.emoteButton.CanBeActivated());
        });

        // Native Set fills the results before SetPlayerPreview identifies each player, local player first.
        [HarmonyPostfix, HarmonyPatch(typeof(EndRunScreenVisual), nameof(EndRunScreenVisual.SetPlayerPreview))]
        private static void Player(EndRunScreenVisual __instance, EntityHandle playerHandle, string playerName, int locationIndex) => Guard(() =>
        {
            if (!Open.TryGetValue(__instance, out var state) || state.Tree == null || state.Party == null) return;
            var party = state.Tree.Children.FirstOrDefault(w => w.Id == state.Tree.Id + ":party") as TreeItem;
            if (party == null) return;
            if (!state.Party.Contains(playerHandle)) state.Party.Add(playerHandle);
            string id = $"{locationIndex}";
            var row = party.Children.FirstOrDefault(w => w.Id == party.Id + ":" + id) as TreeItem;
            string name = TextUtil.StripRichText(playerName.Trim());
            string label = locationIndex == 0 ? Loc.T("endrun.you", new { name }) : name;
            if (row == null) row = Row(party, id, label);
            else row.Label = label;
            // Same live tooltip and build details as the game view's party tree.
            var owner = playerHandle;
            row.Description = new Dynamic<string>(() => PartyHud.MemberDescription(owner));
            LivePartyBuild.Refresh(row, () => owner);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        {
            if (Open.TryGetValue(__instance, out var state)) { Remove(state); Open.Remove(__instance); }
        });
    }
}
