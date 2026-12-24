using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using System;
using HarmonyLib;
using ShinyShoe;
using ShinyShoe.EcsEventSystem;
using InkboundAccess.Input;
using InkboundAccess.Exploration;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    /// <summary>
    /// The bottom root of the queue: a transparent panel holding the <see cref="UI.Widgets.GameView"/>. Screens
    /// add HUD regions to it with <see cref="Root"/>.AddChild. Mounted only during gameplay.
    /// </summary>
    [HarmonyPatch]
    public static class GameViewScreen
    {
        public static Panel Root { get; private set; }
        public static GameView View { get; private set; }

        public static void Initialize(UIManager manager)
        {
            Root = new Panel("gameview")
            {
                Transparent = true,
                Layer = float.NegativeInfinity,
            };
            Root.Bind(new InputBinding
            {
                Id = "OpenPause", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "pause.open", When = e => WorldModel.Available,
                Action = e =>
                {
                    e.Prevent();
                    try { WorldModel.Application.EventSystemState.AddEvent(EventOpenPauseScreen.Create()); }
                    catch (Exception error) { Plugin.Log.LogError($"[PauseScreen] Open: {error}"); }
                },
            });
            View = Root.AddChild(new GameView("gameview:view")
            {
                Enabled = new Dynamic<bool>(() => !UpgradeDraftScreen.BlocksWorldInput && !BindingSwapScreen.BlocksWorldInput
                    && !EquipmentSwapScreen.BlocksWorldInput && !SeaBreachScreen.BlocksWorldInput && !LogbookScreen.BlocksWorldInput
                    && !StatDetailsScreen.BlocksWorldInput && !EmoteScreen.BlocksWorldInput
                    && !CosmeticsScreen.BlocksWorldInput && !StoreScreen.BlocksWorldInput),
            });
            EquipmentHud.Initialize();
            PartyHud.Initialize();
            LogbookScreen.Initialize();
            StatDetailsScreen.Initialize();
            ChatScreen.Initialize();
            HudMenu.Initialize();
        }

        internal static void SetGameState(GameState state)
        {
            Plugin.Log?.LogInfo($"[game] State {state}");
            if (Root == null || UIManager.Instance == null) return;
            if (state == GameState.World)
            {
                if (Root.Manager == null) UIManager.Instance.Add(Root, announce: false);
                ScreenLifecycle.Schedule(EquipmentHud.Refresh);
                ScreenLifecycle.Schedule(PartyHud.Refresh);
            }
            else if (state != GameState.WorldTransitionIn && state != GameState.WorldTransitionOut)
            {
                if (Root.Manager != null) Root.Manager.Remove(Root.Id, announce: false);
                EquipmentHud.Reset();
                PartyHud.Reset();
                QuestMarkers.Clear();
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GameFsmSystem), "SetNewGameSate")]
        private static void Changed(GameFsmSystem.Components comps)
        {
            try { SetGameState(comps.gameFsm.GetGameState()); }
            catch (Exception e) { Plugin.Log.LogError($"[GameViewScreen] {e}"); }
        }
    }
}
