using System;
using InkboundAccess.Exploration;

static class HazardTransitionChecks
{
    static int checks;
    static void Check(bool value, string message)
    { if (!value) throw new Exception(message); checks++; }

    internal static void Run()
    {
        var queue = new HazardTransitions();
        queue.Update(Array.Empty<string>());
        Check(!queue.TryNext(0, out _, out _), "Initial clear ground stays silent");
        queue.Update(new[] { "c", "a", "b", "a" });
        Check(queue.TryNext(0, out bool enter, out float first) && enter, "Initial coverage starts entry sequence");
        Check(!queue.TryNext(.05f, out _, out _), "Stack cues are spaced apart");
        Check(queue.TryNext(.11f, out enter, out float second) && enter && second > first, "Second source raises pitch");
        Check(queue.TryNext(.22f, out enter, out float third) && enter && third > second, "Third source raises pitch");
        Check(!queue.TryNext(.33f, out _, out _), "Duplicate source and unchanged coverage do not repeat");
        queue.Update(new[] { "a" });
        Check(queue.TryNext(.44f, out enter, out float down) && !enter && down == second, "Three to one descends through level two");
        Check(queue.TryNext(.55f, out enter, out down) && !enter && down == first, "Three to one ends at level one");
        queue.Update(new[] { "d" });
        Check(queue.TryNext(.66f, out enter, out down) && !enter && down == 1, "Equal-count replacement sounds departure first");
        Check(queue.TryNext(.77f, out enter, out float up) && enter && up == first, "Equal-count replacement sounds arrival next");
        queue.Update(new[] { "d", "e", "f" });
        queue.Update(new[] { "d" });
        Check(!queue.TryNext(.88f, out _, out _), "Reversed unheard entries are discarded");
        queue.Update(Array.Empty<string>());
        queue.Update(new[] { "d" });
        Check(!queue.TryNext(.99f, out _, out _), "Reversed unheard departure is discarded");
        queue.Update(Array.Empty<string>());
        Check(queue.TryNext(1.1f, out enter, out down) && !enter && down == 1, "Source removal sounds final clear note");
        queue.Update(new[] { "pending" });
        queue.Clear();
        Check(!queue.TryNext(2, out _, out _), "Suspension clears pending cues without a false leave");
        queue.Update(new[] { "new-context" });
        Check(queue.TryNext(2, out enter, out up) && enter && up == first, "Fresh context starts at level one");
        Console.WriteLine($"PASS: {checks} stacked hazard transition checks.");
    }
}
