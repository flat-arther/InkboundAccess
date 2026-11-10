using HarmonyLib;
using ShinyShoe;

namespace InkboundAccess.Screens
{
    /// <summary>Remove menu transition fades; native scene/data loading still completes normally.</summary>
    [HarmonyPatch]
    internal static class ScreenFades
    {
        // Logbook has its own presentation patch. These are the other native fade overrides;
        // screens inheriting BaseScreen's default already request no transition.
        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.CosmeticsScreen), "GetFadeTransitionParams")]
        private static void Cosmetics(ref LoadingScreen.DisplayParams __result) => __result = default;

        [HarmonyPostfix, HarmonyPatch(typeof(LevelPassStoreScreen), "GetFadeTransitionParams")]
        private static void Store(ref LoadingScreen.DisplayParams __result) => __result = default;

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.EndRunScreen), "GetFadeTransitionParams")]
        private static void Results(ref LoadingScreen.DisplayParams __result) => __result = default;

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.TrinketsScreen), "GetFadeTransitionParams")]
        private static void Trinkets(ref LoadingScreen.DisplayParams __result) => __result = default;

        [HarmonyPostfix, HarmonyPatch(typeof(ShinyShoe.ClassSelectScreen), "GetFadeTransitionParams")]
        private static void Aspects(ref LoadingScreen.DisplayParams __result) => __result = default;

        [HarmonyPostfix, HarmonyPatch(typeof(CharacterCustomizationScreen), "GetFadeTransitionParams")]
        private static void Appearance(ref LoadingScreen.DisplayParams __result) => __result = default;
    }
}
