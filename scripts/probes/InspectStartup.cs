using System;
using System.Reflection;
using InkboundAccess;
using ShinyShoe;

public static class InkboundProbe
{
    public static string Run()
    {
        var model = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.WorldModel", true);
        var app = (ClientApplicationState)model.GetField("Application", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        var factory = typeof(Uri).Assembly.GetType("Mono.Net.Security.MonoTlsProviderFactory", true);
        string tls;
        try
        {
            var provider = factory.GetMethod("GetProviderInternal", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            tls = provider.GetType().FullName;
        }
        catch (Exception e) { tls = (e.InnerException ?? e).ToString(); }
        return "Game state: " + app?.GetGameFsmRo().GetGameState() + "\n" +
            "Authentication complete: " + app?.GetNetworkRo().AuthTokenRetrievalComplete + "\n" +
            "Authentication failed: " + app?.GetNetworkRo().AuthTokenRetrievalFailed + "\n" +
            "WebSocket available: " + app?.GetMessagingRo().IsWebSocketAvailable() + "\n" +
            "TLS provider: " + tls;
    }
}
