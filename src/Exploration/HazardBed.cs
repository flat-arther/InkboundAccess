using System;

namespace InkboundAccess.Exploration
{
    // Damage controls only the inside bed, never the directional pointers or transition cues.
    internal sealed class HazardBed
    {
        private float _semitones;

        internal float Update(bool active, int damage, float elapsed)
        {
            if (!active) { _semitones = 0; return 1; }
            float amount = Math.Min(50, Math.Max(0, damage));
            // Two octaves across 0..50 damage, smoothed in musical intervals.
            float target = 24 * amount / 50;
            float blend = (float)(1 - Math.Exp(-Math.Max(0, elapsed) / .12));
            _semitones += (target - _semitones) * blend;
            return (float)Math.Pow(2, _semitones / 12);
        }
    }
}
