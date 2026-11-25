using System;
using InkboundAccess.Localization;

namespace InkboundAccess.Combat
{
    internal static class HealthReadout
    {
        internal static int Percent(int hp, int maxHp)
        {
            if (hp <= 0 || maxHp <= 0) return 0;
            if (hp >= maxHp) return 100;
            // Whole percentages, without rounding a living player to zero or
            // an injured player to full health. Use long arithmetic for large HP.
            return Math.Max(1, Math.Min(99, (int)(((long)hp * 100 + maxHp / 2) / maxHp)));
        }

        internal static Message Current(int hp, int maxHp, bool percentage, bool detailed)
            => maxHp <= 0 ? Message.Raw(null) : percentage
                ? Message.Localized(Loc.Table, "health.percent_left", new { percent = Percent(hp, maxHp) })
                : Message.Localized(Loc.Table, detailed ? "binding.hp" : "preview.hp", new { hp, max = maxHp });

        internal static Message Remaining(int hp, int maxHp, bool percentage)
            => maxHp <= 0 ? Message.Raw(null) : percentage
                ? Message.Localized(Loc.Table, "health.percent_left", new { percent = Percent(hp, maxHp) })
                : Message.Localized(Loc.Table, "preview.hp_after", new { hp });
    }
}
