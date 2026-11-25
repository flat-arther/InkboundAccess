// Exercise the actual input adapter with native state and preview readiness controlled independently.
using System;
using System.Collections.Generic;
using System.Reflection;
using InkboundAccess.Combat;
using InkboundAccess.Exploration;
using ShinyShoe;

internal static class PendingCastChecks
{
    private static int _checks;
    private static readonly MethodInfo Begin = typeof(CursorTargeting).GetMethod("Begin", BindingFlags.NonPublic | BindingFlags.Static);
    private static void Check(bool condition)
    {
        if (!condition) throw new Exception("Pending cast check " + (_checks + 1) + " failed");
        _checks++;
    }
    private static TargetingSystem.Components Reset()
    {
        CursorTargeting.CancelPending();
        NavigationCursor.Active = true;
        NavigationCursor.Messages.Clear();
        BindingAvailability.Reason = null;
        BindingPreview.Ready = true;
        BindingPreview.Warning = null;
        BindingPreview.Aim = 0;
        InkboundAccess.Screens.ModTutorialScreen.Blocked = false;
        return new TargetingSystem.Components();
    }
    private static void Tick(TargetingSystem.Components comps) => Begin.Invoke(null, new object[] { comps });
    private static void Queue(TargetingSystem.Components comps)
    {
        comps.targeting.IsTargetingFinalizeLocked = true;
        CursorTargeting.Confirm(); Tick(comps);
        Check(!comps.targeting.ForceClickNextUpdate);
        Check(NavigationCursor.Messages.Count == 1 && NavigationCursor.Messages[0] == "binding.cast_queued");
    }
    public static void Main()
    {
        var comps = Reset(); Queue(comps);
        Tick(comps); Check(NavigationCursor.Messages.Count == 1);
        comps.targeting.IsTargetingFinalizeLocked = false;
        BindingPreview.Ready = false;
        Tick(comps); Check(!comps.targeting.ForceClickNextUpdate);
        BindingPreview.Ready = true;
        Tick(comps); Check(comps.targeting.ForceClickNextUpdate);
        comps.targeting.ForceClickNextUpdate = false;
        Tick(comps); Check(!comps.targeting.ForceClickNextUpdate);

        comps = Reset(); Queue(comps);
        comps.targeting.IsTargetingFinalizeLocked = false;
        BindingPreview.Warning = "damage";
        Tick(comps);
        Check(!comps.targeting.ForceClickNextUpdate && NavigationCursor.Messages[^1] == "binding.cast_warning");
        Tick(comps); Check(!comps.targeting.ForceClickNextUpdate);
        CursorTargeting.Confirm(); Tick(comps); Check(comps.targeting.ForceClickNextUpdate);

        foreach (string cancellation in new[] { "aim", "focus", "clear", "eligibility", "tutorial", "target", "binding" })
        {
            comps = Reset(); Queue(comps);
            switch (cancellation)
            {
                case "aim": BindingPreview.Aim++; break;
                case "focus": NavigationCursor.Active = false; break;
                case "clear": CursorTargeting.CancelPending(); break;
                case "eligibility": BindingAvailability.Reason = "turn ended"; break;
                case "tutorial": InkboundAccess.Screens.ModTutorialScreen.Blocked = true; break;
                case "target": comps.targeting.TargetIsValid = false; break;
                case "binding": typeof(CursorTargeting).GetMethod("Activated", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null); break;
            }
            comps.targeting.IsTargetingFinalizeLocked = false;
            Tick(comps); Check(!comps.targeting.ForceClickNextUpdate);
            NavigationCursor.Active = true; BindingAvailability.Reason = null;
            InkboundAccess.Screens.ModTutorialScreen.Blocked = false;
            comps.targeting.TargetIsValid = true;
            Tick(comps); Check(!comps.targeting.ForceClickNextUpdate);
        }
        comps = Reset(); CursorTargeting.Confirm(); Tick(comps);
        Check(comps.targeting.ForceClickNextUpdate);
        Console.WriteLine($"Passed {_checks} pending cast checks.");
    }
}

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class HarmonyPatch : Attribute { public HarmonyPatch() { } public HarmonyPatch(Type type, string method) { } }
    public class HarmonyPrefix : Attribute { }
    public class HarmonyPostfix : Attribute { }
    public class HarmonyFinalizer : Attribute { }
}
namespace FixedPointy { public struct FixVec2 { } }
namespace ShinyShoe.Ares { }
namespace ShinyShoe
{
    public class TargetingSystem
    {
        public class State
        {
            public bool IsTargeting = true, TargetIsValid = true, IsTargetingFinalizeLocked, ForceClickNextUpdate;
            public int AbilityHandle;
            public void Clear() { }
        }
        public class InputState { public bool IsUsingGamepad; }
        public class Components { public State targeting = new State(); public InputState input = new InputState(); }
    }
    public class WorldStatePhysics
    {
        public void GetPointerPositionInWorld() { }
        public void IsPointerOverUI() { }
    }
}
namespace InkboundAccess
{
    public static class Plugin { public static class Log { public static void LogError(string text) => throw new Exception(text); } }
}
namespace InkboundAccess.Localization
{
    public static class Loc { public static string T(string key, object args = null) => key; }
}
namespace InkboundAccess.Exploration
{
    public static class NavigationCursor
    {
        public static bool Active;
        public static FixedPointy.FixVec2 Position;
        public static List<string> Messages = new List<string>();
        public static void Announce(string text) => Messages.Add(text);
    }
}
namespace InkboundAccess.Screens
{
    public static class ModTutorialScreen { public static bool Blocked; public static bool BlockCommit() => Blocked; }
}
namespace InkboundAccess.Combat
{
    public static class BindingAvailability
    {
        public static string Reason;
        public static string Failure(int ability) => Reason;
        public static string NamedFailure(int ability, string reason) => reason;
    }
    public static class BindingPreview
    {
        public static bool Ready;
        public static string Warning;
        public static int Aim;
        public static bool TryCastWarning(out string warning) { warning = Warning; return Ready; }
        public static Func<bool> CaptureAim() { int aim = Aim; return () => aim == Aim; }
        public static string TargetFailure() => "invalid target";
    }
}
