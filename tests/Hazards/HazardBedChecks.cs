using System;
using InkboundAccess.Exploration;

static class HazardBedChecks
{
    internal static void Run()
    {
        int checks = 0;
        void Check(bool ok, string message)
        { if (!ok) throw new Exception(message); checks++; }
        var bed = new HazardBed();
        Check(bed.Update(false, 100, 1) == 1, "Inactive bed resets stale damage pitch");
        Check(bed.Update(true, 0, 1) == 1, "Status-only or immune coverage keeps the base pitch");
        Check(bed.Update(true, -10, 1) == 1, "Negative estimates cannot lower the base pitch");
        float previous = 1;
        foreach (int damage in new[] { 1, 5, 10, 20, 30, 40, 50 })
        {
            float level = new HazardBed().Update(true, damage, 5);
            Check(level > previous && level <= 4, "More damage raises pitch within two octaves");
            previous = level;
        }
        float low = new HazardBed().Update(true, 10, 5);
        float overlap = new HazardBed().Update(true, 10 + 10, 5);
        Check(overlap > low, "Overlapping attacks raise pitch through summed damage");
        float higher = new HazardBed().Update(true, 40, 5);
        Check(higher / overlap > 1.7f, "20 to 40 damage has a clearly separated pitch");
        Check(Math.Abs(12 * Math.Log(overlap / low, 2) - 4.8) < .001, "Each 10 damage adds 4.8 semitones");
        Check(new HazardBed().Update(true, 25, 5) == 2, "25 damage raises the bed by one octave");
        Check(new HazardBed().Update(true, int.MaxValue, 5) == 4, "Extreme damage caps at two octaves");
        float rising = bed.Update(true, 100, .05f);
        Check(rising > 1 && rising < new HazardBed().Update(true, 100, 5), "Damage increases blend gradually");
        float falling = bed.Update(true, 0, .05f);
        Check(falling > 1 && falling < rising, "Damage decreases blend gradually while covered");
        var oneStep = new HazardBed(); var twoSteps = new HazardBed();
        float one = oneStep.Update(true, 20, .1f);
        twoSteps.Update(true, 20, .05f);
        Check(Math.Abs(one - twoSteps.Update(true, 20, .05f)) < .0001f, "Smoothing follows elapsed time");
        Check(bed.Update(false, 100, .01f) == 1, "Leaving danger or disabling the bed resets pitch immediately");
        Check(bed.Update(true, 0, 0) == 1, "Reentry starts at base pitch without stale damage");
        Console.WriteLine($"PASS: {checks} damage-based hazard bed checks.");
    }
}
