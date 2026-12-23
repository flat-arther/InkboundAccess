using System;
using System.Linq;
using InkboundAccess.Exploration;
using InkboundAccess.UI;
using ShinyShoe;
using UIAdapter = InkboundAccess.Screens;

namespace InkboundAccess.Diagnostics
{
    internal static class ReloadState
    {
        // Cross-generation state contains only native objects and copied focus keys.
        internal static object Capture(ClientApplicationState app)
        {
            var state = app?.GetGameFsmRo().GetGameState();
            var manager = UIManager.Instance;
            if (state == GameState.MainMenu)
            {
                if (!UIAdapter.MainMenuScreen.CanReload)
                    throw new InvalidOperationException("Close the active title menu dialog before reloading.");
                return CaptureFocus(app, manager);
            }

            if (state != GameState.World || !WorldModel.Available ||
                app.Screens.LoadingQueue.EnumerateTasks().Any() || !app.Screens.LoadingWaits.IsEmpty())
                throw new InvalidOperationException("Wait for the current game transition to finish before reloading.");
            if (app.Targeting.IsTargeting || app.Targeting.QueuedAbilityHandle.IsValid)
                throw new InvalidOperationException("Finish or cancel binding targeting before reloading.");

            string root = manager?.ActiveRoot?.Id;
            if (root != "gameview" && root != "pause" && root != "settings")
                throw new InvalidOperationException("Close the active dialog or panel before reloading.");
            if (root == "gameview" && !UIAdapter.GameViewScreen.View.IsEnabled())
                throw new InvalidOperationException("Finish the active gameplay interaction before reloading.");
            return CaptureFocus(app, manager);
        }

        private static Tuple<ClientApplicationState, string, string> CaptureFocus(ClientApplicationState app, UIManager manager)
        {
            UIAdapter.NotificationScreens.ValidateReload(app);
            return Tuple.Create(app, manager.ActiveRoot?.Id, manager.FocusedWidget?.EffectiveFocusKey);
        }

        internal static void Restore(object state)
        {
            var saved = (Tuple<ClientApplicationState, string, string>)state;
            var app = saved.Item1;
            var gameState = app.GetGameFsmRo().GetGameState();
            WorldModel.Application = app;
            UIAdapter.GameText.Localization = app.GetLocalizationRo();
            UIAdapter.KeywordCatalog.Restore(app);
            var manager = UIManager.Instance;
            manager.Batch(() =>
            {
                var screens = app.Screens;
                for (int i = 0; i < screens.GetNumScreens(); i++)
                    Reattach(screens.GetScreenAtIndex(i), app, gameState);
                UIAdapter.GameViewScreen.SetGameState(gameState);
                UIAdapter.ScreenLifecycle.Tick();
            }, announce: false);

            var root = manager.GetTop();
            if (root != null && root.Id == saved?.Item2)
            {
                var target = root.Walk().FirstOrDefault(widget => widget.EffectiveFocusKey == saved.Item3);
                if (target != null) manager.SetFocus(target, announce: false, exact: true);
            }
        }

