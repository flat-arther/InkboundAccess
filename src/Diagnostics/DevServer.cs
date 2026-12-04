using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx.Logging;
using UnityEngine;

namespace InkboundAccess.Diagnostics
{
    public static partial class DebugBridge
    {
        private static DevHttpServer _server;
        private static ModuleLoader _loader;
        private static ManualLogSource _log;

        private static void CheckGeneration(Dictionary<string, object> request)
        {
            if (_loader.Active == null || !int.TryParse(Get(request, "generation"), out int generation) || generation != _loader.Generation)
                throw new InvalidOperationException("The active module changed. Compile the query again against the current generation.");
        }

        private static void StartServer(string directory)
        {
#if DEBUG
            // Mono does not reliably resolve zero-version facade forwards through BepInEx's resolver.
            // Load the runtime implementation before Roslyn initializes ScriptOptions.
            foreach (var dependency in new[] { "System.Runtime.InteropServices.RuntimeInformation.dll", "System.Security.Cryptography.Algorithms.dll" })
                Assembly.Load(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(typeof(DebugBridge).Assembly.Location), dependency)));
#endif
            int port = 8771;
            string configured = Environment.GetEnvironmentVariable("INKBOUND_DEV_PORT");
            if (!string.IsNullOrEmpty(configured) && (!int.TryParse(configured, out port) || port < 1 || port > 65535))
                throw new ArgumentException("INKBOUND_DEV_PORT must be 1..65535.");
            _server = new DevHttpServer(port, null, HandleHttp,
                error => _log.LogWarning("[devserver] " + error));
            WriteAtomic(Path.Combine(directory, "http.json"), Obj("protocol", 1,
                "pid", Process.GetCurrentProcess().Id, "url", "http://127.0.0.1:" + _server.Port,
                "authentication", "none"));
            _log.LogInfo("[devserver] Listening on loopback port " + _server.Port);
        }

        private static Func<string> HandleHttp(string method, string target, string body)
        {
            try
            {
                int queryAt = target.IndexOf('?');
                string path = queryAt < 0 ? target : target.Substring(0, queryAt);
                bool source = method == "POST" && (path == "/eval" || path == "/wait") && !body.TrimStart().StartsWith("{");
                var request = source ? Obj("code", body) : method == "POST" && !string.IsNullOrWhiteSpace(body)
                    ? Json.Parse(body) as Dictionary<string, object> ?? throw new ArgumentException("Expected a JSON object.")
                    : new Dictionary<string, object>();
                if (queryAt >= 0)
                    foreach (string pair in target.Substring(queryAt + 1).Split('&'))
                    {
                        var parts = pair.Split(new[] { '=' }, 2);
                        request[Uri.UnescapeDataString(parts[0])] = parts.Length == 2 ? Uri.UnescapeDataString(parts[1]) : "";
                    }
                var operation = DispatchHttp(method, path, request);
                return () =>
                {
                    try
                    {
                        var result = operation();
                        return result == null ? null : Encode(result);
                    }
                    catch (Exception error) { return Encode(ErrorResponse(error)); }
                };
            }
            catch (Exception error) { return () => Encode(ErrorResponse(error)); }
        }

        private static Func<Dictionary<string, object>> DispatchHttp(string method, string path, Dictionary<string, object> request)
        {
            if (method == "POST")
            {
                switch (path)
                {
                    case "/eval":
                        var query = request.ContainsKey("code") ? (Func<object>)(() => EvaluateCode(Get(request, "code"))) : LoadQuery(request);
                        return () => Success(query());
                    case "/wait":
                        if (!int.TryParse(Get(request, "timeout"), out int timeout)) timeout = 5000;
                        if (timeout < 1 || timeout > 10000) throw new ArgumentOutOfRangeException("timeout", "Use 1..10000 ms.");
                        var predicate = request.ContainsKey("code") ? CompileWait(Get(request, "code")) : LoadQuery(request);
                        var elapsed = Stopwatch.StartNew();
                        return () =>
                        {
                            if (!(predicate() is bool ready)) throw new ArgumentException("The wait query must return a boolean.");
                            return ready || elapsed.ElapsedMilliseconds >= timeout
                                ? Success(Obj("matched", ready, "elapsedMs", elapsed.ElapsedMilliseconds))
                                : null;
                        };
                    case "/input":
                        StartKey(request);
                        return () => Held.Count == 0 && Time.frameCount >= _settleFrame ? Success(Snapshot(false)) : null;
                    case "/window": return () => Success(Execute(WithCommand(request, "window")));
                    case "/type":
                        return () =>
                        {
                            if (Held.Count != 0 || _pendingResponse != null)
                                throw new InvalidOperationException("Wait for the current input command to finish.");
                            return Success(Execute(WithCommand(request, "text")));
                        };
                    case "/reload":
                        return () =>
                        {
                            if (Held.Count != 0 || _pendingResponse != null)
                                throw new InvalidOperationException("Wait for the current input command to finish.");
                            _loader.Reload();
                            ResetEvaluator();
                            return Success(_loader.Status(includePatches: true));
                        };
                }
            }
            if (method == "GET")
            {
                switch (path)
                {
                    case "/module": return () => Success(_loader.Status(includePatches: true));
                    case "/typeinfo": return () => Success(_loader.FindTypes(Get(request, "name")));
                    case "/focus": return () => Success(_loader.Active?.NativeFocus());
                    case "/gui": return () => Success(_loader.Active?.InspectGui());
                    case "/screenshot":
                        string image = Path.Combine(_directory, "frame-" + Guid.NewGuid().ToString("N") + ".png");
                        ScreenCapture.CaptureScreenshot(image);
                        return () => File.Exists(image) && new FileInfo(image).Length > 0
                            ? Success(Obj("path", image))
                            : null;
                    case "/nav":
                    case "/state":
                    case "/tree":
                    case "/speech":
                    case "/logs":
                    case "/health":
                        return () => Success(Execute(WithCommand(request, path == "/health" ? "ping" : path == "/nav" ? "state" : path.Substring(1))));
                }
            }
            throw new ArgumentException("Unknown dev route: " + method + " " + path);
        }


