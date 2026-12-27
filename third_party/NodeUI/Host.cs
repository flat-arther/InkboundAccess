#nullable enable
using System;
using System.Collections.Generic;
namespace NodeUI;

public static class Host
{
    public static Func<string,(string Name,object? Value)[],string> Translate = English.Format;
    public static string T(string key, params (string Name,object? Value)[] args) => Translate(key,args);
    public static Func<string,bool> Has = English.Text.ContainsKey;
    public static Action<string> Say = _ => {};
    public static Action Silence = () => {};
    public static Action<string> Play = _ => {};
    public static Action<string> LogError = _ => {}, LogDebug = _ => {}, LogWarning = _ => {}, Trace = _ => {};
    public static Func<bool> DebugEnabled = () => false, TraceEnabled = () => false;
    internal static bool Debugging => DebugEnabled();
    internal static bool Tracing => TraceEnabled();
    public static Func<Key,string?> KeyName = _ => null;
    public static Func<string> ReadClipboard = () => "";
    public static Action<string> WriteClipboard = _ => {};
    public static Func<bool?> SimpleTrees = () => null, TreeLevelEdges = () => null,
        TreeCounts = () => null, FocusTabs = () => null;
    public static Func<int> ReviewLength = () => 120;
    public static Func<SpeechElement,string?,bool> Allows = (_,_) => true;
    public static Func<IEnumerable<InputBinding>> GetGameBindings = () => Array.Empty<InputBinding>();
    public static Func<UIManager,IDisposable?> Attach = _ => null;
    public static Func<Action<InputEvent>,IDisposable?> SubscribeInput = _ => null;
    public static Func<Action<CharInputEvent>,IDisposable?> SubscribeText = _ => null;
    public static Func<Action,IDisposable?> SubscribeReset = _ => null;
    public static Action<Func<string,bool>?> SetImeTarget = _ => {};
}
