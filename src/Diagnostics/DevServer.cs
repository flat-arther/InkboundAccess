using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using InkboundAccess.Exploration;
using ShinyShoe;

namespace InkboundAccess.Diagnostics
{
    /// <summary>Live query context. Access only inside game-thread dev queries; refresh native references each call.</summary>
    public static class DevContext
    {
        public static ClientApplicationState App => WorldModel.Application;
        // Store scalar IDs and copied facts, not pooled Components or scene-bound Unity objects.
        public static readonly Dictionary<string, object> Values = new Dictionary<string, object>();
        public static Dictionary<string, object> Object(params object[] pairs)
        {
            var result = new Dictionary<string, object>();
            for (int i = 0; i < pairs.Length; i += 2) result[(string)pairs[i]] = pairs[i + 1];
            return result;
        }
    }

    internal static partial class DebugBridge
    {
        private static DevHttpServer _server;

        private static void StartServer(string directory)
        {
            // A fresh token for each process. No URL reservation, firewall rule or runtime compiler dependency.
            string token = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
            _server = new DevHttpServer(0, token, HandleHttp,
                error => Plugin.Log.LogWarning("[devserver] " + error));
            WriteAtomic(Path.Combine(directory, "http.json"), Obj("protocol", 1,
                "pid", Process.GetCurrentProcess().Id, "url", "http://127.0.0.1:" + _server.Port,
                "token", token));
            Plugin.Log.LogInfo("[devserver] Listening on loopback port " + _server.Port);
        }

        private static string HandleHttp(string method, string target, string body)
        {
            object response;
            try
            {
                int queryAt = target.IndexOf('?');
                string path = queryAt < 0 ? target : target.Substring(0, queryAt);
                var request = new Dictionary<string, object>();
                if (method == "POST")
                    request = Json.Parse(body) as Dictionary<string, object> ?? throw new ArgumentException("Expected a JSON object.");
                if (queryAt >= 0)
                    foreach (string pair in target.Substring(queryAt + 1).Split('&'))
                    {
                        var parts = pair.Split(new[] { '=' }, 2);
                        request[Uri.UnescapeDataString(parts[0])] = parts.Length == 2 ? Uri.UnescapeDataString(parts[1]) : "";
                    }
                object data;
                if (path == "/eval" && method == "POST")
                {
                    var assembly = Assembly.Load(Convert.FromBase64String(Get(request, "assembly")));
                    var run = assembly.GetType("InkboundQuery", true).GetMethod("Run", BindingFlags.Public | BindingFlags.Static,
                        null, Type.EmptyTypes, null);
                    if (run == null || run.ReturnType != typeof(object))
                        throw new ArgumentException("Query must expose public static object InkboundQuery.Run().");
                    data = run.Invoke(null, null);
                }
                else if (method == "GET" && (path == "/health" || path == "/state" || path == "/tree" || path == "/speech" || path == "/logs"))
                {
                    request["command"] = path == "/health" ? "ping" : path.Substring(1);
                    data = Execute(request);
                }
                else throw new ArgumentException("Routes: GET /health /state /tree /speech?since=N /logs?since=N; POST /eval.");
                response = Obj("ok", true, "data", data);
                // Serialize on Unity's thread too: lazy enumerables must never escape to the socket thread.
                var output = new StringBuilder();
                WriteJson(output, response);
                return output.ToString();
            }
            catch (Exception e)
            {
                var output = new StringBuilder();
                WriteJson(output, ErrorResponse(e));
                return output.ToString();
            }
        }
    }
}
