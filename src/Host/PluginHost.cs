using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using InkboundAccess.Diagnostics;
using UnityEngine;

namespace InkboundAccess
{
    [BepInPlugin(ModGuid, ModName, ModVersion)]
    public sealed class PluginHost : BaseUnityPlugin
    {
        public const string ModGuid = "inkbound.access";
        public const string ModName = "Inkbound Access";
        public const string ModVersion = "0.3.0";

        private void Awake()
        {
            var directory = Path.GetDirectoryName(Info.Location);
            var configPath = Config.ConfigFilePath;
            var metadata = Info.Metadata;
            var log = Logger;
            var loader = new ModuleLoader(directory, () => new ConfigFile(configPath, false, metadata), log);
            try { loader.Start(); }
            catch (Exception error) { log.LogError("[module] " + error); }

            var gameObject = new GameObject("InkboundAccess.HostTicker") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(gameObject);
            gameObject.AddComponent<HostTicker>().Initialize(loader, log);
            DebugBridge.Start(loader, log);
        }
    }
}
