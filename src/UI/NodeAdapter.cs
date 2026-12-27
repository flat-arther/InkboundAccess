global using NodeUI;
global using InkboundAccess.UI;
global using Key = UnityEngine.InputSystem.Key;
using System.Linq;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using UnityEngine;
using UnityEngine.InputSystem;

namespace InkboundAccess.UI
{
    internal static class NodeAdapter
    {
        internal static void Initialize()
        {
            var services = Host.Default;
            services.ConnectInput = manager => manager.Keyboard().StartAdapter();
            static string Resource(string key) => key.StartsWith("search.", System.StringComparison.Ordinal)
                ? "modsettings.search_" + key.Substring(7) : key;
            services.Translate = (key, args) => Loc.Has(Resource(key))
                ? Message.Localized(Loc.Table, Resource(key), args.Length == 0 ? null :
                    args.ToDictionary(a => a.Name, a => Message.Raw(a.Value?.ToString() ?? ""))).Resolve()
                : NodeUI.English.Format(key, args);
            services.Has = key => Loc.Has(Resource(key));
            services.Say = ScreenReader.Say;
            KeyboardHost.Silence = ScreenReader.Silence;
            services.Play = cue => Plugin.Audio?.Play(cue);
            services.LogError = text => Plugin.Log.LogError(text);
            services.LogWarning = text => Plugin.Log.LogWarning(text);
            services.LogDebug = text => Plugin.Log.LogDebug(text);
            services.Trace = ModLog.Trace;
            services.TraceEnabled = () => ModLog.Tracing;
            services.DebugEnabled = () => ModLog.Debugging;
            KeyboardHost.KeyName = key => Keyboard.current?[key]?.displayName;
            services.ReadClipboard = () => GUIUtility.systemCopyBuffer;
            services.WriteClipboard = text => GUIUtility.systemCopyBuffer = text;
            services.SimpleTrees = () => UIPreferences.SimpleTrees?.Value;
            services.TreeLevelEdges = () => UIPreferences.TreeLevelEdges?.Value;
            services.TreeCounts = () => UIPreferences.TreeCounts?.Value;
            services.FocusTabs = () => UIPreferences.FocusTabs?.Value;
            services.ReviewLength = () => UIPreferences.ReviewLength;
            services.Allows = (element, role) => UIPreferences.Allows(element, role == "item" ? "tree_item" : role);
            KeyboardHost.GetGameBindings = ModInput.GetGameBindings;
            services.Attach = manager => new Buffers.ReviewBuffers(manager);
            KeyboardHost.SubscribeInput = handler => ModInput.Input.Subscribe(handler);
            services.SubscribeText = handler => ModInput.CharInput.Subscribe(handler);
            KeyboardHost.SubscribeReset = handler => ModInput.Reset.Subscribe(_ => handler());
            services.SetImeTarget = ModInput.SetImeTarget;
        }
    }
}
