global using NodeUI;
global using InkboundAccess.UI;
global using Key = UnityEngine.InputSystem.Key;
using System.Linq;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using UnityEngine;
using UnityEngine.InputSystem;
using Services = NodeUI.Host;

namespace InkboundAccess.UI
{
    internal static class NodeAdapter
    {
        internal static void Initialize()
        {
            Services.Translate = (key, args) => Loc.Has(key)
                ? Message.Localized(Loc.Table, key, args.Length == 0 ? null :
                    args.ToDictionary(a => a.Name, a => Message.Raw(a.Value?.ToString() ?? ""))).Resolve()
                : NodeUI.English.Format(key, args);
            Services.Has = Loc.Has;
            Services.Say = ScreenReader.Say;
            Services.Silence = ScreenReader.Silence;
            Services.Play = cue => Plugin.Audio?.Play(cue);
            Services.LogError = text => Plugin.Log.LogError(text);
            Services.LogWarning = text => Plugin.Log.LogWarning(text);
            Services.LogDebug = text => Plugin.Log.LogDebug(text);
            Services.Trace = ModLog.Trace;
            Services.TraceEnabled = () => ModLog.Tracing;
            Services.DebugEnabled = () => ModLog.Debugging;
            Services.KeyName = key => Keyboard.current?[key]?.displayName;
            Services.ReadClipboard = () => GUIUtility.systemCopyBuffer;
            Services.WriteClipboard = text => GUIUtility.systemCopyBuffer = text;
            Services.SimpleTrees = () => UIPreferences.SimpleTrees?.Value;
            Services.TreeLevelEdges = () => UIPreferences.TreeLevelEdges?.Value;
            Services.TreeCounts = () => UIPreferences.TreeCounts?.Value;
            Services.FocusTabs = () => UIPreferences.FocusTabs?.Value;
            Services.ReviewLength = () => UIPreferences.ReviewLength;
            Services.Allows = (element, role) => UIPreferences.Allows(element, role == "item" ? "tree_item" : role);
            Services.GetGameBindings = ModInput.GetGameBindings;
            Services.Attach = manager => new Buffers.ReviewBuffers(manager);
            Services.SubscribeInput = handler => ModInput.Input.Subscribe(handler);
            Services.SubscribeText = handler => ModInput.CharInput.Subscribe(handler);
            Services.SubscribeReset = handler => ModInput.Reset.Subscribe(_ => handler());
            Services.SetImeTarget = ModInput.SetImeTarget;
        }
    }
}
