using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using InkboundAccess.Diagnostics;

internal static class Program
{
    private static int _checks;
    private static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
        _checks++;
    }

    private static async Task<int> Main()
    {
        try { await Run(); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    private static async Task Run()
    {
        string Encode(object value) { var b = new StringBuilder(); DevJson.Write(b, value); return b.ToString(); }
        void Refuses(object value, string label) {
            try { Encode(value); throw new Exception("Expected rejection: " + label); }
            catch (ArgumentException) { Check(true, label); }
        }
        var data = new Dictionary<string, object> { ["name"] = "line\n\"λ\"", ["values"] = new object[] { 1, 2.5, true, null } };
        Check(Encode(data) == "{\"name\":\"line\\u000a\\\"λ\\\"\",\"values\":[1,2.5,true,null]}", "query results are valid escaped JSON");
        Refuses(double.NaN, "non-finite query results refused");
        Refuses(DateTime.UtcNow, "arbitrary formattable objects refused");
        Refuses(new object(), "native object graphs require explicit projection");
        var cycle = new List<object>(); cycle.Add(cycle);
        Refuses(cycle, "cycles stop at depth bound");
        Refuses(Enumerable.Range(0, 10001), "large enumerables bounded");
        Refuses(new string('x', 2097153), "oversized strings refused");
        int calls = 0, dispatchedThread = 0;
        string received = null;
        using var server = new DevHttpServer(0, "secret", (method, target, body) =>
        {
            calls++;
            dispatchedThread = Environment.CurrentManagedThreadId;
            received = method + " " + target + " " + body;
            if (target == "/throw") throw new InvalidOperationException("fixture");
            return "{\"ok\":true,\"data\":\"héllo\"}";
        }, error => throw new Exception("Unexpected server error", error), 250);
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false });
        http.BaseAddress = new Uri("http://127.0.0.1:" + server.Port);
        Check(server.Port > 0, "ephemeral port assigned");
        var denied = await http.GetAsync("/health");
        Check(denied.StatusCode == HttpStatusCode.Forbidden && calls == 0, "unauthenticated request refused before dispatch");
        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "wrong");
        Check((await http.GetAsync("/health")).StatusCode == HttpStatusCode.Forbidden, "wrong token refused");
        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "secret");
        http.DefaultRequestHeaders.Add("Origin", "http://example.com");
        Check((await http.GetAsync("/health")).StatusCode == HttpStatusCode.Forbidden, "browser origin refused even with token");
        http.DefaultRequestHeaders.Remove("Origin");
        Check((await http.DeleteAsync("/eval")).StatusCode == HttpStatusCode.MethodNotAllowed, "unsupported method refused");

        var pending = http.PostAsync("/eval", new StringContent("unicode λ", Encoding.UTF8, "application/json"));
        // Pump on the owning thread, without touching any desktop or game process.
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (calls == 0 && DateTime.UtcNow < deadline) { server.Tick(); Thread.Sleep(1); }
        Check(calls == 1 && dispatchedThread == Environment.CurrentManagedThreadId, "handler executed by caller of Tick");
        var result = await pending;
        Check(result.StatusCode == HttpStatusCode.OK && received == "POST /eval unicode λ", "UTF-8 method, target and body delivered");
        Check((await result.Content.ReadAsStringAsync()).Contains("héllo"), "UTF-8 response preserved");
        Check(result.Content.Headers.ContentType.MediaType == "application/json", "JSON response media type");
        Check(result.Headers.CacheControl.NoStore, "responses not cached");

        var expired = await http.GetAsync("/state");
        Check(expired.StatusCode == HttpStatusCode.GatewayTimeout, "non-ticking game returns timeout");
        server.Tick();
        Check(calls == 1, "expired queued work never runs after timeout");

        var fail = http.GetAsync("/throw");
        deadline = DateTime.UtcNow.AddSeconds(3);
        while (!fail.IsCompleted && DateTime.UtcNow < deadline) { server.Tick(); Thread.Sleep(1); }
        Check((await fail).StatusCode == HttpStatusCode.InternalServerError, "handler exception contained");
        var recovery = http.GetAsync("/health");
        deadline = DateTime.UtcNow.AddSeconds(3);
        while (!recovery.IsCompleted && DateTime.UtcNow < deadline) { server.Tick(); Thread.Sleep(1); }
        Check((await recovery).IsSuccessStatusCode, "listener survives handler error");

        using var huge = new HttpRequestMessage(HttpMethod.Post, "/eval") {
            Content = new StringContent(new string('x', 2097153)) };
        huge.Headers.ExpectContinue = true;
        Check((await http.SendAsync(huge)).StatusCode == HttpStatusCode.RequestEntityTooLarge, "oversized bodies refused before upload");
        var queued = http.GetAsync("/state");
        server.Dispose();
        try { await queued; } catch (HttpRequestException) { }
        Check(true, "shutdown does not wait for game-thread work");
        server.Dispose();
        Check(true, "shutdown idempotent");
        int prepared = 0, polls = 0;
        using var deferred = new DevHttpServer(0, "secret", (method, target, body) =>
        {
            prepared++;
            return () => ++polls == 3 ? "{\"ok\":true}" : null;
        }, error => throw new Exception("Unexpected deferred server error", error), 1000);
        var waiting = http.GetAsync("http://127.0.0.1:" + deferred.Port + "/wait");
        deadline = DateTime.UtcNow.AddSeconds(3);
        while (polls == 0 && DateTime.UtcNow < deadline) { deferred.Tick(); Thread.Sleep(1); }
        Check(prepared == 1 && polls == 1 && !waiting.IsCompleted, "a deferred job yields after its first frame");
        deferred.Tick();
        Check(polls == 2 && !waiting.IsCompleted, "a deferred job polls at most once per frame");
        deferred.Tick();
        Check((await waiting).IsSuccessStatusCode && polls == 3 && prepared == 1, "a deferred job responds after its predicate matches");
        using var direct = new DevHttpServer(0, null, (method, target, body) => "{\"ok\":true}", error => throw error, 1000);
        using var directHttp = new HttpClient(new HttpClientHandler { UseProxy = false });
        directHttp.BaseAddress = new Uri("http://127.0.0.1:" + direct.Port);
        var directRequest = directHttp.GetAsync("/health");
        deadline = DateTime.UtcNow.AddSeconds(3);
        while (!directRequest.IsCompleted && DateTime.UtcNow < deadline) { direct.Tick(); Thread.Sleep(1); }
        Check((await directRequest).IsSuccessStatusCode, "direct loopback requests need no bearer token");
        directHttp.DefaultRequestHeaders.Add("Origin", "http://example.com");
        Check((await directHttp.GetAsync("/health")).StatusCode == HttpStatusCode.Forbidden,
            "direct mode still refuses browser origins before dispatch");
        Console.WriteLine(_checks + " dev-server transport checks passed.");
    }
}
