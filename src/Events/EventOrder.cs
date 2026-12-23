using System.Collections.Generic;
using System.Linq;

namespace InkboundAccess.Events
{
    // Stable topological grouping of copied outcomes. Reads include the native action's
    // caster, attached target and proc context; writes name the affected unit. A fact
    // without known participants is a fence, not an invitation to guess independence.
    internal static class EventOrder
    {
        internal static string Root(string path)
        {
            int separator = path.IndexOf('/');
            return separator < 0 ? path : path.Substring(0, separator);
        }

        internal static bool Depends(LogFact earlier, LogFact later)
        {
            // Silent bookkeeping cannot split the reported damage of one
            // resolution. Visible outcomes remain separate dependency checks.
            if (earlier.ScopedBarrier && later.Kind == "damage" && later.Resolution != null) return false;
            if (earlier.ScopedBarrier && later.Outcome?.Kind == "summoned") return false;
            if (earlier.ScopedBarrier && later.IsImmunity) return false;
            if (earlier.ScopedBarrier && later.Outcome?.Kind == "stat" && later.Resolution != null) return false;
            if (earlier.ScopedBarrier && IsStatus(later) || later.ScopedBarrier && IsStatus(earlier))
                return earlier.ReadUnits == null || later.ReadUnits == null || Overlaps(earlier, later);
            if (earlier.ReadUnits == null || later.ReadUnits == null
                || Fence(earlier) || Fence(later)) return true;
            // An ally's bonus may reference the original target of a bounce.
            // Only the unit receiving the bonus can change the following hit.
            if (earlier.Outcome?.Kind == "stat" && later.Kind == "damage" && later.Resolution != null)
                return earlier.TargetId == later.TargetId || earlier.TargetId == later.SourceId
                    || later.ReadUnits.Contains(earlier.TargetId);
            if (earlier.Kind == "damage" && later.Kind == "damage" && earlier.TargetId == later.TargetId
                && earlier.AdditiveDamage && later.AdditiveDamage && SiblingCauses(earlier.Cause, later.Cause)) return false;
            return Overlaps(earlier, later);
        }

        private static bool IsStatus(LogFact fact) => fact.Kind == "gain" || fact.Kind == "loss";

        // Shield and status gains can trigger another copy of the same bonus.
        // Keep the total after the last trigger, before any hit that uses it.
        internal static void OrderTurnBonuses(List<LogFact> pending)
        {
            for (int i = 0; i < pending.Count; i++)
            {
                var bonus = pending[i];
                if (bonus.Outcome?.Kind != "stat" || bonus.Outcome.Amount <= 0
                    || bonus.Resolution?.StartsWith("turn-start:", System.StringComparison.Ordinal) != true) continue;
                int insert = i;
                for (int j = i - 1; j >= 0; j--)
                {
                    var earlier = pending[j];
                    if (earlier.ScopedBarrier || earlier.Kind == "shield"
                        || (earlier.Kind == "gain" && !earlier.StartsBossPhase)) continue;
                    if (earlier.TargetId != bonus.TargetId || earlier.Resolution != bonus.Resolution
                        || earlier.Category != bonus.Category || earlier.People != bonus.People
                        || !bonus.Outcome.Matches(earlier.Outcome) || earlier.Outcome.Id != bonus.Outcome.Id
                        || earlier.Outcome.StatSource != bonus.Outcome.StatSource) break;
                    insert--;
                    if (j == insert) continue;
                    pending.RemoveAt(j);
                    pending.Insert(insert, earlier);
                }
            }
        }

        // An orb can grant Will directly, refresh a binding, then grant Movement
        // through a status. Skip independent rewards only while collecting totals.
        // The skipped facts stay in the journal and retain their own filters.
        internal static bool IndependentPickupReward(LogFact total, LogFact other)
        {
            if (total.Pickup == null || other.Pickup != total.Pickup) return false;
            if (other.IsResource) return !total.IsResource || other.TargetId != total.TargetId;
            if (other.Outcome?.Kind == "stat") return total.IsResource || other.TargetId != total.TargetId;
            return IsStatus(other) || other.Kind == "shield" || other.Kind == "heal"
                || other.Kind == "critical_charge" || other.Outcome?.Kind == "ready"
                || other.Outcome?.Kind == "cooldown" || other.Outcome?.Kind == "charge";
        }

