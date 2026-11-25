using System.Collections.Generic;
using System.Linq;

namespace InkboundAccess.Events
{
    // Stable topological grouping of copied outcomes. Reads include the native action's
    // caster, attached target and proc context; writes name the affected unit. A fact
    // without known participants is a fence, not an invitation to guess independence.
    internal static class EventOrder
    {
        internal static bool Depends(LogFact earlier, LogFact later)
        {
            // Native per-unit bookkeeping is a global fence for damage, but
            // independent status summaries may cross it. Retain the affected
            // unit and action participants so real status dependencies survive.
            if (earlier.ScopedBarrier && IsStatus(later) || later.ScopedBarrier && IsStatus(earlier))
                return earlier.ReadUnits == null || later.ReadUnits == null || Overlaps(earlier, later);
            if (earlier.ReadUnits == null || later.ReadUnits == null
                || Fence(earlier) || Fence(later)) return true;
            if (earlier.Kind == "damage" && later.Kind == "damage" && earlier.TargetId == later.TargetId
                && earlier.AdditiveDamage && later.AdditiveDamage && SiblingCauses(earlier.Cause, later.Cause)) return false;
            return Overlaps(earlier, later);
        }

        private static bool IsStatus(LogFact fact) => fact.Kind == "gain" || fact.Kind == "loss";

        private static bool Overlaps(LogFact earlier, LogFact later)
            => earlier.TargetId == later.TargetId
                || later.ReadUnits.Contains(earlier.TargetId)
                || earlier.ReadUnits.Contains(later.TargetId);

        private static bool SiblingCauses(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) || a == b
                || a.StartsWith(b + "/", System.StringComparison.Ordinal)
                || b.StartsWith(a + "/", System.StringComparison.Ordinal)) return false;
            int left = a.IndexOf('/'), right = b.IndexOf('/');
            return left > 0 && right > 0 && a.Substring(0, left) == b.Substring(0, right);
        }

        private static bool Fence(LogFact fact) => fact.Kind == "notification" || fact.Kind == "instruction"
            || fact.Kind == "use" || fact.Kind == "currency_gain" || fact.Kind == "currency_loss"
            || fact.Kind == "order_barrier";

        internal static List<LogFact> Select(List<LogFact> pending, System.Func<LogFact, bool> compatible)
        {
            var selected = new List<LogFact>();
            var skipped = new List<LogFact>();
            foreach (var fact in pending)
            {
                if (compatible(fact) && !skipped.Any(previous => Depends(previous, fact))) selected.Add(fact);
                else if (fact.ScopedBarrier && selected.Count > 0 && selected.All(IsStatus)
                    && !selected.Any(previous => Depends(previous, fact)))
                {
                    // This silent boundary can precede the selected independent
                    // statuses. It must not then block its own following status
                    // from joining them. Other skipped outcomes still constrain it.
                }
                else skipped.Add(fact);
            }
            return selected;
        }
    }
}
