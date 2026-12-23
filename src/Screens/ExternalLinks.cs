using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using ShinyShoe;
using UnityEngine;

namespace InkboundAccess.Screens
{
    [HarmonyPatch]
    internal static class ExternalLinks
    {
        internal const string Patreon = "https://patreon.com/flatarther";
        internal const string Discord = "https://discord.gg/3wrEKr75xA";

        internal static void OpenBrowser(string url)
        {
            Application.OpenURL(url);
            AnnounceBrowser();
        }

        private static void AnnounceBrowser() => Announce("links.browser");
        private static void AnnounceOverlay() => Announce("links.steam_overlay");

        private static void Announce(string key)
        {
            try { ScreenReader.Say(Loc.T(key)); }
            catch (Exception ex) { Plugin.Log.LogError($"[ExternalLinks] {ex}"); }
        }

        // OpenURL is a Unity internal call. Instrument its managed callers, including the
        // generated DLC and verification callbacks, without relying on closure numbers.
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(MainMenuScreenVisual), nameof(MainMenuScreenVisual.ApplyScreenInput));
            foreach (var owner in new[] { typeof(ShinyShoe.MainMenuScreen), typeof(RunSimSystem) })
            foreach (var nested in owner.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            foreach (var method in AccessTools.GetDeclaredMethods(nested))
                if (method.Name.StartsWith("<", StringComparison.Ordinal) && method.GetMethodBody() != null
                    && PatchProcessor.GetOriginalInstructions(method).Any(i => Feedback(i) != null))
                    yield return method;
        }

        private static string Feedback(CodeInstruction instruction)
        {
            if (instruction.opcode != OpCodes.Call || !(instruction.operand is MethodInfo method)) return null;
            if (method.DeclaringType == typeof(Application) && method.Name == nameof(Application.OpenURL))
                return nameof(AnnounceBrowser);
            if (method.DeclaringType?.FullName == "Steamworks.SteamFriends" && method.Name == "OpenWebOverlay")
                return nameof(AnnounceOverlay);
            return null;
        }

        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> AfterOpen(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var instruction in instructions)
            {
                yield return instruction;
                var feedback = Feedback(instruction);
                if (feedback != null)
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(ExternalLinks), feedback));
            }
        }
    }
}
