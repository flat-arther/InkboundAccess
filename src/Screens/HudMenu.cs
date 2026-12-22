using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Combat;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.EcsEventSystem;
using UnityEngine.InputSystem;
using Button = InkboundAccess.UI.Widgets.Button;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    [HarmonyPatch]
    internal static class HudMenu
    {
        private static MenuBarScreenVisual _menu;
        private static EndTurnScreenVisual _endTurn;
        private static EndTurnScreen _endTurnScreen;
        private static readonly Dictionary<string, string> NativeMenuNames = new Dictionary<string, string>
        {
            ["stats"] = "StatDetails", ["logbook"] = "Logbook", ["cosmetics"] = "Cosmetics",
            ["store"] = "LevelPassStore", ["emotes"] = "Emote", ["pause"] = "Escape",
        };
        private static ListWidget _list;
        private static bool CanAct => UIManager.Instance?.ActiveRoot == GameViewScreen.Root;
        private static bool MenuReady => _menu != null && _menu.IsVisible() && _menu.canReadInputs && !_menu.isLocked;
        internal static bool CanOpenCosmetics => MenuReady && _menu.cosmeticsButton.CanBeActivated();
        internal static bool CosmeticsAvailable => _menu != null && _menu.IsVisible() && _menu.cosmeticsUnlocked
            && _menu.cosmeticsButton.gameObject.activeInHierarchy;
        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception error) { Plugin.Log.LogError($"[HudMenu] {error}"); }
        }

        internal static void Initialize()
        {
            _list = GameViewScreen.Root.Add(new ListWidget("hudmenu") { Label = new Dynamic<string>(() => GameText.UI("UI_MenuBar_EscapeTitle")) });
            _list.QuickNav(Key.M);
            Native("stats", () => _menu?.statDetailsButton);
            Native("logbook", () => _menu?.logbookButton);
            Native("cosmetics", () => _menu?.cosmeticsButton);
            Native("store", () => _menu?.levelPassStoreButton);
            Native("emotes", () => _menu?.emoteButton);
            Native("pause", () => _menu?.escapeButton);
            _list.Add(new Button("hudmenu:chat", () => Guard(() => { if (CanAct) ChatScreen.Open(false); }))
            {
                Label = new Dynamic<string>(() => GameText.UI("UI_Chat_TabNameDefault_Chat")), Enabled = new Dynamic<bool>(() => ChatScreen.CanOpen),
            });
            _list.Add(new Button("hudmenu:events", () => Guard(() => { if (CanAct) EventLogScreen.Open(); }))
            { Label = new Dynamic<string>(() => Loc.T("log.title")) });
            var end = _list.Add(new Button("hudmenu:endturn", () => Guard(() =>
            {
                ToggleTurn();
            }))
            {
                Label = new Dynamic<string>(() => Loc.T(_endTurn != null && _endTurn.state == EndTurnScreenVisual.EndTurnScreenState.Inactive
                    ? "turn.resume_action" : "hudmenu.endturn")),
                Value = new Dynamic<string>(() => Loc.T(_endTurnScreen != null && _endTurnScreen.hasPendingRequest ? "turn.pending"
                    : _endTurn == null || _endTurn.state == EndTurnScreenVisual.EndTurnScreenState.Locked
                    ? "hudmenu.turn_unavailable" : _endTurn.state == EndTurnScreenVisual.EndTurnScreenState.Active
                    ? "hudmenu.turn_active" : "hudmenu.turn_ended")),
                Enabled = new Dynamic<bool>(() => EndTurnReady),
            });
            end.SetFocusSound(() => { if (_endTurn != null) _endTurn.endTurnButton.PlayHoverAudio(); });
            _list.Bind(new InputBinding { Id = "ReturnToGame", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "hud.return", Action = e => { e.Prevent(); UIManager.Instance.SetFocus(GameViewScreen.View); } });
            RegisterShortcut();
        }

        private static void RegisterShortcut()
        {
            ModInput.RegisterGameAction(new InputBinding { Id = "OpenEmotes", Key = Key.F3, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "emotes.open", When = e => MenuReady && _menu.emoteButton.CanBeActivated(),
                Action = e => { e.Prevent(); Guard(() => GameButtons.Click(_menu.emoteButton)); } });
            GameViewScreen.Root.BindGameAction("OpenEmotes");
            ModInput.RegisterGameAction(new InputBinding { Id = "OpenStore", Key = Key.F4, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "store.open", When = e => MenuReady && _menu.levelPassStoreButton.CanBeActivated(),
                Action = e => { e.Prevent(); Guard(() => GameButtons.Click(_menu.levelPassStoreButton)); } });
            GameViewScreen.Root.BindGameAction("OpenStore");
        }

        private static bool EndTurnReady => _endTurn != null && _endTurn.IsVisible() && _endTurn.IsInteractable()
            && _endTurnScreen != null && !_endTurnScreen.hasPendingRequest
            && _endTurn.state != EndTurnScreenVisual.EndTurnScreenState.Locked && _endTurn.endTurnButton.CanBeActivated();

        internal static bool CanToggleTurn => CanAct && !ModTutorialScreen.EndTurnBlocked && !Exploration.NavigationCursor.Aiming && EndTurnReady;

        internal static void ToggleTurn()
        {
            if (!CanAct) return;
            if (ModTutorialScreen.BlockEndTurn()) return;
            if (_endTurnScreen != null && _endTurnScreen.hasPendingRequest)
                ScreenReader.Say(Loc.T("turn.pending"));
            else if (Exploration.NavigationCursor.Aiming)
                ScreenReader.Say(Loc.T("turn.cancel_aim"));
            else if (EndTurnReady) GameButtons.Click(_endTurn.endTurnButton);
            else ScreenReader.Say(Loc.T("turn.unavailable"));
        }

        private static void Native(string id, Func<GameUIButton> resolve)
        {
            var row = _list.Add(new Button("hudmenu:" + id, () => Guard(() =>
            {
                if (CanAct && MenuReady) GameButtons.Click(resolve());
            }))
            {
                Label = new Dynamic<string>(() => { string label = GameText.Label(resolve()); return label.Length > 0 ? label : GameText.UI("UI_MenuBar_" + NativeMenuNames[id] + "Title"); }),
                Description = new Dynamic<string>(() => GameText.UI("UI_MenuBar_" + NativeMenuNames[id] + "Description")),
                Hidden = new Dynamic<bool>(() => resolve() == null || !resolve().gameObject.activeInHierarchy),
                Enabled = new Dynamic<bool>(() => MenuReady && resolve() != null && resolve().CanBeActivated()),
            });
            row.SetFocusSound(() => { if (resolve() != null) resolve().PlayHoverAudio(); });
        }

        internal static bool OpenCosmetics() => CanOpenCosmetics && GameButtons.Click(_menu.cosmeticsButton);


        internal static void Shutdown() { _list = null; _menu = null; _endTurn = null; _endTurnScreen = null; }

        [HarmonyPostfix, HarmonyPatch(typeof(MenuBarScreen), "OnRegisterVisual")]
        internal static void Register(MenuBarScreenVisual visual) => Guard(() => _menu = visual);
        [HarmonyPostfix, HarmonyPatch(typeof(EndTurnScreen), "OnRegisterVisual")]
        internal static void RegisterEndTurn(EndTurnScreen __instance, EndTurnScreenVisual visual, EndTurnScreen.Components comps) => Guard(() =>
        {
            _endTurn = visual; _endTurnScreen = __instance;
            TurnStatus.Synchronize(comps.worldStateRo, comps.networkRo.LocalEntityHandleInWorld);
        });

        // ScheduleWorldStateChanges can queue the whole round before the native prep waits run.
        [HarmonyPostfix, HarmonyPatch(typeof(EndTurnScreen), "HandleEventOnTurnPhaseAdvanced")]
        private static void TurnDelivered(EventOnTurnPhaseAdvanced ev, EndTurnScreen.Components comps) => Guard(() =>
            TurnStatus.Delivered(ev.WorldStateChange, comps.worldStateRo, comps.networkRo.LocalEntityHandleInWorld));

        [HarmonyPostfix, HarmonyPatch(typeof(EndTurnScreen), "HandleEventScreenWorldSync")]
        private static void SyncTurn(EndTurnScreen.Components comps) => Guard(() =>
        {
            Events.GameEventLog.ClearTurnStartCharges();
            TurnStatus.Synchronize(comps.worldStateRo, comps.networkRo.LocalEntityHandleInWorld);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(EndTurnScreen), "HandleEventOnUnitExitCombat")]
        private static void ExitCombat(EventOnUnitExitCombat ev, EndTurnScreen.Components comps) => Guard(() =>
        {
            if (ev.WorldStateChange.UnitEntityHandle == comps.networkRo.LocalEntityHandleInWorld)
                TurnStatus.Synchronize(comps.worldStateRo, comps.networkRo.LocalEntityHandleInWorld);
        });

        [HarmonyPostfix, HarmonyPatch(typeof(EndTurnScreen), "HandleEndTurnStateRequestFailed")]
        private static void EndFailed(EventOnEndTurnStateRequestFailed ev, EndTurnScreen.Components comps) => Guard(() =>
        {
            if (ev.PlayerEntityHandle == comps.networkRo.LocalEntityHandleInWorld) ScreenReader.Say(Loc.T("turn.end_failed"));
        });

        [HarmonyPostfix, HarmonyPatch(typeof(EndTurnScreen), "HandleEventResumeTurnRequestFailed")]
        private static void ResumeFailed(EventOnResumeTurnStateRequestFailed ev, EndTurnScreen.Components comps) => Guard(() =>
        {
            if (ev.PlayerEntityHandle == comps.networkRo.LocalEntityHandleInWorld) ScreenReader.Say(Loc.T("turn.resume_failed"));
        });
        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        {
            if (ReferenceEquals(__instance, _menu)) _menu = null;
            if (ReferenceEquals(__instance, _endTurn)) { _endTurn = null; _endTurnScreen = null; }
        });
    }
}
