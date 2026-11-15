using InkboundAccess.Buffers;
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.EcsEventSystem;
using UnityEngine.InputSystem;
using Button = InkboundAccess.UI.Widgets.Button;
using GameScreen = ShinyShoe.NpcDialogueScreen;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    /// <summary>Persistent conversation list and quest dialog; line changes only update text and focus.</summary>
    [HarmonyPatch]
    public static class NpcDialogueScreen
    {
        private sealed class Conversation
        {
            public Dialog Dialog;
            public ListWidget List;
            public StaticText Line, Body;
            public Button Advance, Accept, TurnIn;
            public bool Dirty, Voiced, Usable, Pending;
            public string Title;
        }

        private static readonly Dictionary<NpcDialogueScreenVisual, Conversation> Open = new Dictionary<NpcDialogueScreenVisual, Conversation>();
        private static int _nextId;
        private static int _voiceScope;
        private static bool _voicePlayed;

        private static bool Usable(NpcDialogueScreenVisual visual) =>
            visual != null && visual.IsVisible() && visual.IsInteractable();

        private static bool Quest(NpcDialogueScreenVisual visual) => visual.DialogueType.IsQuest();

        private static void Build(NpcDialogueScreenVisual visual, Conversation state)
        {
            string id = "conversation:" + ++_nextId;
            state.Line = new StaticText(id + ":line")
            {
                Label = new Dynamic<string>(() => Line(visual, false)),
            };
            state.Advance = ActionButton(id + ":advance", visual, state, visual.advanceButton, "conversation.advance");
            state.List = new ListWidget(id + ":list") { Layer = 70, TrapInput = true, Hidden = true };
            state.List.Add(state.Line);
            state.List.Add(state.Advance);
            state.List.Bind(new InputBinding
            {
                Id = "Advance", Key = Key.Enter, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.activate",
                Action = e =>
                {
                    // The focused button handles its own Enter. From the text, use that same activation
                    // path, including its deferred callback, so one initial key press advances exactly once.
                    if (state.Advance.HasFocus) return;
                    e.Prevent();
                    state.Advance.Activate(e);
                },
            });
            state.Body = new StaticText(id + ":body")
            {
                Label = new Dynamic<string>(() => Line(visual, true)),
            };
            var content = new List<Widget> { state.Body };
            content.Add(new StaticText(id + ":rewards")
            {
                Label = new Dynamic<string>(() => GameText.Of(visual.questRewardsHeaderLabel)),
                Hidden = new Dynamic<bool>(() => !Quest(visual) || visual.isDazzle),
            });
            var rewards = visual.questRewards.GetRewardItems();
            for (int i = 0; i < rewards.Count; i++)
            {
                var reward = rewards[i];
                content.Add(new StaticText(id + ":reward:" + i)
                {
                    Label = new Dynamic<string>(() => Reward(reward)),
                    Hidden = new Dynamic<bool>(() => !Quest(visual) || visual.isDazzle || reward == null || !reward.gameObject.activeInHierarchy),
                });
                ItemBufferSources.Inventory(content[content.Count - 1], () => reward);
            }
            state.Accept = ActionButton(id + ":accept", visual, state, visual.questAcceptButton, "conversation.accept");
            state.TurnIn = ActionButton(id + ":turnin", visual, state, visual.questTurnInButton, "conversation.turn_in");
            state.Dialog = Dialog.Make(id,
                new Dynamic<string>(() => GameText.Of(visual.questTitleLabelLocEvent)),
                content, new[] { state.Accept, state.TurnIn });
            ScreenLifecycle.Track(visual, state.List);
            ScreenLifecycle.Track(visual, state.Dialog);
            state.Dialog.Layer = 70;
            state.Dialog.Hidden = true;
            state.Dialog.OnCancel.Subscribe(e => { if (e.When == EventWhen.Before) e.Prevent(); });
        }

        private static string Line(NpcDialogueScreenVisual visual, bool quest)
        {
            if (visual.isDazzle) return Loc.T("conversation.waiting");
            string text = GameText.Of(quest ? visual.questBodyLabelLocEvent : visual.dialogueBodyLabelLocEvent);
            string speaker = GameText.Of(visual.speakerTitleLabelLocEvent);
            return speaker == "" || text == "" ? text : Loc.T("conversation.line", new { speaker, text });
        }

        private static Button ActionButton(string id, NpcDialogueScreenVisual visual, Conversation state, GameUIButton gameButton, string fallback)
        {
            var button = new Button(id, () => Guard("Activate", () =>
            {
                if (!Usable(visual) || visual.isDazzle || state.Pending || !Open.ContainsKey(visual)) return;
                state.Pending = GameButtons.Click(gameButton);
            }))
            {
                Label = new Dynamic<string>(() =>
                {
                    string label = GameText.Label(gameButton);
                    return label != "" ? label : Loc.T(fallback);
                }),
            }.Mirror(gameButton);
            button.Enabled = new Dynamic<bool>(() => !visual.isDazzle && !state.Pending && gameButton != null && gameButton.CanBeActivated());
            return button;
        }

        private static string Reward(InventoryItemUI reward)
        {
            if (reward == null) return "";
            if (reward.HoverItemValueType != HoverItemValueType.None)
                return Loc.T("conversation.reward_value", new { amount = reward.HoverItemValue,
                    name = Loc.T("conversation.currency." + reward.HoverItemValueType) });
            string key = reward.AbilityData?.NameKey ?? reward.CosmeticData?.NameKey ?? reward.ItemData?.NameKey;
            string name = GameText.Key(key);
            string quantity = reward.valueLabelLocEvent != null && reward.valueLabelLocEvent.gameObject.activeSelf
                ? GameText.Of(reward.valueLabelLocEvent) : "";
            return quantity == "" ? name : Loc.T("conversation.reward_value", new { amount = quantity, name });
        }

        // Called after game updates, before the UI's deferred focus announcements. Several Set calls in one
        // frame collapse into one focus change. Labels read the latest game text without refreshing or
        // replacing widgets; both roots and all their children survive mode changes.
        internal static void Tick()
        {
            if (Open.Count == 0) return;
            foreach (var pair in new List<KeyValuePair<NpcDialogueScreenVisual, Conversation>>(Open))
                Guard("Sync", () => Sync(pair.Key, pair.Value));
        }

        private static void Sync(NpcDialogueScreenVisual visual, Conversation state)
        {
            if (visual == null) { Close(visual); return; }
            var manager = UIManager.Instance;
            if (manager == null) return;
            bool usable = Usable(visual);
            if (!state.Dirty && state.Usable == usable) return;
            if (state.Dialog == null) Build(visual, state);
            bool focus = state.Dirty || !state.Usable;
            state.Usable = usable;
            manager.Batch(() =>
            {
                var action = visual.DialogueType.IsQuestComplete() ? state.TurnIn : state.Accept;
                state.Dialog.SetDefaultActionWidget(visual.isDazzle ? null : action);
                if (state.List.Manager == null) manager.Add(state.List);
                if (state.Dialog.Manager == null) manager.Add(state.Dialog);
                // Only visibility changes notify the focus manager. Ordinary line changes need no Refresh.
                state.List.Hidden = !usable || Quest(visual);
                state.Dialog.Hidden = !usable || !Quest(visual);
                if (usable && focus)
                {
                    Widget target = Quest(visual) ? state.Body :
                        !visual.isDazzle && state.Voiced ? (Widget)state.Advance : state.Line;
                    // Silent lines must announce their changed text even when the text retains focus.
                    // A voiced line leaves an already-focused Advance button alone.
                    if (target != state.Advance || !state.Advance.HasFocus) target.Focus();
                }
            });
            string title = state.Dialog.GetLabel();
            if (usable && focus && state.Title != title && manager.FocusedWidget?.Root == state.Dialog)
                manager.Refocus(state.Dialog);
            state.Title = title;
            state.Dirty = false;
        }

        private static void Close(NpcDialogueScreenVisual visual)
        {
            if (!Open.TryGetValue(visual, out var state)) return;
            Open.Remove(visual);
            if (state.List != null && !state.List.Destroyed) state.List.RemoveFromParent(destroy: true);
            if (state.Dialog != null && !state.Dialog.Destroyed) state.Dialog.RemoveFromParent(destroy: true);
        }

        private static void Guard(string operation, Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[NpcDialogueScreen] {operation}: {e}"); }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NpcDialogueScreenVisual), nameof(NpcDialogueScreenVisual.Set))]
        private static void SetPostfix(NpcDialogueScreenVisual __instance) => Guard("Set", () =>
        {
            if (!Open.TryGetValue(__instance, out var state)) Open[__instance] = state = new Conversation();
            state.Voiced = _voiceScope > 0 && _voicePlayed;
            state.Pending = false;
            state.Dirty = true;
        });

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NpcDialogueScreenVisual), nameof(NpcDialogueScreenVisual.SetVisible))]
        private static void VisibilityPostfix(NpcDialogueScreenVisual __instance) => Guard("Visibility", () =>
        {
            if (!__instance.IsVisible()) Close(__instance);
        });

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void DestroyPostfix(BaseScreenVisual __instance) => Guard("Destroy", () =>
        {
            if (__instance is NpcDialogueScreenVisual visual) Close(visual);
        });

        [HarmonyPostfix]
        [HarmonyPatch(typeof(GameScreen), "OnRegisterVisual")]
        private static void RegisterPostfix(GameScreen.Components comps) => Guard("Register", () => GameText.Localization = comps.localizationRo);

        // TryGetDialogueVoEvent only constructs a path. PlayVo's result confirms the event exists and a
        // voice instance was created. Scope it to the game methods that display a line, including nesting.
        [HarmonyPatch]
        private static class VoiceScope
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.DeclaredMethod(typeof(GameScreen), "HandleEventOpenNpcDialogueScreen");
                yield return AccessTools.DeclaredMethod(typeof(GameScreen), "MoveInkStoryForward");
            }

            private static void Prefix(out bool __state)
            {
                __state = _voicePlayed;
                _voiceScope++;
                _voicePlayed = false;
            }

            private static Exception Finalizer(Exception __exception, bool __state)
            {
                _voiceScope--;
                _voicePlayed = __state;
                return __exception;
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(AudioSystem.State), nameof(AudioSystem.State.PlayVo), new[] { typeof(string), typeof(AudioSystem.VoType), typeof(UnityEngine.Vector3), typeof(bool) })]
        private static void VoicePostfix(AudioSystem.VoType typeToPlay, bool __result)
        {
            if (_voiceScope > 0 && typeToPlay == AudioSystem.VoType.Dialogue) _voicePlayed = __result;
        }
    }
}
