using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx.Configuration;
using BepInEx.Logging;

namespace InkboundAccess
{
    internal enum Verbosity { Error, Warning, Info, Debug, Trace }

    // The module's private source feeds both sinks. Never change BepInEx's global log levels.
    internal static class ModLog
    {
        private const int MaxBytes = 5 * 1024 * 1024;
        private static readonly object Gate = new object();
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        private static readonly HashSet<string> Seen = new HashSet<string>();
        private static DateTime _window;
        private static int _duplicates;
        private static ManualLogSource _host, _source;
        private static ConfigFile _config;
        private static StreamWriter _writer;
        private static string _directory;
        private static long _bytes;
        private static volatile bool _dirty;
        private static DateTime _nextFlush;
        private static volatile Verbosity _level;
        internal static ConfigEntry<Verbosity> Level { get; private set; }
        internal static bool Tracing => _level >= Verbosity.Trace;
        internal static bool Debugging => _level >= Verbosity.Debug;

        internal static ConfigEntry<Verbosity> Bind(ConfigFile config) =>
            config.Bind("Diagnostics", "LoggingLevel", Verbosity.Trace, "Most detailed level to record.");

        internal static ManualLogSource Start(ManualLogSource host, ConfigFile config, string directory)
        {
            _host = host;
            _config = config;
            Level = Bind(config);
            if (!Enum.IsDefined(typeof(Verbosity), Level.Value)) Level.Value = Verbosity.Trace;
            _level = Level.Value;
            _directory = directory;
            _source = new ManualLogSource(host.SourceName);
            _source.LogEvent += Forward;
            try
            {
                Directory.CreateDirectory(directory);
                Open();
            }
            catch (Exception e) { DisableFile(e); }
            return _source;
        }

        // Binding saved entries raises SettingChanged during startup.
        internal static void WatchSettings() => _config.SettingChanged += Changed;

        private static void Changed(object sender, SettingChangedEventArgs args)
        {
            if (args.ChangedSetting == Level)
            {
                _level = Level.Value;
                if (Debugging) _source.LogDebug($"[settings] Logging level {_level}");
                return;
            }
            var key = args.ChangedSetting.Definition;
            if (Debugging) _source.LogDebug($"[settings] Changed {key.Section}/{key.Key}");
        }

        private static void Forward(object sender, LogEventArgs args)
        {
            var level = args.Level == LogLevel.Debug ? Verbosity.Debug :
                args.Level == LogLevel.Warning ? Verbosity.Warning :
                args.Level == LogLevel.Error || args.Level == LogLevel.Fatal ? Verbosity.Error : Verbosity.Info;
            if (level > _level) return;
            string message = args.Data?.ToString() ?? "";
            // Speech can include chat, edit fields and account information.
            if (args.Level == LogLevel.Debug && message.StartsWith("Say: ", StringComparison.Ordinal))
            {
                if (Tracing) Trace($"[speech] Queued {message.Length - 5} characters");
                return;
            }
            Write(level, args.Level, message);
        }

        internal static void Trace(string message)
        {
            if (Tracing) Write(Verbosity.Trace, LogLevel.Debug, message);
        }

        private static void Write(Verbosity level, LogLevel native, string message)
        {
            lock (Gate)
            {
                if (_host == null) return;
                var now = DateTime.UtcNow;
                if (now >= _window)
                {
                    Summary();
                    Seen.Clear();
                    _window = now.AddSeconds(5);
                }
                if (level <= Verbosity.Warning)
                {
                    string key = level + message;
                    if (Seen.Contains(key)) { _duplicates++; return; }
                    if (Seen.Count < 256) Seen.Add(key);
                }
                Emit(now, level, native, message);
            }
        }

        private static void Summary()
        {
            if (_duplicates == 0) return;
            int count = _duplicates;
            _duplicates = 0;
            if (_level >= Verbosity.Warning)
                Emit(DateTime.UtcNow, Verbosity.Warning, LogLevel.Warning, $"[logging] Suppressed {count} repeated warnings or errors");
        }

        private static void Emit(DateTime now, Verbosity level, LogLevel native, string message)
        {
            _host.Log(native, level == Verbosity.Trace ? "[Trace] " + message : message);
            if (_writer == null) return;
            try
            {
                if (message.Length > 65536) message = message.Substring(0, 65536) + " [truncated]";
                string line = $"[{now:yyyy-MM-dd HH:mm:ss.fff}Z] [{level}] {message}" + Environment.NewLine;
                int size = Utf8.GetByteCount(line);
                if (_bytes + size > MaxBytes)
                {
                    _writer.Dispose();
                    for (int i = 3; i > 0; i--)
                    {
                        if (!File.Exists(PathAt(i - 1))) continue;
                        File.Delete(PathAt(i));
                        File.Move(PathAt(i - 1), PathAt(i));
                    }
                    Open();
                }
                _writer.Write(line);
                _bytes += size;
                if (level <= Verbosity.Warning) _writer.Flush();
                else _dirty = true;
            }
            catch (Exception e) { DisableFile(e); }
        }

        internal static void FlushPending()
        {
            if (!_dirty || DateTime.UtcNow < _nextFlush) return;
            lock (Gate)
            {
                _dirty = false;
                _nextFlush = DateTime.UtcNow.AddSeconds(1);
                try { _writer?.Flush(); }
                catch (Exception e) { DisableFile(e); }
            }
        }

        private static string PathAt(int i) => Path.Combine(_directory, i == 0 ? "current.log" : $"previous-{i}.log");

        private static void Open()
        {
            _writer = new StreamWriter(PathAt(0), true, Utf8);
            _bytes = _writer.BaseStream.Length;
        }

        private static void DisableFile(Exception error)
        {
            var writer = _writer;
            _writer = null;
            try { writer?.Dispose(); }
            catch (IOException) { /* Report the original failure below. */ }
            _host.LogError("[logging] File logging unavailable: " + error);
        }

        internal static void Stop()
        {
            lock (Gate)
            {
                if (_source == null) return;
                _config.SettingChanged -= Changed;
                _source.LogEvent -= Forward;
                Summary();
                try { _writer?.Dispose(); }
                catch (Exception e) { DisableFile(e); }
                _writer = null;
                _source.Dispose();
                _source = _host = null;
                _config = null;
                Level = null;
                _dirty = false;
                Seen.Clear();
                _level = Verbosity.Error;
            }
        }
    }
}
