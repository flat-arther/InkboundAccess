using System;
using InkboundAccess.Exploration;

static class HazardTransitionChecks
{
    static int checks;
    static void Check(bool value, string message)
    { if (!value) throw new Exception(message); checks++; }

    internal static void Run()
    {
        Check(HazardTransitions.CursorPitch(1) == 1f, "One cursor danger layer plays at original pitch");
        Check(Math.Abs(HazardTransitions.CursorPitch(2) - Math.Pow(2, 1.0 / 6)) < .00001,
            "Second cursor layer adds two semitones");
        Check(HazardTransitions.CursorPitch(7) == 2f && HazardTransitions.CursorPitch(14) == 4f,
            "Cursor pitch rises an octave per six extra layers and caps at two octaves");
        var queue = new HazardTransitions();
        void Update(params string[] keys) => queue.Update(keys);
        Update();
        Check(!queue.TryNext(0, out _, out _), "Initial clear ground stays silent");
        Update("c", "a", "b", "a");
        Check(queue.TryNext(0, out bool enter, out float first) && enter, "Initial coverage starts entry sequence");
        Check(!queue.TryNext(.05f, out _, out _), "Stack cues are spaced apart");
        Check(queue.TryNext(.11f, out enter, out float second) && enter && second > first, "Second source raises pitch");
        Check(queue.TryNext(.22f, out enter, out float third) && enter && third > second, "Third source raises pitch");
        Check(!queue.TryNext(.33f, out _, out _), "Duplicate source and unchanged coverage do not repeat");
        Update("a");
        Check(queue.TryNext(.44f, out enter, out float down) && !enter && down == second, "Three to one descends through level two");
        Check(queue.TryNext(.55f, out enter, out down) && !enter && down == first, "Three to one ends at level one");
        Update("d");
        Check(queue.TryNext(.66f, out enter, out down) && !enter && down == 1, "Equal-count replacement sounds departure first");
        Check(queue.TryNext(.77f, out enter, out float up) && enter && up == first, "Equal-count replacement sounds arrival next");
        Update("d", "e", "f");
        Update("d");
        Check(!queue.TryNext(.88f, out _, out _), "Reversed unheard entries are discarded");
        Update();
        Update("d");
        Check(!queue.TryNext(.99f, out _, out _), "Reversed unheard departure is discarded");
        Update();
        Check(queue.TryNext(1.1f, out enter, out down) && !enter && down == 1, "Source removal sounds final clear note");
        Update("pending");
        queue.Clear();
        Check(!queue.TryNext(2, out _, out _), "Suspension clears pending cues without a false leave");
        Update("new-context");
        Check(queue.TryNext(2, out enter, out up) && enter && up == first, "Fresh context starts at level one");
        queue.Clear();
        Update("circle:outer");
        Check(queue.TryNext(3, out enter, out up) && enter && up == first, "Entering the outer band adds one layer");
        Update("circle:outer", "circle:inner");
        Check(queue.TryNext(3.2f, out enter, out up) && enter && up == second, "Stepping inward adds one layer");
        Check(!queue.TryNext(3.4f, out _, out _), "Stepping inward leaves the outer layer active");
        Update("circle:outer");
        Check(queue.TryNext(3.6f, out enter, out down) && !enter && down == first, "Stepping outward drops one layer");
        Check(!queue.TryNext(3.8f, out _, out _), "Stepping outward plays only the leave cue");
        Update();
        Check(queue.TryNext(4, out enter, out down) && !enter && down == 1, "Leaving the circle sounds clear ground");
        Console.WriteLine($"PASS: {checks} stacked hazard transition checks.");
    }
}
