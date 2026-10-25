using System;
using System.Globalization;
using System.Reflection;
using System.Text;
using InkboundAccess;
using ShinyShoe;
using UnityEngine;

// Read-only: compare snapshots before/after a debug key hold.
public static class InkboundProbe
{
    public static string Run()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var assembly = typeof(Plugin).Assembly;
        var app = (ClientApplicationState)assembly.GetType("InkboundAccess.Exploration.WorldModel")
            .GetField("Application", flags).GetValue(null);
        var nav = assembly.GetType("InkboundAccess.Exploration.NavigationCursor");
        var controller = app.GetResourceRegistryRo().GetResource<WorldController>("WorldController");
        if (controller == null) throw new InvalidOperationException("Run in gameplay.");
        var camera = controller.GetCameraTransform();
        var text = new StringBuilder();
        text.AppendLine("Frame=" + Time.frameCount);
        text.AppendLine("Player=" + nav.GetProperty("PlayerPosition", flags).GetValue(null, null));
        text.AppendLine("MovementCamera=" + camera.name);
        text.AppendLine("Forward=" + Vector(camera.forward));
        text.AppendLine("Right=" + Vector(camera.right));
        text.AppendLine("Euler=" + Vector(camera.eulerAngles));
        text.AppendLine("ActualCameraForward=" + Vector(controller.GetCamera().transform.forward));
        text.AppendLine("NativeCameraRelativeW=" + ShinyShoe.InputSystem.ScreenDirToWorldDir(new Vector2(0, 1), camera));
        text.AppendLine("NativeCameraRelativeD=" + ShinyShoe.InputSystem.ScreenDirToWorldDir(new Vector2(1, 0), camera));
        text.AppendLine("ModWalkDirection=" + nav.GetProperty("WalkDirection", flags).GetValue(null, null));
        text.AppendLine("Active=" + nav.GetProperty("Active", flags).GetValue(null, null));
        return text.ToString();
    }

    private static string Vector(Vector3 v) => string.Format(CultureInfo.InvariantCulture,
        "({0:F6}, {1:F6}, {2:F6})", v.x, v.y, v.z);
}
