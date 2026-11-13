using System;
using System.Collections.Generic;
using InkboundAccess.Exploration;

static class SonarChecks
{
    static int checks;
    static void Check(bool value, string label) { if (!value) throw new Exception(label); checks++; }
    static SonarField.Candidate Item(int id, string cue = "enemy", double distance = 1) =>
        new SonarField.Candidate { Id = id, Cue = cue, Distance = distance };
    static void Near(double a, double b, string label) => Check(Math.Abs(a - b) < 1e-7, label);
    internal static void Run()
    {
        var field = new SonarField();
        Near(.5, field.PeriodFor(0), "Close distance clamps to near cadence");
        Near(1.6, field.PeriodFor(25), "Far endpoint");
        Near(1.6, field.PeriodFor(200), "Far distance clamps");
        Near(1.05, field.PeriodFor(5), "Logarithmic midpoint");
        Near(1.05, field.PeriodFor(10, 100), "Category range determines logarithmic cadence");
        Near(1.6, field.PeriodFor(10, 10), "Category range sets its far endpoint");
        var reviewed = new List<SonarField.Candidate> { new SonarField.Candidate { Id = 42, Cue = "review", Distance = 10, Range = 10 } };
        field.Played(42, "review", 10, 10, 0);
        Check(field.Update(reviewed, .1).Count == 0, "Review does not immediately double with an automatic pulse");
        Check(field.Update(reviewed, 1.59).Count == 0, "Review waits full category interval");
        Check(field.Update(reviewed, 1.61).Count == 1, "Automatic pulse resumes after review interval");
        field.Reset();
        var items = new List<SonarField.Candidate> { Item(1), Item(2) };
        Check(field.Update(items, 0).Count == 0, "Arrivals seed without a simultaneous chord");
        Check(field.Update(items, 2).Count == 1, "Same-cue overdue pulses are separated");
        Check(field.Update(items, 2.03).Count == 0, "Actual collision window enforced");
        Check(field.Update(items, 2.07).Count == 1, "Deferred same-cue entity remains audible");
        Check(field.Update(items, 100).Count == 1, "Long stall produces one pulse per cue, no catch-up burst");
        Check(field.Update(items, 100.01).Count == 0, "Stall does not machine-gun on next frame");
        field.Reset(); items[1] = Item(2, "loot");
        field.Update(items, 0);
        Check(field.Update(items, 2).Count == 2, "Different categories have independent cadence");
        field.Reset(); items = new List<SonarField.Candidate> { Item(7) };
        field.Update(items, 0); field.Update(new List<SonarField.Candidate>(), .1);
        Check(field.Update(items, 1).Count == 1, "Brief disappearance preserves phase");
        field.Update(new List<SonarField.Candidate>(), 5);
        Check(field.Update(items, 6).Count == 0, "Expired entity is seeded anew");
        field.Reset(); Check(field.Update(items, 100).Count == 0, "Context reset forgets old due times");
        var schedule = new List<int>();
        for (int i = 1; i <= 100; i++) items.Add(Item(i + 100));
        field.Reset(); field.Update(items, 0);
        var heard = new HashSet<int>(); double last = -1;
        for (int i = 1; i <= 1000; i++)
        {
            double now = i * .01;
            var fired = field.Update(items, now);
            Check(fired.Count <= 1, "Crowded same-cue field stays serialized");
            if (fired.Count == 0) continue;
            Check(last < 0 || now - last >= .06 - 1e-8, "Crowded actual spacing");
            last = now; heard.Add(fired[0]); schedule.Add(fired[0]);
        }
        Check(heard.Count == items.Count, "Dense field does not starve distant entities");
        field.Reset(); var replay = new List<int>(); field.Update(items, 0);
        for (int i = 1; i <= 1000; i++) replay.AddRange(field.Update(items, i * .01));
        Check(string.Join(",", schedule) == string.Join(",", replay), "Stable entity phases give reproducible scheduling");
        Console.WriteLine($"Sonar scheduler checks passed: {checks}");
    }
}
