using System;
using System.Reflection;
using FixedPointy;
using InkboundAccess;

public static class InkboundProbe
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    public static string Run()
    {
        var type = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.CursorFeedback");
        var feedback = Activator.CreateInstance(type, true);
        var move = type.GetMethod("MoveTo", Instance);
        var settled = type.GetMethod("IsSettled", Instance);
        var revision = type.GetProperty("Revision", Instance);
        Action<FixVec2, bool> place = (position, force) => move.Invoke(feedback, new object[] { position, force, false });
        Func<bool, bool> ready = held => (bool)settled.Invoke(feedback, new object[] { held });
        Func<int> version = () => (int)revision.GetValue(feedback, null);
        var tiny = new FixVec2(Fix.Epsilon, 0);
        place(tiny, false);
        Check(version() == 1, "Smallest cursor motion was ignored");
        Check(!ready(true), "Cursor read while arrows were held");
        Check(ready(false), "Cursor was not ready immediately on release");
        place(tiny, false);
        Check(version() == 1, "Stationary cursor created another announcement revision");
        place(tiny + tiny, false);
        Check(version() == 2 && ready(false), "A second tiny movement was suppressed by display rounding");
        place(FixVec2.Zero, false);
        Check(version() == 3, "Returning to the previous position did not request a read");
        place(FixVec2.Zero, true);
        Check(version() == 4 && ready(false), "Scanner placement did not produce one settled revision");
        return "PASS: smallest movement, held-arrow silence, immediate release readout, stationary silence, repeated tiny motion, return movement, and forced scanner placement.";
    }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
