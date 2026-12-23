using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Localization;
using InkboundAccess.Buffers;

namespace InkboundAccess.Combat
{
    // A copied combat result. Locations already use the player's position readout settings.
    internal sealed class CombatOutcome
    {
        internal string Kind, Name, Id, Position, Duration, StatusId, StatSource;
        internal bool StatusRemoved;
        internal long Amount;
        internal int Chance = 100;
        internal bool Percent;

        internal static string MovementDetail(long amount)
        {
            double meters = BufferValues.MovementMeters(Math.Abs(amount));
            return Loc.T(meters == 1 ? "outcome.meter" : "outcome.meters",
                new { meters = BufferValues.Number(meters) });
        }

        internal bool Matches(CombatOutcome other) => other != null && Kind == other.Kind
            && Chance == other.Chance && Duration == other.Duration && Math.Sign(Amount) == Math.Sign(other.Amount)
            && (Kind == "stat" || Kind == "ready" || Kind == "charge"
                || Kind == "cooldown" && Amount == other.Amount
                || IsObject && Id == other.Id);

        internal bool IsObject => Kind == "created" || Kind == "collected" || Kind == "destroyed"
            || Kind == "expired" || Kind == "summoned";

        internal static IEnumerable<Message> Preview(IEnumerable<CombatOutcome> changes)
        {
            var pending = new List<CombatOutcome>();
            foreach (var change in changes)
            {
                if (change.Kind != "stat" && change.Kind != "movement" && change.Kind != "will")
                {
                    pending.Add(change);
                    continue;
                }
                var previous = pending.FirstOrDefault(x => x.Kind == change.Kind && x.Id == change.Id
                    && x.Chance == change.Chance && (change.Chance == 100 || x.Amount == change.Amount));
                if (previous == null) pending.Add((CombatOutcome)change.MemberwiseClone());
                else if (change.Chance == 100)
                {
                    if (previous.Amount <= 0 && change.Amount > 0) previous.Duration = change.Duration;
                    previous.Amount += change.Amount;
                    if (previous.Amount <= 0 || previous.Duration != change.Duration && change.Amount > 0) previous.Duration = null;
                }
            }
            pending.RemoveAll(c => c.Amount == 0 && (c.Kind == "stat" || c.Kind == "movement" || c.Kind == "will"));
            while (pending.Count > 0)
            {
                var first = pending[0];
                // Stats are individual clauses in the target's list. Keep duration
                // and chance on each so we don't nest a second conjunction.
                var group = pending.Where(c => c == first || first.Kind != "stat" && first.Matches(c)).ToList();
                pending.RemoveAll(group.Contains);
                yield return Message.Raw(Describe(group, null));
            }
        }

        internal static string Describe(List<CombatOutcome> group, string target, bool ally = false)
        {
            var first = group[0];
            bool preview = target == null, loss = first.Amount < 0;
            string key = first.Kind;
            IEnumerable<string> names = group.Select(c => c.Name);
            if (key == "stat")
            {
                names = group.GroupBy(c => c.Id).Select(g =>
                {
                    var amount = Math.Abs(g.Sum(c => c.Amount));
                    return Loc.T(preview ? (loss ? "preview.status_loss" : "preview.status_gain") : "log.stacks",
                        new { name = g.First().Name, effect = g.First().Name,
                            amount = g.First().Percent ? Loc.T("outcome.percent", new { amount }) : amount.ToString() });
                });
                key = preview ? "stats" : loss ? "stat_loss" : "stat_gain";
            }
            else if (key == "charge")
            {
                key = loss ? "charge_loss" : "charge_gain";
                if (preview && group.Count > 1) key += "_plural";
            }
            else if (key == "cooldown")
            {
                key = loss ? "cooldown_down" : "cooldown_up";
                if (group.Count > 1) key += "_plural";
            }
            else if (key == "movement" || key == "will") key += loss ? "_loss" : "_gain";
            bool counted = first.IsObject && (preview || first.Kind != "summoned");
            if (counted && group.Count > 1) key += "_many";
            if (ally && (first.Kind == "ready" || first.Kind == "cooldown" || first.Kind == "charge"))
                key = "ally_" + key;
            if (counted) names = names.Take(1);
            var parts = names.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => Message.Raw(n)).ToArray();
            var effect = parts.Length < 2 ? Message.Join("", parts) : Message.Localized(Loc.Table,
                parts.Length == 2 ? "log.list_pair" : "log.list_last", new
                { head = Message.Join(", ", parts.Take(parts.Length - 1).ToArray()), tail = parts.Last() });
            var value = Math.Abs(first.Amount);
            string text = Loc.T((preview ? "outcome.preview." : "outcome.log.") + key,
                new { target, effect, count = group.Count, position = first.Position,
                    amount = value.ToString() });
            if (first.Duration != null) text = Loc.T("outcome." + first.Duration, new { text });
            if (!preview && first.Kind == "stat")
            {
                if (!loss && first.StatSource != null)
                    return Loc.T("outcome.stat_source", new { text, source = first.StatSource });
                text = Loc.T("outcome.stat_sentence", new { text });
            }
            return preview && first.Chance < 100 ? Loc.T("outcome.chance", new { chance = first.Chance, text }) : text;
        }
    }
}
