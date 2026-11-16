using System;
using System.Collections.Generic;
using InkboundAccess.Exploration;

static class SonarChecks
{
    static int checks;
    static void Check(bool value, string label) { if (!value) throw new Exception(label); checks++; }
    static SonarField.Candidate Item(int id, string group = "enemy", double distance = 1, string cue = "tone") =>
        new SonarField.Candidate { Id = id, Cue = cue, Group = group, Distance = distance, Range = 25 };
    static void Near(double a, double b, string label) => Check(Math.Abs(a - b) < 1e-7, label);
    internal static void Run()
    {
        var field = new SonarField();
        Near(.5, field.PeriodFor(0), "Near cadence clamps at two meters");
        Near(1.6, field.PeriodFor(25), "Far cadence is 1.6 seconds at 25 meters");
        Near(1.6, field.PeriodFor(200), "Beyond 25 meters cadence remains at far endpoint");
        Near(1.05, field.PeriodFor(Math.Sqrt(50)), "Slower endpoints retain logarithmic interpolation");
        var items = new List<SonarField.Candidate> { Item(42, distance: 25) };
        field.Played(42, "tone", 25, 25, 0, "enemy");
        for (int step = 1; step <= 7; step++)
        {
            items[0] = Item(42, distance: 1);
            Check(field.Update(items, step * .1).Count == 0, "Moving closer preserves the already pending pulse");
        }
        Check(field.Update(items, 1.6).Count == 1, "Movement does not reseed the timer");
        Check(field.Update(items, 2.09).Count == 0, "Next pulse uses the new near cadence");
        Check(field.Update(items, 2.101).Count == 1, "Near pulse resumes on the entity phase grid");
        field.Reset();
        Check(field.Update(items, 0).Count == 0, "Arrival seeds without firing on the first frame");
        Check(field.Update(items, 100).Count == 1, "Stall fires once per entity");
        Check(field.Update(items, 100.00001).Count == 0, "Stall produces no catch-up burst");
        field.Reset(); field.Update(items, 0);
        field.Update(new List<SonarField.Candidate>(), .1);
        Check(field.Update(items, 1).Count == 1, "Brief disappearance retains phase");
        field.Update(new List<SonarField.Candidate>(), 5);
        Check(field.Update(items, 6).Count == 0, "Expired identity is reseeded");

        // Different cue files in the same category share scheduled staggering.
        field.Reset(); items = new List<SonarField.Candidate> { Item(1, cue: "a"), Item(2, cue: "b") };
        field.Update(items, 0);
        double last = -1;
        var heard = new HashSet<int>();
        for (int tick = 1; tick <= 2000; tick++)
        {
            double now = tick * .001;
            var fired = field.Update(items, now);
            Check(fired.Count <= 1, "Modest same-category field has separate starts");
            if (fired.Count == 0) continue;
            Check(last < 0 || now - last >= .039, "Same-category schedules are staggered by 40 ms within frame precision");
            last = now; heard.Add(fired[0]);
        }
        Check(heard.Count == 2, "Both objects remain audible");
        field.Reset(); items[1] = Item(2, "loot");
        field.Update(items, 0);
        Check(field.Update(items, 2).Count == 2, "Overdue objects each fire, independent of cue duration or other categories");

        // Dense scheduling is bounded like Grimdark; spacing is best-effort, not a hard playback lock.
        items.Clear();
        for (int id = 1; id <= 100; id++) items.Add(Item(id));
        var schedule = new List<int>(); heard.Clear(); field.Reset(); field.Update(items, 0);
        for (int tick = 1; tick <= 1000; tick++)
            foreach (int id in field.Update(items, tick * .01)) { schedule.Add(id); heard.Add(id); }
        Check(heard.Count == 100, "Bounded crowd staggering does not silence objects");
        field.Reset(); field.Update(items, 0); var replay = new List<int>();
        for (int tick = 1; tick <= 1000; tick++) replay.AddRange(field.Update(items, tick * .01));
        Check(string.Join(",", schedule) == string.Join(",", replay), "Stable identities reproduce the phase schedule");
        Console.WriteLine($"Sonar scheduler checks passed: {checks}");
    }
}