#if DEBUG
        private static CSharpEvaluator _evaluator;
        private static int _evalGeneration;
        private static CSharpEvaluator Evaluator
        {
            get
            {
                if (_evaluator == null || _evalGeneration != _loader.Generation)
                {
                    ResetEvaluator();
                    _evaluator = new CSharpEvaluator(_loader);
                    _evalGeneration = _loader.Generation;
                }
                return _evaluator;
            }
        }
#endif
        private static void ResetEvaluator()
        {
#if DEBUG
            _evaluator?.Reset();
            _evaluator = null;
#endif
        }
        private static object EvaluateCode(string code)
        {
#if DEBUG
            return Evaluator.Eval(code);
#else
            throw new InvalidOperationException("C# evaluation requires a Debug host.");
#endif
        }
        private static Func<object> CompileWait(string code)
        {
#if DEBUG
            var predicate = Evaluator.CompilePredicate(code);
            return () => predicate();
#else
            throw new InvalidOperationException("C# evaluation requires a Debug host.");
#endif
        }

        private static Func<object> LoadQuery(Dictionary<string, object> request)
        {
            CheckGeneration(request);
            var assembly = Assembly.Load(Convert.FromBase64String(Get(request, "assembly")));
            var method = assembly.GetType("InkboundQuery", true).GetMethod("Run", BindingFlags.Public | BindingFlags.Static,
                null, Type.EmptyTypes, null);
            if (method == null || method.ReturnType != typeof(object))
                throw new ArgumentException("Query must expose public static object InkboundQuery.Run().");
            return (Func<object>)Delegate.CreateDelegate(typeof(Func<object>), method);
        }

        private static Dictionary<string, object> WithCommand(Dictionary<string, object> request, string command)
        {
            request["command"] = command;
            return request;
        }

        private static Dictionary<string, object> Success(object data) => Obj("ok", true, "data", data);

        private static string Encode(Dictionary<string, object> response)
        {
            // Enumerate Unity-backed query results on the game thread too.
            var output = new StringBuilder();
            WriteJson(output, response);
            return output.ToString();
        }
    }
}
