using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine.InputSystem;

namespace InkboundAccess
{
    public interface IModModule
    {
        void Start(ManualLogSource log, string directory, ConfigFile config, object reloadState);
        void Stop();
        object CaptureReloadState();
        void Update();
        void LateUpdate();
        Dictionary<string, object> Snapshot(bool includeTree);
        object NativeFocus();
        object InspectGui();
        bool IsKeyPressed(Key key);
        void InjectKey(Key key, bool pressed);
        bool InjectText(string text);
    }
}
