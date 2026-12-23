using System;
using System.Reflection;
using InkboundAccess;
using InkboundAccess.UI;
using ShinyShoe;

// Exercise the game's actual patched focus callback without requiring foreground input.
public static class InkboundProbe
{
    public static string Run()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var assembly = typeof(Plugin).Assembly;
        var app = (ClientApplicationState)assembly.GetType("InkboundAccess.Exploration.WorldModel")
            .GetField("Application", flags).GetValue(null);
        var nav = assembly.GetType("InkboundAccess.Exploration.NavigationCursor");
        var active = nav.GetProperty("Active", flags);
        if (!(bool)active.GetValue(null, null)) throw new Exception("Run in active gameplay.");
        var focus = UIManager.Instance.FocusedWidget;
        var input = app.Input;
        bool hadFocus = input.AppHasFocus, pending = input.ShouldRegainFocus;
        var system = new ShinyShoe.InputSystem();
        var comps = new ShinyShoe.InputSystem.Components { input = input };
        try
        {
            for (int i = 0; i < 3; i++)
            {
                system.OnApplicationFocus(false, comps);
                if (input.AppHasFocus || (bool)active.GetValue(null, null))
                    throw new Exception("Gameplay remained active after focus loss.");
                system.OnApplicationFocus(true, comps);
                if (!input.AppHasFocus || input.ShouldRegainFocus || !(bool)active.GetValue(null, null))
                    throw new Exception("Gameplay did not recover without native input.");
            }
            if (!ReferenceEquals(focus, UIManager.Instance.FocusedWidget))
                throw new Exception("Focus callback changed the accessible screen.");
            return "PASS: three focus loss/return cycles; gameplay disabled outside, restored on return without native input; accessible screen unchanged.";
        }
        finally { input.AppHasFocus = hadFocus; input.ShouldRegainFocus = pending; }
    }
}
