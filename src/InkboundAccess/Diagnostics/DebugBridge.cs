using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using InkboundAccess.Input;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace InkboundAccess.Diagnostics
{
    /// <summary>Opt-in local mailbox. All commands and probes execute on Unity's game thread.</summary>
    internal static class DebugBridge
    {
        private static string _directory;
        private static double _nextPoll;
        private static readonly object SpeechLock = new object();
        private static readonly Queue<object> Speech = new Queue<object>();
        private static long _speechSequence;
        private static readonly object LogLock = new object();
        private static readonly Queue<Dictionary<string, object>> Logs = new Queue<Dictionary<string, object>>();
        private static long _logSequence;
        private static BridgeLogListener _logListener;
        private static readonly List<Key> Held = new List<Key>();
        private static double _releaseAt;
        private static int _settleFrame;
        private static string _pendingResponse;

        public static void Start()
        {
            if (Environment.GetEnvironmentVariable("INKBOUND_ACCESS_DEBUG") != "1") return;
            try
            {
                var directory = Path.Combine(Paths.ConfigPath, "InkboundAccess", "debug",
                    Process.GetCurrentProcess().Id + "-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                _directory = directory;
                _logListener = new BridgeLogListener();
                BepInEx.Logging.Logger.Listeners.Add(_logListener);
                Application.logMessageReceivedThreaded += OnUnityLog;
                WriteAtomic(Path.Combine(directory, "session.json"), Obj(
                    "protocol", 1, "pid", Process.GetCurrentProcess().Id, "directory", directory,
                    "startedUtc", DateTime.UtcNow.ToString("o")));
                Plugin.Log.LogInfo("[debug] Local bridge ready: " + directory);
            }
            catch (Exception e)
            {
                DetachLogs();
                _directory = null;
                Plugin.Log.LogError("[debug] Startup failed: " + e);
            }
        }

        private sealed class BridgeLogListener : ILogListener
        {
            public void LogEvent(object sender, LogEventArgs args)
            {
                if ((args.Level & (LogLevel.Warning | LogLevel.Error | LogLevel.Fatal)) == 0) return;
                RecordLog("BepInEx:" + args.Source.SourceName, args.Level.ToString(), args.Data?.ToString(), null);
            }

            public void Dispose() { }
        }

        private static void OnUnityLog(string message, string stackTrace, LogType type)
        {
            if (type != LogType.Log) RecordLog("Unity", type.ToString(), message, stackTrace);
        }

        // Unity may call this from worker threads. Never touch game state or log recursively here.
        private static void RecordLog(string source, string level, string message, string stackTrace)
        {
            if (_directory == null) return;
            lock (LogLock)
            {
                Logs.Enqueue(Obj("sequence", ++_logSequence, "utc", DateTime.UtcNow.ToString("o"),
                    "source", source, "level", level, "message", Limit(message), "stackTrace", Limit(stackTrace)));
                while (Logs.Count > 256) Logs.Dequeue();
            }
        }

        private static string Limit(string text) => text != null && text.Length > 16384 ? text.Substring(0, 16384) : text;

        private static void DetachLogs()
        {
            Application.logMessageReceivedThreaded -= OnUnityLog;
            if (_logListener != null) BepInEx.Logging.Logger.Listeners.Remove(_logListener);
            _logListener = null;
        }

        public static void RecordSpeech(string text, bool interrupt)
        {
            if (_directory == null) return;
            lock (SpeechLock)
            {
                Speech.Enqueue(Obj("sequence", ++_speechSequence, "utc", DateTime.UtcNow.ToString("o"),
                    "text", text, "interrupt", interrupt));
                while (Speech.Count > 256) Speech.Dequeue();
            }
        }

        // Release even when a command has expired or the client has gone away.
        public static void Update()
        {
            if (_directory != null) DebugWindow.Tick();
            if (Held.Count == 0 || Time.realtimeSinceStartupAsDouble < _releaseAt) return;
            ReleaseKeys();
            _settleFrame = Time.frameCount + 3;
        }

        private static void ReleaseKeys()
        {
            for (int i = Held.Count - 1; i >= 0; i--)
            {
                try { ModInput.InjectTransition(Held[i], false); }
                catch (Exception e) { Plugin.Log.LogError("[debug] Key release failed: " + e); }
            }
            Held.Clear();
        }

        public static void Tick()
        {
            if (_directory == null) return;
            if (_pendingResponse != null)
            {
                if (Held.Count != 0 || Time.frameCount < _settleFrame) return;
                var response = _pendingResponse;
                _pendingResponse = null;
                Reply(response, () => Snapshot(false));
            }
            if (Time.realtimeSinceStartupAsDouble < _nextPoll) return;
            _nextPoll = Time.realtimeSinceStartupAsDouble + 0.1;
            var file = Directory.EnumerateFiles(_directory, "*.request.json").OrderBy(f => f).FirstOrDefault();
            if (file == null) return;
            var responseFile = file.Substring(0, file.Length - ".request.json".Length) + ".response.json";
            try
            {
                if (new FileInfo(file).Length > 65536) throw new ArgumentException("Request exceeds 64 KiB.");
                var request = Json.Parse(File.ReadAllText(file, Encoding.UTF8)) as Dictionary<string, object>;
                if (request == null) throw new ArgumentException("Expected a JSON object.");
                if (!DateTime.TryParse(Get(request, "expiresUtc"), CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var expires) || expires.ToUniversalTime() <= DateTime.UtcNow)
                    throw new TimeoutException("Request expired before execution.");
                // Claim before execution. A client timeout must never leave a command to run later.
                File.Delete(file);
                if (Get(request, "command") == "key")
                {
                    StartKey(request);
                    _pendingResponse = responseFile;
                }
                else Reply(responseFile, () => Execute(request));
            }
            catch (Exception e)
            {
                ReleaseKeys();
                WriteAtomic(responseFile, ErrorResponse(e));
            }
            finally { if (File.Exists(file)) File.Delete(file); }
        }

        private static object Execute(Dictionary<string, object> request)
        {
            switch (Get(request, "command"))
            {
                case "ping": return Obj("protocol", 1, "frame", Time.frameCount);
                case "state": return Snapshot(false);
                case "tree": return Snapshot(true);
                case "window":
                    var visibility = Get(request, "visibility");
                    if (visibility != "hidden" && visibility != "visible")
                        throw new ArgumentException("Window visibility must be hidden or visible.");
                    return Obj("windowVisibility", DebugWindow.SetVisibility(visibility == "hidden"));
                case "speech":
                    long since = long.TryParse(Get(request, "since"), out var number) ? number : 0;
                    lock (SpeechLock)
                        return Obj("lastSequence", _speechSequence, "entries", Speech.Cast<Dictionary<string, object>>()
                            .Where(entry => (long)entry["sequence"] > since).ToArray());
                case "logs":
                    long logSince = long.TryParse(Get(request, "since"), out var logNumber) ? logNumber : 0;
                    lock (LogLock)
                        return Obj("lastSequence", _logSequence, "entries", Logs
                            .Where(entry => (long)entry["sequence"] > logSince).ToArray());
                case "text":
                    var input = new CharInputEvent { Text = Get(request, "text") };
                    ModInput.CharInput.Throw(input);
                    return Obj("delivered", true, "handled", input.Prevented);
                case "probe":
                    var path = Path.GetFullPath(Get(request, "assembly"));
                    var type = Get(request, "type");
                    if (string.IsNullOrEmpty(type)) type = "InkboundProbe";
                    // Load bytes to avoid locking the diagnostic DLL. Use a new assembly name for each probe.
                    var assembly = Assembly.Load(File.ReadAllBytes(path));
                    var method = assembly.GetType(type, true).GetMethod("Run", BindingFlags.Public | BindingFlags.Static,
                        null, Type.EmptyTypes, null);
                    if (method == null || method.ReturnType != typeof(string))
                        throw new ArgumentException("Probe must expose public static string Run().");
                    return Obj("result", (string)method.Invoke(null, null));
                default: throw new ArgumentException("Unknown debug command.");
            }
        }

        private static void StartKey(Dictionary<string, object> request)
        {
            if (!Enum.TryParse(Get(request, "key"), true, out Key key) || key == Key.None ||
                !Enum.IsDefined(typeof(Key), key)) throw new ArgumentException("Unknown Input System key.");
            int milliseconds = int.TryParse(Get(request, "holdMilliseconds"), out var hold) ? hold : 0;
            if (milliseconds < 0 || milliseconds > 2000) throw new ArgumentException("Hold must be 0..2000 ms.");
            var keys = new List<Key>();
            if (Get(request, "shift") == "True") keys.Add(Key.LeftShift);
            if (Get(request, "ctrl") == "True") keys.Add(Key.LeftCtrl);
            if (Get(request, "alt") == "True") keys.Add(Key.LeftAlt);
            if (Get(request, "gui") == "True") keys.Add(Key.LeftMeta);
            keys.Add(key);
            if (keys.Distinct().Count() != keys.Count || keys.Any(ModInput.IsPressed))
                throw new InvalidOperationException("A requested key is already held or duplicated.");
            _releaseAt = Time.realtimeSinceStartupAsDouble + milliseconds / 1000.0;
            foreach (var item in keys)
            {
                Held.Add(item);
                ModInput.InjectTransition(item, true);
            }
        }

        private static object Snapshot(bool includeTree)
        {
            var ui = UIManager.Instance;
            var data = Obj("frame", Time.frameCount, "scene", SceneManager.GetActiveScene().name,
                "runInBackground", Application.runInBackground,
                "windowFocused", Application.isFocused,
                "windowVisibility", DebugWindow.Visibility,
                "focused", WidgetData(ui?.FocusedWidget), "path", ui?.CurrentPath.Select(w => w.Id).ToArray(),
                "roots", ui?.GetQueue().Select(WidgetData).ToArray(), "reader", ScreenReader.ActiveReader);
            if (includeTree && ui != null)
            {
                var nodes = ui.GetQueue().SelectMany(w => w.Walk()).Take(2001).ToArray();
                data["truncated"] = nodes.Length > 2000;
                data["widgets"] = nodes.Take(2000).Select(WidgetData).ToArray();
            }
            return data;
        }

        private static object WidgetData(Widget widget)
        {
            if (widget == null) return null;
            var data = Obj("id", widget.Id, "parent", widget.Parent?.Id, "type", widget.GetType().Name);
            try
            {
                data["label"] = widget.GetLabel();
                data["value"] = widget.GetValue();
                data["description"] = widget.GetDescription();
                data["state"] = widget.GetState();
                data["role"] = widget.Role;
                data["hidden"] = widget.IsHidden();
                data["enabled"] = widget.IsEnabled();
                data["focusable"] = widget.Focusable;
            }
            catch (Exception e) { data["error"] = e.Message; }
            return data;
        }

        private static void Reply(string path, Func<object> action)
        {
            object response;
            try { response = Obj("ok", true, "data", action()); }
            catch (Exception e) { response = ErrorResponse(e); }
            WriteAtomic(path, response);
        }

        private static object ErrorResponse(Exception error)
        {
            if (error is TargetInvocationException invocation && invocation.InnerException != null) error = invocation.InnerException;
            Plugin.Log.LogError("[debug] " + error);
            return Obj("ok", false, "error", error.ToString());
        }

        public static void Shutdown()
        {
            if (_directory == null) return;
            ReleaseKeys();
            DetachLogs();
            try { File.Delete(Path.Combine(_directory, "session.json")); }
            catch (Exception e) { Plugin.Log.LogWarning("[debug] Cleanup failed: " + e.Message); }
            _directory = null;
        }

        private static string Get(Dictionary<string, object> request, string key) =>
            request.TryGetValue(key, out var value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : "";

        private static Dictionary<string, object> Obj(params object[] pairs)
        {
            var result = new Dictionary<string, object>();
            for (int i = 0; i < pairs.Length; i += 2) result[(string)pairs[i]] = pairs[i + 1];
            return result;
        }

        private static void WriteAtomic(string path, object value)
        {
            var temporary = path + ".tmp";
            var builder = new StringBuilder();
            WriteJson(builder, value);
            File.WriteAllText(temporary, builder.ToString(), new UTF8Encoding(false));
            File.Move(temporary, path);
        }

        // Only bridge-owned dictionaries, arrays and scalars; no game JSON dependency or reflection.
        private static void WriteJson(StringBuilder builder, object value)
        {
            if (value == null) { builder.Append("null"); return; }
            if (value is string text)
            {
                builder.Append('"');
                foreach (var c in text)
                {
                    if (c == '"' || c == '\\') builder.Append('\\').Append(c);
                    else if (c < 32) builder.Append("\\u").Append(((int)c).ToString("x4"));
                    else builder.Append(c);
                }
                builder.Append('"');
            }
            else if (value is bool boolean) builder.Append(boolean ? "true" : "false");
            else if (value is IDictionary dictionary)
            {
                builder.Append('{');
                bool comma = false;
                foreach (DictionaryEntry entry in dictionary)
                {
                    if (comma) builder.Append(',');
                    comma = true;
                    WriteJson(builder, (string)entry.Key);
                    builder.Append(':');
                    WriteJson(builder, entry.Value);
                }
                builder.Append('}');
            }
            else if (value is IEnumerable items)
            {
                builder.Append('[');
                bool comma = false;
                foreach (var item in items)
                {
                    if (comma) builder.Append(',');
                    comma = true;
                    WriteJson(builder, item);
                }
                builder.Append(']');
            }
            else if (value is IFormattable number) builder.Append(number.ToString(null, CultureInfo.InvariantCulture));
            else throw new ArgumentException("Unsupported debug JSON value: " + value.GetType());
        }
    }
}
