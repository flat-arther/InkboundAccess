using System;
using System.Reflection;
using HarmonyLib;

namespace InkboundAccess
{
    /// <summary>The unstripped System.dll omits UnityTLS from its default provider selection.</summary>
    [HarmonyPatch]
    internal static class TlsCompatibility
    {
        // These are internal Mono BCL types, absent from the net472 reference assemblies.
        private static readonly Assembly SystemAssembly = typeof(Uri).Assembly;

        private static MethodBase TargetMethod() => AccessTools.DeclaredMethod(
            SystemAssembly.GetType("Mono.Net.Security.MonoTlsProviderFactory", true),
            "CreateDefaultProviderImpl");

        private static bool Prefix(ref object __result)
        {
            var requested = Environment.GetEnvironmentVariable("MONO_TLS_PROVIDER");
            if (!string.IsNullOrEmpty(requested) && requested != "default" &&
                requested != "legacy" && requested != "unitytls") return true;

            try
            {
                var unityTls = SystemAssembly.GetType("Mono.Unity.UnityTls", true);
                if (!(bool)AccessTools.Property(unityTls, "IsSupported").GetValue(null, null)) return true;
                __result = Activator.CreateInstance(
                    SystemAssembly.GetType("Mono.Unity.UnityTlsProvider", true), true);
                Plugin.Log.LogInfo("[compatibility] Using UnityTLS for managed network connections");
                return false;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[compatibility] UnityTLS selection failed: " + e);
                return true;
            }
        }
    }
}
