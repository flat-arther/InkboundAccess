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
        var clock = new SonarTrackingClock();
        Near(.5, SonarTrackingClock.Period(0, .5, 1.6, 25), "Tracking fastest endpoint at the object");
        Near(1.6, SonarTrackingClock.Period(400, .5, 1.6, 25), "Tracking slowest interval is capped");
        Near(1 / 1.3125, SonarTrackingClock.Period(12.5, .5, 1.6, 25), "Tracking interpolates frequency across the full detection range");
        for (int step = 1; step <= 250; step++)
        {
            double previous = SonarTrackingClock.Period((step - 1) * .1, .5, 1.6, 25);
            double current = SonarTrackingClock.Period(step * .1, .5, 1.6, 25);
            Near(.0055, 1 / previous - 1 / current, "Tracking frequency changes evenly at every distance");
        }
        Near(1 / 1.3125, SonarTrackingClock.Period(5, .5, 1.6, 10), "Category range overrides scale the whole frequency curve");
        clock.Restart(0);
        Check(!clock.Update(.4, 1.6) && !clock.Update(.6, .5) && clock.Update(.78, .5), "Approaching accelerates the pending pulse without restarting it");
        Near(.5, clock.CurrentPeriod, "Distance changes apply immediately without smoothing lag");
        clock.Restart(0);
        Check(!clock.Update(.25, .5) && !clock.Update(.75, 1.6) && clock.Update(1.06, 1.6), "Retreating slows the pending pulse while retaining progress");
        double atEight = SonarTrackingClock.Period(8, .1, 1.7, 25), atThree = SonarTrackingClock.Period(3, .1, 1.7, 25);
        Check(atThree > .11 && atThree < .12 && atEight > .14 && atEight < .15,
            "Player's 0.1/1.7-second endpoints produce near-fast cadence at three and eight meters");
        Check((1 / atThree) / (1 / atEight) < 1.3, "Eight-to-three-meter frequency change is gradual even with a 0.1-second fastest interval");
        clock.Restart(0); clock.Update(.01, atEight); clock.Update(.02, atThree);
        Near(atThree, clock.CurrentPeriod, "New frequency applies before the previous pulse interval elapses");
        var coarse = new SonarTrackingClock(); var fine = new SonarTrackingClock();
        coarse.Restart(0); fine.Restart(0); coarse.Update(.01, atEight); fine.Update(.01, atEight);
        bool coarsePulse = coarse.Update(1.01, atThree), finePulse = false;
        for (int step = 1; step <= 100; step++) finePulse |= fine.Update(.01 + step * .01, atThree);
        Near(coarse.CurrentPeriod, fine.CurrentPeriod, "Cadence is independent of frame rate");
        Check(coarsePulse && finePulse, "Integrated pulse progress agrees across frame rates");
        clock.Restart(0);
        int fastPulses = 0; double lastFastPulse = -1;
        for (int tick = 1; tick <= 1000; tick++)
            if (clock.Update(tick * .001, .1))
            {
                double now = tick * .001;
                if (lastFastPulse >= 0) Check(Math.Abs(now - lastFastPulse - .1) <= .0011, "0.1-second timer actually produces 0.1-second pulse spacing");
                lastFastPulse = now; fastPulses++;
            }
        Check(fastPulses >= 9 && fastPulses <= 10, "Fastest tracking produces ten pulses per second within frame precision");
        clock.Restart(0); clock.Update(.25, .5); clock.Pause(100);
        Check(!clock.Update(100.1, .5) && clock.Update(100.26, .5), "Suspension freezes tracking progress");
        clock.Restart(0);
        Check(clock.Update(100, .5) && !clock.Update(100.001, .5), "Tracking stalls never produce a catch-up burst");
        clock.Restart(0);
        Check(!clock.Update(.1, .5), "Replacement target starts with independent progress");
        for (int id = -100; id <= 100; id++)
        {
            float pitch = SonarTrackingClock.Pitch(id);
            Check(pitch >= Math.Pow(2, -.751 / 12) && pitch <= Math.Pow(2, .751 / 12), "Identity pitch stays inside small offset band");
            Check(pitch == SonarTrackingClock.Pitch(id), "Identity pitch remains stable");
        }
        Check(SonarTrackingClock.Pitch(42) != SonarTrackingClock.Pitch(43), "Nearby IDs have different pitch offsets");
        var steady = new SonarField { NearPeriod = 1.6, FarPeriod = 1.6 };
        Near(steady.PeriodFor(1), steady.PeriodFor(50), "Loop cadence is independent of distance");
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
