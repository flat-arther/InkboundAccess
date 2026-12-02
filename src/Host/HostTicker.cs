using System;
using BepInEx.Logging;
using InkboundAccess.Diagnostics;
using UnityEngine;

namespace InkboundAccess
{
    internal sealed class HostTicker : MonoBehaviour
    {
        private ModuleLoader _loader;
        private ManualLogSource _log;
        private bool _shuttingDown;

        internal void Initialize(ModuleLoader loader, ManualLogSource log)
        {
            _loader = loader;
            _log = log;
        }

        private void Update()
        {
            if (_shuttingDown) return;
            Run(DebugBridge.Update);
            Run(() => _loader.Active?.Update());
        }

        private void LateUpdate()
        {
            if (_shuttingDown) return;
            Run(() => _loader.Active?.LateUpdate());
            Run(DebugBridge.Tick);
        }

        private void OnApplicationQuit()
        {
            _shuttingDown = true;
            Run(DebugBridge.Shutdown);
            Run(_loader.Stop);
        }

        private void Run(Action action)
        {
            try { action(); }
            catch (Exception error) { _log.LogError("[host] " + error); }
        }
    }
}
