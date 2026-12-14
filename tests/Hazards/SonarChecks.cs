using System;
using System.Collections.Generic;
using InkboundAccess.Exploration;

static class SonarChecks
{
    static int checks;
    static void Check(bool value, string label) { if (!value) throw new Exception(label); checks++; }
    static SonarField.Candidate Item(int id, double interval = 1, string file = "shared.wav", string category = null) => new SonarField.Candidate { Id = id, Interval = interval, SoundFile = file, Category = category ?? file };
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
        for (int id = -100; id <= 100; id++)
        {
            float pitch = SonarTrackingClock.Pitch(id);
            Check(pitch >= Math.Pow(2, -.751 / 12) && pitch <= Math.Pow(2, .751 / 12), "Identity pitch stays inside small offset band");
            Check(pitch == SonarTrackingClock.Pitch(id), "Identity pitch remains stable");
        }
        Check(SonarTrackingClock.Pitch(42) != SonarTrackingClock.Pitch(43), "Nearby IDs have different pitch offsets");
        var solo = new SonarField(); var crowded = new SonarField(); var reversed = new SonarField();
        var alone = new List<SonarField.Candidate> { Item(42, .45, "pickup.wav") };
        var many = new List<SonarField.Candidate> { Item(1, 1.8, "service.wav"), Item(42, .45, "pickup.wav"), Item(9, .45), Item(8, 1.5) };
        var reverse = new List<SonarField.Candidate>(many); reverse.Reverse();
        solo.Update(alone, 0); crowded.Update(many, 0); reversed.Update(reverse, 0);
        var lastPulse = new Dictionary<int, double>();
        int pickupPulses = 0, servicePulses = 0;
        for (int tick = 1; tick <= 10000; tick++)
        {
            double now = tick * .001;
            bool isolatedPulse = solo.Update(alone, now).Contains(42);
            var fired = crowded.Update(many, now);
            Check(isolatedPulse == fired.Contains(42), "Other files never move an emitter's deadline");
            var otherOrder = reversed.Update(reverse, now);
            Check(new HashSet<int>(fired).SetEquals(otherOrder), "Collection order never changes emitter timing");
            foreach (int id in fired)
            {
                if (id == 42)
                {
                    pickupPulses++;
                    if (lastPulse.TryGetValue(id, out double previous))
                    {
                        double elapsed = now - previous;
                        Near(elapsed, .45, "Uncontested loops keep their fixed period");
                    }
                }
                if (id == 1) servicePulses++;
                lastPulse[id] = now;
            }
        }
        Check(pickupPulses > servicePulses * 3, "Temporary pickup timers are independent of slower service reminders");
        var fresh = new SonarField();
        var arrivals = new List<SonarField.Candidate>();
        for (int id = 0; id < 100; id++) arrivals.Add(Item(id, id % 2 == 0 ? .45 : 1.8));
        Check(fresh.Update(arrivals, 0).Count == 0, "Arrival initializes emitters without a simultaneous burst");
        var heard = new HashSet<int>();
        double last = -1;
        for (int tick = 1; tick <= 2200; tick++)
        {
            double now = tick * .01;
            var fired = fresh.Update(arrivals, now);
            Check(fired.Count <= 1, "Only one start per file per frame");
            if (fired.Count == 0) continue;
            Check(now - last >= .2 - 1e-8, "Shared files maintain 200 ms spacing across different intervals");
            last = now;
            heard.Add(fired[0]);
        }
        Check(heard.Count == 100, "Every overdue source gets a turn in a crowded field");

        fresh.Reset();
        fresh.Update(many, 0);
        Check(fresh.Update(many, 10).Count == 3, "After a stall different files can play together");
        Check(fresh.Update(many, 10.199).Count == 0, "Overdue identical starts remain blocked");
        Check(fresh.Update(many, 10.2).Count == 1, "Deferred start plays when the file becomes available");
        fresh.Reset();
        fresh.Update(alone, 0);
        solo.Reset();
        solo.Update(alone, 0);
        for (int tick = 1; tick <= 1000; tick++)
            Check(fresh.Update(alone, tick * .001).Count == solo.Update(alone, tick * .001).Count,
                "Resets clear collision history and restore stable offsets");

        var loot = new List<SonarField.Candidate> { Item(17, 2.5, "potion.wav", "Loot"),
            Item(18, 2.5, "augment.wav", "Loot"), Item(19, 1.6, "exit.wav", "Travel") };
        fresh.Reset();
        fresh.Update(loot, 0);
        var burst = fresh.Update(loot, 5);
        Check(burst.Count == 2 && burst.Contains(19), "Travel remains independent of simultaneous Loot deadlines");
        int pending = burst.Contains(17) ? 18 : 17;
        Check(fresh.Update(loot, 5.199).Count == 0 && fresh.Update(loot, 5.2).Contains(pending),
            "Potion and Augment starts are staggered by 200 ms without dropping either");
        var shared = new List<SonarField.Candidate> { Item(1, 1.8, "object.wav", "Services"),
            Item(2, 1.8, "object.wav", "Other") };
        fresh.Reset();
        fresh.Update(shared, 0);
        Check(fresh.Update(shared, 3).Count == 1 && fresh.Update(shared, 3.19).Count == 0
            && fresh.Update(shared, 3.21).Count == 1, "A file shared across categories retains its own spacing");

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