        // DamageHelper.CheckPhaseState cleanses the boss and starts its phase
        // before ApplyDamage emits the hit that reached the health threshold.
        // Restore that order locally before grouping, keeping other actions intact.
        internal static void OrderBossTransitions(List<LogFact> pending)
        {
            for (int i = 0; i < pending.Count; i++)
            {
                var phase = pending[i];
                if (!phase.StartsBossPhase) continue;
                int previous = i - 1;
                while (previous >= 0 && pending[previous].ScopedBarrier) previous--;
                if (previous >= 0 && pending[previous].Kind == "immune" && pending[previous].TargetId == phase.TargetId)
                {
                    pending.RemoveAt(previous);
                    i--;
                }

                int next = i + 1;
                while (next < pending.Count && pending[next].ScopedBarrier) next++;
                if (next == pending.Count) continue;
                var hit = pending[next];
                if (hit.Kind != "damage" || hit.TargetId != phase.TargetId || hit.Resolution == null
                    || hit.Resolution != phase.ResolutionKey) continue;

                bool Cleanup(LogFact f) => f.ScopedBarrier || (f.Kind == "loss"
                    && f.TargetId == phase.TargetId && f.ResolutionKey == hit.Resolution);
                int start = i;
                while (start > 0 && Cleanup(pending[start - 1])) start--;
                int end = next;
                while (end + 1 < pending.Count && Cleanup(pending[end + 1])) end++;
                pending.RemoveAt(next);
                pending.RemoveAt(i);
                pending.Insert(start, hit);
                pending.Insert(end, phase);
                i = end;
            }
        }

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
            var spent = pending.Count > 0 && pending[0].Kind == "damage" && pending[0].Resolution != null
                ? new HashSet<(int, string)>() : null;
            foreach (var fact in pending)
            {
                if (fact.Kind == "loss") spent?.Add((fact.TargetId, fact.EffectId));
                if (compatible(fact))
                {
                    // Within one action a stat update on the caster or recipient
                    // doesn't divide a stack list. Keep the update in the journal
                    // so later hits still follow any bonus they depend on.
                    bool continuing = IsStatus(fact) && fact.ResolutionKey != null
                        && selected.Any(s => s.TargetId == fact.TargetId && s.ResolutionKey == fact.ResolutionKey);
                    bool linked = fact.Transfer && fact.TransferFrom != 0
                        && selected.Any(hit => hit.HitId == fact.TransferFrom);
                    if (skipped.Any(previous => Blocks(previous, fact, continuing, linked)))
                    {
                        skipped.Add(fact);
                        continue;
                    }
                    // A second move of the same unit is another step, not a duplicate.
                    if (fact.IsDisplacement && selected.Any(x => x.TargetId == fact.TargetId)) break;
                    selected.Add(fact);
                }
                // A binding can apply its status between the primary and splash hits.
                // Leave the gain in the journal after damage, never crossing a reapplication.
                else if (spent != null && fact.Kind == "gain" && !fact.StartsBossPhase && fact.Resolution != null && fact.ReadUnits != null
                    && !spent.Contains((fact.TargetId, fact.EffectId))
                    && selected.Any(hit => hit.Kind == "damage" && hit.Resolution == fact.Resolution
                        && hit.TargetId == fact.TargetId && hit.Cause == fact.Resolution))
                    continue;
                // An effect can hit a different unit from the one spending its stacks
                // (Shocked). Require the same effect, resolution and participating unit.
                else if (spent != null && fact.Kind == "loss" && fact.Cause != null && fact.ReadUnits != null
                    && pending[0].Resolution == Root(fact.Cause)
                    && selected.Any(hit => hit.EffectId == fact.EffectId
                        && (hit.TargetId == fact.TargetId || hit.Cause == fact.Cause
                            && hit.ReadUnits != null && hit.ReadUnits.Contains(fact.TargetId))))
                    continue;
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

        private static bool Blocks(LogFact previous, LogFact fact, bool continuing, bool linked)
        {
            if (fact.Outcome?.Kind == "stat" && IndependentPickupReward(fact, previous)) return false;
            if (continuing && (previous.ScopedBarrier || previous.Outcome?.Kind == "stat")) return false;
            // The transfer amount was triggered by a hit already in this summary.
            // Later stack and immunity updates on other units cannot change that hit.
            if (linked && previous.TargetId != fact.TargetId && (IsStatus(previous) || previous.IsImmunity))
                return false;
            return Depends(previous, fact);
        }
    }
}
