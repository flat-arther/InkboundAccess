using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using ShinyShoe;

namespace InkboundAccess.Screens
{
    /// <summary>Refresh accessible content only after the corresponding native data operation.</summary>
    [HarmonyPatch]
    internal static class ScreenUpdates
    {
        private sealed class Rule
        {
            internal Type Type; internal Action Update; internal string[] Methods;
            internal Rule(Type type, Action update, params string[] methods)
            { Type = type; Update = update; Methods = methods; }
        }
        private static readonly Rule[] Rules =
        {
            new Rule(typeof(MainMenuScreenVisual), MainMenuScreen.Sync, "Initialize", "ShowNameField", "DeactivateInputField", "CloseResumeRunUI", "InnerOnPlayerButtonSelected", "OnExitedResumeRunUI"),
            new Rule(typeof(ResumeRunUI), MainMenuScreen.Sync, "Set"),
            new Rule(typeof(ClassSelectScreenVisual), ClassSelectScreen.Sync, "Redraw"),
            new Rule(typeof(CharacterCustomizationScreenVisual), AppearanceScreen.NativeRefresh, "SetSkinColor", "SetHair", "SetHairMainColor", "SetHairAccentColor", "SetFaceDecals", "SetPlayerDisplayName", "SetIsInHub", "SetPanel"),
            new Rule(typeof(ChatScreenVisual), ChatScreen.Tick, "SetVisualMode", "SetCurrentChatMode", "SetOverrideVisible", "SetLocked", "SetChatIsAvailable", "AddIncomingChatMessage", "ClearAllChat"),
            new Rule(typeof(FeedbackScreenVisual), FeedbackScreen.Tick, "Clear"),
            new Rule(typeof(LogbookScreenVisual), LogbookScreen.Tick, "SetQuestsWrapper", "SetSeasonWrapper", "SetSuperlativesWrapper", "SetCollectionsWrapper", "SetNextTab", "SetTabActive", "SetLeaderboardEntries", "SetLeaderboardErrorState"),
            new Rule(typeof(CollectionInnerAreaUI), LogbookScreen.CollectionRefreshed, "RenderCurrentPage"),
            new Rule(typeof(CosmeticsScreenVisual), CosmeticsScreen.Tick, "Set", "SetLocked", "UpdateDisplayItems"),
            new Rule(typeof(MenuBarScreenVisual), CosmeticsScreen.MenuChanged, "SetLocked", "SetCanReadInputs"),
            new Rule(typeof(EmotePlayScreenVisual), EmoteScreen.Tick, "Set", "Clear", "SetLocked"),
            new Rule(typeof(StoreScreenVisual), StoreScreen.DataChanged, "RefreshItems", "SetPremiumCurrency", "SetCosmeticSets"),
            new Rule(typeof(StoreBuyItemScreenVisual), StoreScreen.DataChanged, "Set", "SetLocked"),
            new Rule(typeof(TrinketsScreenVisual), TrinketsScreen.Tick, "SetSrcList", "Set", "OnUpdateFilterType"),
            new Rule(typeof(PartyInviteScreenVisual), PartyMenus.Tick, "SetFriendsArea", "SetPartiesArea", "SetTab", "SetFriendsSpinnerVisible"),
            new Rule(typeof(FriendsInnerAreaUI), PartyMenus.Tick, "Set", "SetSpinnerVisible", "AllowFriendsRefresh"),
            new Rule(typeof(PartyScreenVisual), PartyHud.Refresh, "SetPartyMemberData"),
            new Rule(typeof(PartyScreenVisual), PartyMenus.Tick, "SetPartyMemberData"),
            // UpdateAbilities runs every frame; UpdatePile runs only after the
            // native content hash changes. Keep the refresh inside that gate.
            new Rule(typeof(AbilityHandScreenVisual), EquipmentHud.Refresh, "UpdatePile", "SetSwapInteractionType", "SetLocked"),
            new Rule(typeof(InventoryHandScreenVisual), EquipmentHud.Refresh, "SetItem", "SetSwapInteractionType", "SetForVestigeAction"),
            new Rule(typeof(InventoryHandScreenVisual), EquipmentSwapScreen.Tick, "SetItem", "SetSwapInteractionType", "SetForVestigeAction"),
            new Rule(typeof(SeaBreachScreenVisual), SeaBreachScreen.Tick, "Set", "UpdateDescription", "SetLocked", "SetContainerActive"),
            new Rule(typeof(RunDetailsScreenVisual), RunConfigScreen.Tick, "SetRankedRun", "SetRankChoiceOptions"),
            new Rule(typeof(DailyChallengeDetailsScreenVisual), DailyChallengeDetailsScreen.Tick, "SetDailyChallenge", "Clear"),
            new Rule(typeof(UpgradeDraftScreenVisual), UpgradeDraftScreen.Tick, "Set", "SetLocked", "UpdatePurchasedState", "SetContainerActive"),
            // Native resets this area only when its hash of currency, inventory and status effects changes.
            new Rule(typeof(InventoryHandScreenVisual), UpgradeDraftScreen.RefreshAvailability, "ResetInventoryArea"),
            new Rule(typeof(SwapScreenVisual), BindingSwapScreen.Tick, "Set", "SetLocked", "Clear"),
            new Rule(typeof(SwapScreenVisual), EquipmentSwapScreen.Tick, "Set", "SetLocked", "Clear"),
            new Rule(typeof(EndRunScreenVisual), EndRunScreen.Tick, "Set", "SetPlayerPreview"),
            new Rule(typeof(OfflineModalScreenVisual), OfflineModalScreen.Sync, "PopulateAvailableRegionsDropdown"),
            new Rule(typeof(NpcDialogueScreenVisual), NpcDialogueScreen.Tick, "Set"),
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            return Rules.SelectMany(rule => AccessTools.GetDeclaredMethods(rule.Type)
                .Where(method => rule.Methods.Any(name => name == method.Name))).Distinct();
        }

        [HarmonyPostfix]
        private static void Updated(object __instance, MethodBase __originalMethod)
        {
            try
            {
                foreach (var rule in Rules)
                    if (rule.Type == __originalMethod.DeclaringType && rule.Methods.Any(name => name == __originalMethod.Name))
                        ScreenLifecycle.Schedule(rule.Update);
                if (__instance is BaseScreenVisual visual)
                {
                    string name = __originalMethod.Name;
                    if (name == "SetLocked" || name == "SetContainerActive" || name == "SetVisualMode"
                        || name == "SetOverrideVisible")
                        ScreenLifecycle.Notify(visual);
                    else ScreenLifecycle.ContentChanged(visual);
                }
            }
            catch (Exception e) { Plugin.Log.LogError($"[screen-update] {e}"); }
        }

        internal static void NativeChanged(BaseScreenVisual visual)
        {
            foreach (var rule in Rules)
                if (rule.Type.IsInstanceOfType(visual))
                    ScreenLifecycle.Schedule(visual is StoreScreenVisual || visual is StoreBuyItemScreenVisual
                        ? (Action)StoreScreen.Tick : rule.Update);
            if (visual is FeedbackScreenVisual) ScreenLifecycle.Schedule(FeedbackScreen.Tick);
            if (visual is UnlockNotificationScreenVisual) ScreenLifecycle.Schedule(NotificationScreens.Tick);
        }
    }
}
