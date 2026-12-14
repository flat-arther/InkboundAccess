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
    /// <summary>One persistent conversation list; native page changes update text and intended focus.</summary>
    [HarmonyPatch]
    public static class NpcDialogueScreen
    {
        private sealed class Conversation
        {
            public ListWidget List;
            public StaticText Line, Title;
            public Button Advance, Accept, TurnIn;
            public bool Dirty, Voiced, Usable, Pending;
            public string BodyKey, SpeakerId, QuestId;
            public ShinyShoe.Ares.SharedSOs.QuestData QuestData;
            public bool HasPage;
            public NpcDialogueType Type;
            public bool Waiting;
        }

        private static readonly Dictionary<NpcDialogueScreenVisual, Conversation> Open = new Dictionary<NpcDialogueScreenVisual, Conversation>();
        private static int _nextId;
        private static int _voiceScope;
        private static bool _voicePlayed;
        internal static bool CurrentLineVoiced => _voiceScope > 0 && _voicePlayed;

        private static bool Usable(NpcDialogueScreenVisual visual) =>
            visual != null && visual.IsVisible() && visual.IsInteractable();

        private static bool Quest(NpcDialogueScreenVisual visual) => visual.DialogueType.IsQuest();

        private static void Build(NpcDialogueScreenVisual visual, Conversation state)
        {
            string id = "conversation:" + ++_nextId;
            state.List = new ListWidget(id + ":list")
            {
                Layer = 70, TrapInput = true,
                Hidden = new Dynamic<bool>(() => !Usable(visual)),
            };
            state.Line = state.List.Add(new StaticText(id + ":line")
            {
                Label = new Dynamic<string>(() => Line(visual)),
                Hidden = new Dynamic<bool>(() => visual.isDazzle),
            });
            state.Title = state.List.Add(new StaticText(id + ":title")
            {
                Label = new Dynamic<string>(() => GameText.Of(visual.questTitleLabelLocEvent)),
                Description = new Dynamic<string>(() => QuestDescription(state.QuestData)),
                Hidden = new Dynamic<bool>(() => !Quest(visual) || visual.isDazzle),
            });
            state.List.Add(new StaticText(id + ":rewards")
            {
                Label = new Dynamic<string>(() => GameText.Of(visual.questRewardsHeaderLabel)),
                Hidden = new Dynamic<bool>(() => !Quest(visual) || visual.isDazzle),
            });
            var rewards = visual.questRewards.GetRewardItems();
            for (int i = 0; i < rewards.Count; i++)
            {
                var reward = rewards[i];
                var row = state.List.Add(new StaticText(id + ":reward:" + i)
                {
                    Label = new Dynamic<string>(() => Reward(reward)),
                    Hidden = new Dynamic<bool>(() => !Quest(visual) || visual.isDazzle || reward == null || !reward.gameObject.activeInHierarchy),
                });
                ItemBufferSources.Inventory(row, () => reward);
            }
            state.Advance = state.List.Add(ActionButton(id + ":advance", visual, state,
                visual.advanceButton, "conversation.advance", () => visual.DialogueType.IsDialogue()));
            state.Accept = state.List.Add(ActionButton(id + ":accept", visual, state,
                visual.questAcceptButton, "conversation.accept", () => Quest(visual) && !visual.DialogueType.IsQuestComplete()));
            state.TurnIn = state.List.Add(ActionButton(id + ":turnin", visual, state,
                visual.questTurnInButton, "conversation.turn_in", () => visual.DialogueType.IsQuestComplete()));
            // Enter bubbles from content rows. Buttons consume their own Enter, so the
            // same deferred activation path runs exactly once from every row.
            state.List.Bind(new InputBinding
            {
                Id = "Advance", Key = Key.Enter, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.activate",
                Available = () => CurrentAction(visual, state)?.IsEnabled() == true,
                Action = e =>
                {
                    e.Prevent();
                    CurrentAction(visual, state)?.Activate(e);
                },
            });
            state.List.Bind(new InputBinding
            {
                Id = "Cancel", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
                // Escape is only blocked here, so help never lists it.
                Available = () => false,
                Action = e => e.Prevent(),
            });
            ScreenLifecycle.Track(visual, state.List);
        }

        private static Button CurrentAction(NpcDialogueScreenVisual visual, Conversation state) =>
            visual.isDazzle ? null : Quest(visual)
                ? (visual.DialogueType.IsQuestComplete() ? state.TurnIn : state.Accept)
                : visual.DialogueType.IsDialogue() ? state.Advance : null;

        private static string QuestDescription(ShinyShoe.Ares.SharedSOs.QuestData quest)
        {
            if (quest == null) return "";
            var registry = Exploration.WorldModel.Application?.AssetLibrary?.GetQuestRegistry();
            // Logbook's QuestCategoryUI takes the story from the section. A populated
            // key can still localize to empty text, so check the resolved strings.
            if (registry != null && registry.TryGetQuestSetSectionForQuest(quest, out var section))
            {
                string story = GameText.Key(section.DescriptionKey);
                if (!string.IsNullOrWhiteSpace(story)) return story;
            }
            if (registry != null && registry.TryGetQuestSetForQuest(quest, out var set))
            {
                string description = GameText.Key(set.DescriptionKey);
                if (!string.IsNullOrWhiteSpace(description)) return description;
            }
            return GameText.Key(quest.QuestLogDescriptionText);
        }

        private static string Line(NpcDialogueScreenVisual visual)
        {
            string text = GameText.Of(Quest(visual) ? visual.questBodyLabelLocEvent : visual.dialogueBodyLabelLocEvent);
            string speaker = GameText.Of(visual.speakerTitleLabelLocEvent);
            return speaker == "" || text == "" ? text : Loc.T("conversation.line", new { speaker, text });
        }

        private static Button ActionButton(string id, NpcDialogueScreenVisual visual, Conversation state, GameUIButton gameButton, string fallback, Func<bool> applicable)
        {
            var button = new Button(id, () => Guard("Activate", () =>
            {
                if (!Usable(visual) || !applicable() || visual.isDazzle || state.Pending || !Open.ContainsKey(visual)) return;
                state.Pending = GameButtons.Click(gameButton);
            }))
            {
                Label = new Dynamic<string>(() =>
                {
                    string label = GameText.Label(gameButton);
                    // Native captions can stack words for layout ("Turn\nIn").
                    return label != "" ? label.Replace('\n', ' ') : Loc.T(fallback);
                }),
            }.Mirror(gameButton);
            button.Hidden = new Dynamic<bool>(() => !applicable() || visual.isDazzle || gameButton == null || !gameButton.gameObject.activeInHierarchy);
            button.Enabled = new Dynamic<bool>(() => Usable(visual) && applicable() && !visual.isDazzle && !state.Pending && gameButton != null && gameButton.CanBeActivated());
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
        // replacing widgets; the root and its children survive mode changes.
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
            if (state.List == null) Build(visual, state);
            state.Usable = usable;
            FocusPage(manager, state);
            state.Dirty = false;
        }

        private static void FocusPage(UIManager manager, Conversation state)
        {
            // The spinner has no content. Keep the modal list in place until Set supplies a page.
            Widget target = state.Waiting ? (Widget)state.List : state.Type.IsQuest() ? state.Title :
                state.Voiced ? (Widget)state.Advance : state.Line;
            bool announce = target != state.Advance || !state.HasPage;
            state.HasPage |= !state.Waiting;
            manager.Batch(() =>
            {
                if (state.List.Manager == null)
                {
                    manager.PrepareFocus(state.List, target.EffectiveFocusKey);
                    manager.Add(state.List, announce: announce, focusTarget: target);
                }
                else if (state.Dirty)
                {
                    if (manager.GetTop() == state.List)
                    {
                        if (!target.HasFocus) target.Focus(announce: announce);
                        else if (target == state.Line || target == state.Title) manager.Refocus(target);
                    }
                    else manager.PrepareFocus(state.List, target.EffectiveFocusKey);
                }
            });
        }

        private static void Close(NpcDialogueScreenVisual visual)
        {
            if (!Open.TryGetValue(visual, out var state)) return;
            Open.Remove(visual);
            if (state.List != null && !state.List.Destroyed) state.List.RemoveFromParent(destroy: true);
        }

        private static void Guard(string operation, Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[NpcDialogueScreen] {operation}: {e}"); }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NpcDialogueScreenVisual), nameof(NpcDialogueScreenVisual.Set))]
        private static void SetPostfix(NpcDialogueScreenVisual __instance, string bodyTextKey,
            ShinyShoe.Ares.SharedSOs.NpcDialogueData npcData, ShinyShoe.Ares.SharedSOs.QuestData questData) => Guard("Set", () =>
        {
            if (!Open.TryGetValue(__instance, out var state)) Open[__instance] = state = new Conversation();
            bool changed = state.List == null || state.BodyKey != bodyTextKey || state.SpeakerId != npcData?.Guid
                || state.QuestId != questData?.Guid || state.Type != __instance.DialogueType || state.Waiting != __instance.isDazzle;
            if (changed || _voiceScope > 0) state.Voiced = _voiceScope > 0 && _voicePlayed;
            state.BodyKey = bodyTextKey;
            state.SpeakerId = npcData?.Guid;
            state.QuestId = questData?.Guid;
            state.QuestData = questData;
            state.Type = __instance.DialogueType;
            state.Waiting = __instance.isDazzle;
            state.Pending = false;
            state.Dirty |= changed;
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
