using System;
using System.Collections.Generic;
using InkboundAccess.Exploration;

static class SonarChecks
{
    static int checks;
    static void Check(bool value, string label) { if (!value) throw new Exception(label); checks++; }
    static SonarField.Candidate Item(int id, double interval = 1, string category = "Loot") =>
        new SonarField.Candidate { Id = id, Interval = interval, Category = category };
    static void Near(double a, double b, string label) => Check(Math.Abs(a - b) < 1e-7, label);
    internal static void Run()
    {
        var clock = new SonarTrackingClock();
        Near(.5, SonarTrackingClock.Period(0, .5, 1.6, 25), "Tracking fastest endpoint at the object");
        Near(1.6, SonarTrackingClock.Period(400, .5, 1.6, 25), "Tracking slowest interval is capped");
        Near(1 / (.625 + 1.375 * .1), SonarTrackingClock.Period(20, .5, 1.6, 20), "Response distance covers ninety percent of frequency change");
        for (int step = 1; step <= 250; step++)
        {
            double previous = SonarTrackingClock.Period((step - 1) * .1, .5, 1.6, 25);
            double current = SonarTrackingClock.Period(step * .1, .5, 1.6, 25);
            Check(current > previous && current <= 1.6, "Tracking continues slowing smoothly without a fixed-speed zone");
        }
        Near(SonarTrackingClock.Period(5, .5, 1.6, 10), SonarTrackingClock.Period(10, .5, 1.6, 20), "Response distance scales cadence independently of audibility");
        Check(SonarTrackingClock.Period(5, .5, 1.6, 10) > SonarTrackingClock.Period(5, .5, 1.6, 40), "Smaller response distance slows tracking over a shorter walk");
        Check(SonarTrackingClock.Period(30, .5, 1.6, 20) > SonarTrackingClock.Period(20, .5, 1.6, 20), "Cadence keeps changing beyond the response distance");
        clock.Restart(0);
        Check(!clock.Update(.4, 1.6) && !clock.Update(.6, .5) && clock.Update(.78, .5), "Approaching accelerates the pending pulse without restarting it");
        Near(.5, clock.CurrentPeriod, "Distance changes apply immediately without smoothing lag");
        clock.Restart(0);
        Check(!clock.Update(.25, .5) && !clock.Update(.75, 1.6) && clock.Update(1.06, 1.6), "Retreating slows the pending pulse while retaining progress");
        double atEight = SonarTrackingClock.Period(8, .1, 1.7, 20), atThree = SonarTrackingClock.Period(3, .1, 1.7, 20);
        Check(atThree > .13 && atThree < .14 && atEight > .23 && atEight < .24,
            "Player endpoints respond over the configured twenty-meter distance");
        Check((1 / atThree) / (1 / atEight) < 1.8, "Eight-to-three-meter frequency change is continuous even with a 0.1-second fastest interval");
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
        var fresh = new SonarField();
        var alone = new List<SonarField.Candidate> { Item(42, .45) };
        var arrivals = new List<SonarField.Candidate>();
        for (int id = 0; id < 100; id++) arrivals.Add(Item(id, .45));
        Check(fresh.Update(arrivals, 0).Count == 0, "No first-frame burst");
        var heard = new HashSet<int>();
        double last = -1;
        for (int tick = 1; tick <= 18000; tick++)
        {
            double now = tick * .001;
            foreach (int id in fresh.Update(arrivals, now))
            {
                Check(now - last >= .079 - 1e-8, "80 ms same-kind scheduling within tick resolution");
                last = now;
                heard.Add(id);
            }
        }
        Check(heard.Count == 100, "Crowded field gives every source a turn");
        // Tarnished Vault, Potion Supply and Uncommon Augment in the Proving Grounds.
        fresh.Reset();
        var loot = new List<SonarField.Candidate> {
            Item(42, .8), Item(40, .8), Item(34, .8) };
        last = -1;
        int steady = 0, gaps = 0;
        for (int tick = 0; tick <= 12000; tick++)
        {
            double now = tick * .001;
            if (!fresh.Update(loot, now).Contains(40)) continue;
            if (last >= 0)
            {
                gaps++;
                if (Math.Abs(now - last - .8) < .002) steady++;
            }
            last = now;
        }
        Check(gaps >= 14 && steady == gaps, "Nearby loot preserves the vault’s 800 ms rhythm");
        fresh.Reset();
        var pair = new List<SonarField.Candidate> { Item(0, .14), Item(1, .14, "Travel") };
        fresh.Update(pair, 0);
        Check(fresh.Update(pair, .139).Count == 2, "Different categories schedule independently");
        pair[0] = Item(0, .8);
        Check(fresh.Update(pair, .141).Contains(0), "Pending beat keeps its deadline");
        Check(!fresh.Update(pair, .93).Contains(0) && fresh.Update(pair, .941).Contains(0),
            "Next beat uses the updated interval on the original timing grid");
        fresh.Reset();
        fresh.Update(arrivals, 0);
        Check(fresh.Update(arrivals, 20).Count == 100, "One overdue pulse for each source after a stall");

        var paused = new SonarField();
        var reference = new SonarField();
        foreach (var field in new[] { paused, reference })
        {
            field.Update(arrivals, 0);
            field.Update(arrivals, .125);
        }
        paused.Suspend();
        paused.Suspend();
        Check(paused.Update(arrivals, 60.125).Count == 0, "Resume after a long pause has no catch-up burst");
        for (int frame = 1; frame <= 320; frame++)
        {
            double time = .125 + frame / 64d;
            Check(new HashSet<int>(reference.Update(arrivals, time)).SetEquals(paused.Update(arrivals, time + 60)),
                "Every source retains its staggered deadline after focus returns");
        }

        var gap = new SonarField(); var uninterrupted = new SonarField();
        gap.Update(alone, 0); uninterrupted.Update(alone, 0);
        gap.Update(new List<SonarField.Candidate>(), .1);
        Check(gap.Update(alone, .2).Contains(42) == uninterrupted.Update(alone, .2).Contains(42), "Brief visibility gaps preserve the pending timer");
        gap.Update(new List<SonarField.Candidate>(), 5);
        Check(gap.Update(alone, 6).Count == 0, "Expired emitters start with a fresh independent phase");
        Check(gap.Update(alone, 100).Count == 1 && gap.Update(alone, 100.0001).Count == 0, "Stalls emit once without a backlog burst");
        Console.WriteLine($"Sonar scheduler checks passed: {checks}");
    }
}
