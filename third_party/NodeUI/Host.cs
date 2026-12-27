#nullable enable
using System;
using System.Collections.Generic;
namespace NodeUI;

public static class Host
{
    public static UIOptions Default { get; } = new();
    public static string T(string key, params (string Name,object? Value)[] args) => Default.T(key,args);
}

public sealed class UIOptions
{
    public Func<string,(string Name,object? Value)[],string> Translate = English.Format;
    public string T(string key, params (string Name,object? Value)[] args) => Translate(key,args);
    public Func<string,bool> Has = English.Text.ContainsKey;
    public Action<string>? Braille;
    public Func<AccessibleNode,string>? FormatBraille;
    public Action<string> Say = _ => {};
    public Action<string> Play = _ => {};
    public Action<string> LogError = _ => {}, LogDebug = _ => {}, LogWarning = _ => {}, Trace = _ => {};
    public Func<bool> DebugEnabled = () => false, TraceEnabled = () => false;
    internal bool Debugging => DebugEnabled();
    internal bool Tracing => TraceEnabled();
    public Func<string> ReadClipboard = () => "";
    public Action<string> WriteClipboard = _ => {};
    public Func<bool?> SimpleTrees = () => null, TreeLevelEdges = () => null,
        TreeCounts = () => null, FocusTabs = () => null;
    public Func<int> ReviewLength = () => 120;
    public Func<SpeechElement,string?,bool> Allows = (_,_) => true;
    public Action<UIManager>? ConnectInput;
    public Func<UIManager,IDisposable?> Attach = _ => null;
    public Func<Action<CharInputEvent>,IDisposable?> SubscribeText = _ => null;
    public Action<Func<string,bool>?> SetImeTarget = _ => {};
}
