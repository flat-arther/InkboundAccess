// Compile-only against the installed native assemblies; run only in an authorized live session.
using System.Linq;
using UnityEngine;
using static InkboundAccess.Diagnostics.DevContext;

public static class InkboundQuery
{
    public static object Run()
    {
        if (App == null) return "Application not ready";
        var world = App.GetWorldClientRo().GetPredictedWorldStateRo();
        return Object("frame", Time.frameCount,
            "gameState", App.GetGameFsmRo().GetGameState().ToString(),
            "entities", world.GetWorldBoardDBRo().GetEntityInWorlds().Take(50).Select(id => id.ToString()).ToArray());
    }
}