        // Use the same adapter entry points as normal registration. The native game has already
        // registered the visual and its callbacks, so only rebuild the mod side.
        private static void Reattach(IScreen screen, ClientApplicationState app, GameState state)
        {
            if (!(screen.GetVisual() is BaseScreenVisual visual) || visual == null) return;
            switch (visual)
            {
                case NotificationScreenVisual notifications:
                    UIAdapter.NotificationScreens.RestoreAfterReload(notifications);
                    break;
                case UnlockNotificationScreenVisual unlocks:
                    UIAdapter.NotificationScreens.RestoreAfterReload(unlocks);
                    break;
                case MainMenuScreenVisual main:
                    UIAdapter.MainMenuScreen.RestoreAfterReload(main);
                    break;
                case SettingsScreenVisual settings:
                    UIAdapter.SettingsScreen.Build(settings, app);
                    break;
                case OfflineModalScreenVisual offline:
                    UIAdapter.OfflineModalScreen.Build(offline, app.GetOfflineModeRo().IsOfflineMode());
                    break;
                case PauseScreenVisual pause:
                    UIAdapter.PauseScreen.Build(pause);
                    break;
                case CodeRedeemScreenVisual redeem:
                    UIAdapter.CodeRedeemScreen.Build(redeem);
                    break;
                case NameChangeScreenVisual name:
                    UIAdapter.NameChangeScreen.Register(name);
                    break;
                case ClassSelectScreenVisual aspects when screen is ClassSelectScreen aspectScreen:
                    UIAdapter.ClassSelectScreen.RegisterPostfix(aspectScreen, aspects, ReadContext<ClassSelectScreen.Components>(app, state));
                    break;
                case CharacterCustomizationScreenVisual appearance when screen is CharacterCustomizationScreen appearanceScreen:
                    UIAdapter.AppearanceScreen.Register(appearanceScreen, appearance, ReadContext<CharacterCustomizationScreen.Components>(app, state));
                    break;
                case WorldScreenVisual world:
                    UIAdapter.CinematicScreen.RegisterPostfix(world);
                    break;
                case AbilityHandScreenVisual hand:
                    UIAdapter.EquipmentHud.BindingsRegistered(hand);
                    UIAdapter.BindingSwapScreen.RegisterHand(hand);
                    break;
                case InventoryHandScreenVisual inventory:
                    UIAdapter.EquipmentHud.InventoryRegistered(inventory);
                    UIAdapter.EquipmentSwapScreen.RegisterHand(inventory);
                    break;
                case PartyScreenVisual party:
                    UIAdapter.PartyHud.Register(party);
                    break;
                case PartyInviteScreenVisual invite:
                    UIAdapter.PartyMenus.RegisterInvite(invite);
                    break;
                case MenuBarScreenVisual menu:
                    UIAdapter.HudMenu.Register(menu);
                    UIAdapter.LogbookScreen.RegisterMenu(menu);
                    UIAdapter.StatDetailsScreen.RegisterMenu(menu);
                    break;
                case EndTurnScreenVisual endTurn when screen is EndTurnScreen endTurnScreen:
                    UIAdapter.HudMenu.RegisterEndTurn(endTurnScreen, endTurn, ReadContext<EndTurnScreen.Components>(app, state));
                    break;
                case SwapScreenVisual swap when screen is SwapScreen swapScreen:
                    var context = ReadContext<SwapScreen.Components>(app, state);
                    UIAdapter.BindingSwapScreen.Register(swapScreen, swap, context);
                    UIAdapter.EquipmentSwapScreen.Register(swapScreen, swap, context);
                    break;
                case UpgradeDraftScreenVisual draft when screen is UpgradeDraftScreen draftScreen:
                    UIAdapter.UpgradeDraftScreen.Register(draftScreen, draft, ReadContext<UpgradeDraftScreen.Components>(app, state));
                    break;
                case ChatScreenVisual chat when screen is ChatScreen chatScreen:
                    UIAdapter.ChatScreen.Register(chatScreen, chat, ReadContext<ChatScreen.Components>(app, state));
                    break;
                case LogbookScreenVisual logbook when screen is LogbookScreen logbookScreen:
                    UIAdapter.LogbookScreen.Register(logbookScreen, logbook, ReadContext<LogbookScreen.Components>(app, state));
                    break;
                case StatDetailsScreenVisual stats when screen is StatDetailsScreen statsScreen:
                    UIAdapter.StatDetailsScreen.Register(statsScreen, stats, ReadContext<StatDetailsScreen.Components>(app, state));
                    break;
                case FeedbackScreenVisual feedback when screen is FeedbackScreen feedbackScreen:
                    UIAdapter.FeedbackScreen.Register(feedbackScreen, feedback);
                    break;
                case CosmeticsScreenVisual cosmetics when screen is CosmeticsScreen cosmeticsScreen:
                    UIAdapter.CosmeticsScreen.Register(cosmeticsScreen, cosmetics, ReadContext<CosmeticsScreen.Components>(app, state));
                    break;
                case TrinketsScreenVisual trinkets when screen is TrinketsScreen trinketsScreen:
                    UIAdapter.TrinketsScreen.Register(trinketsScreen, trinkets, ReadContext<TrinketsScreen.Components>(app, state));
                    break;
                case RunDetailsScreenVisual runDetails:
                    UIAdapter.RunConfigScreen.Register(runDetails);
                    break;
                case DailyChallengeDetailsScreenVisual daily:
                    UIAdapter.DailyChallengeDetailsScreen.Register(daily);
                    break;
                case RunStartScreenVisual runStart:
                    UIAdapter.RunStartScreen.Register(runStart);
                    break;
                case EndRunScreenVisual results when screen is EndRunScreen resultsScreen:
                    UIAdapter.EndRunScreen.Register(resultsScreen, results, ReadContext<EndRunScreen.Components>(app, state));
                    break;
                case SeaBreachScreenVisual breach when screen is SeaBreachScreen breachScreen:
                    UIAdapter.SeaBreachScreen.Register(breachScreen, breach, ReadContext<SeaBreachScreen.Components>(app, state));
                    break;
                case LevelPassStoreScreenVisual storeShell:
                    UIAdapter.StoreScreen.RegisterShell(storeShell);
                    break;
                case StoreScreenVisual store:
                    UIAdapter.StoreScreen.RegisterStore(store, ReadContext<StoreScreen.Components>(app, state));
                    break;
                case StoreBuyItemScreenVisual purchase:
                    UIAdapter.StoreScreen.RegisterBuy(purchase);
                    break;
                case DesyncDialogScreenVisual desync:
                    UIAdapter.DesyncDialogScreen.Register(desync);
                    break;
                case LoginQueueScreenVisual login:
                    UIAdapter.LoginQueueScreen.Register(login);
                    break;
            }
        }

        // Each adapter copies durable game services out of this temporary callback context.
        private static T ReadContext<T>(ClientApplicationState app, GameState state)
            where T : EcsComponents, new()
        {
            var context = new T();
            context.Init(app, state);
            return context;
        }
    }
}
