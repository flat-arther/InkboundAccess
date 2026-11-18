using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Localization;

namespace InkboundAccess.Events
{
    internal enum LogCategory { Combat, Status, Binding, Consumable, Equipment, Resources, Progression, Quests, Stats }
    [Flags] internal enum LogPeople { Self = 1, Allies = 2, Enemies = 4 }

    // Only copied values live here. No pooled events, Components, Unity viewers or live entities.
    internal sealed class LogFact
    {
        internal string Kind, Source, Target, Effect, OtherEffect, EffectId, Detail, DamageType;
        internal int SourceId, TargetId, Amount, HealthLoss, ShieldLoss;
        internal long CurrencyAmount, Balance, StatDelta;
        internal bool Critical;
        internal LogCategory Category;
        internal LogPeople People;
    }

    internal sealed class LogEntry
    {
        internal long Id;
        internal string Text, Detail;
        internal LogCategory Category;
        internal LogPeople People;
        internal bool Instruction;
    }

    internal sealed class EventJournal
    {
        internal const int Capacity = 1000;
        internal readonly List<LogEntry> Entries = new List<LogEntry>();
        private readonly List<LogFact> _pending = new List<LogFact>();
        private readonly List<LogFact> _turnStartCharges = new List<LogFact>();
        private long _nextId;
        internal int Revision { get; private set; }
        internal void Add(LogFact fact) => _pending.Add(fact);
        internal void HoldTurnStartCharge(LogFact fact) => _turnStartCharges.Add(fact);
        internal void ClearTurnStartCharges() => _turnStartCharges.Clear();
        internal void ReleaseTurnStartCharges()
        {
            _pending.AddRange(_turnStartCharges);
            ClearTurnStartCharges();
        }

        internal void AddConsumable(LogFact fact)
        {
            // Consumption is emitted after its native effects. Command boundaries flush
            // earlier actions; put the use before its pending results, including untagged shields.
            int first = _pending.FindIndex(f => f.SourceId == fact.SourceId
                && (f.EffectId == fact.EffectId || string.IsNullOrEmpty(f.EffectId)));
            _pending.Insert(first < 0 ? 0 : first, fact);
        }

        internal List<LogEntry> Flush()
        {
            var result = new List<LogEntry>();
            while (_pending.Count > 0)
            {
                var first = _pending[0];
                List<LogFact> group;
                if (first.Kind == "currency_gain")
                {
                    // Only consecutive gains for this player share a reward readout.
                    // Spending and intervening events must retain their chronological position.
                    group = _pending.TakeWhile(f => f.Kind == first.Kind && f.TargetId == first.TargetId
                        && f.Category == first.Category && f.People == first.People).ToList();
                }
                else if (first.Kind == "gain" || first.Kind == "loss")
                {
                    // An opposite status change is a chronological barrier. Within that
                    // window combine subjects only when their complete effect sets match.
                    var subjects = _pending.TakeWhile(f => !(first.Kind == "gain" && f.Kind == "loss"
                        || first.Kind == "loss" && f.Kind == "gain"))
                        .Where(f => f.Kind == first.Kind).GroupBy(f => f.TargetId).ToArray();
                    string signature = StatusSignature(subjects.First());
                    group = subjects.Where(g => StatusSignature(g) == signature).SelectMany(g => g).ToList();
                }
                else group = _pending.Where(f => Compatible(first, f)).ToList();
                foreach (var fact in group) _pending.Remove(fact);
                var entry = new LogEntry { Id = ++_nextId, Text = Format(group),
                    Detail = Message.Join("\n", group.Select(f => f.Detail).Where(s => !string.IsNullOrWhiteSpace(s))
                        .Distinct().Select(s => Message.Raw(s)).ToArray()).Resolve(),
                    Category = first.Category, People = group.Aggregate((LogPeople)0, (p, f) => p | f.People),
                    Instruction = first.Kind == "instruction" };
                if (string.IsNullOrWhiteSpace(entry.Text)) continue;
                Entries.Add(entry); result.Add(entry);
            }
            if (Entries.Count > Capacity) Entries.RemoveRange(0, Entries.Count - Capacity);
            if (result.Count > 0)
            {
                Revision++;
                Screens.ScreenLifecycle.Schedule(Screens.EventLogScreen.Tick);
            }
            return result;
        }

        private static bool Compatible(LogFact a, LogFact b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a.Kind != b.Kind || a.Category != b.Category) return false;
            if (a.Kind == "death") return true;
            if (a.Kind == "incoming_spawn") return true;
            if (a.Kind == "critical_charge") return a.TargetId == b.TargetId && a.People == b.People;
            return a.Kind == "damage" && a.SourceId == b.SourceId && a.EffectId == b.EffectId
                && a.DamageType == b.DamageType && a.Critical == b.Critical;
        }

        private static string StatusSignature(IEnumerable<LogFact> facts) => string.Join("|", facts
            .GroupBy(f => new { f.EffectId, Complete = f.Kind == "loss" && f.Amount == 0 })
            .OrderBy(g => g.Key.EffectId, StringComparer.Ordinal).ThenBy(g => g.Key.Complete)
            .Select(g => g.Key.EffectId + ":" + g.Key.Complete + ":" + g.Sum(f => f.Amount)));

        private static string Format(List<LogFact> facts)
        {
            var f = facts[0];
            if (f.Kind == "incoming_spawn") return Loc.T("spawns.announced", new { count = facts.Select(x => x.TargetId).Distinct().Count() });
            if (f.Kind == "notification" || f.Kind == "instruction") return f.Effect;
            if (f.Kind == "stat")
                return Loc.T(f.StatDelta > 0 ? "log.stat_gain" : "log.stat_loss",
                    new { amount = Math.Abs(f.StatDelta), effect = f.Effect });
            if (f.Kind == "critical_charge")
            {
                if (f.People == LogPeople.Allies)
                    return Loc.T(facts.Count == 1 ? "log.ally_critical_charge" : "log.ally_critical_charges",
                        new { target = f.Target, count = facts.Count });
                var bindings = facts.Select(x => x.Effect).Distinct().Select(name => Message.Raw(name)).ToArray();
                var effect = bindings.Length == 1 ? bindings[0] : Message.Localized(Loc.Table,
                    bindings.Length == 2 ? "log.list_pair" : "log.list_last", new
                    { head = Message.Join(", ", bindings.Take(bindings.Length - 1).ToArray()), tail = bindings.Last() });
                return Loc.T("log.critical_charge", new { effect });
            }
            if (f.Kind == "currency_gain" || f.Kind == "currency_loss")
            {
                var currencies = facts.GroupBy(x => x.EffectId ?? x.Effect).Select(g => new
                { Effect = g.First().Effect, Amount = g.Sum(x => x.CurrencyAmount), Balance = g.Last().Balance }).ToArray();
                if (currencies.Length == 1)
                    return Loc.T("log." + f.Kind, new { target = f.Target, amount = currencies[0].Amount,
                        effect = currencies[0].Effect, balance = currencies[0].Balance });
                var amounts = currencies.Select(c => Message.Localized(Loc.Table, "buffers.currency",
                    new { amount = c.Amount, name = c.Effect })).ToArray();
                var balances = currencies.Select(c => Message.Localized(Loc.Table, "buffers.currency",
                    new { amount = c.Balance, name = c.Effect })).ToArray();
                return Loc.T("log.currency_gains", new { target = f.Target,
                    amounts = Message.Localized(Loc.Table, "log.list_pair", new { head = amounts[0], tail = amounts[1] }),
                    balances = Message.Localized(Loc.Table, "log.list_pair", new { head = balances[0], tail = balances[1] }) });
            }
            if (f.Kind == "damage")
            {
                // Repeated hits of this effect sum per target; different effects and criticals stay separate.
                var targets = facts.GroupBy(x => x.TargetId).Select(g => new { Name = g.First().Target, Amount = g.Sum(x => x.Amount),
                    Shield = g.Sum(x => x.ShieldLoss), Health = g.Sum(x => x.HealthLoss) }).ToArray();
                // Unshown overkill/health differences must not split otherwise equal damage.
                var amounts = targets.GroupBy(t => new { t.Amount, t.Shield, Health = t.Shield > 0 ? t.Health : 0 }).Select(g =>
                {
                    var names = g.Select(t => Message.Raw(t.Name)).ToArray();
                    var namesText = names.Length < 2 ? Message.Join("", names) : Message.Localized(Loc.Table,
                        names.Length == 2 ? "log.list_pair" : "log.list_last", new
                        { head = Message.Join(", ", names.Take(names.Length - 1).ToArray()), tail = names.Last() });
                    string key = string.IsNullOrWhiteSpace(f.DamageType)
                        ? (f.Critical ? "log.critical_damage_targets" : "log.damage_targets")
                        : (f.Critical ? "log.typed_critical_damage_targets" : "log.typed_damage_targets");
                    var damage = Message.Localized(Loc.Table, key, new
                    { amount = g.Key.Amount, type = f.DamageType, targets = namesText });
                    return g.Key.Shield > 0 ? Message.Localized(Loc.Table, "log.damage_with_shield", new
                    { damage, losses = Loc.T("log.damage_split", new { health = g.Key.Health, shield = g.Key.Shield }) }) : damage;
                }).ToArray();
                var results = amounts.Length < 2 ? Message.Join("", amounts) : Message.Localized(Loc.Table,
                    amounts.Length == 2 ? "log.list_pair" : "log.list_last", new
                    { head = Message.Join(", ", amounts.Take(amounts.Length - 1).ToArray()), tail = amounts.Last() });
                return Loc.T("log.damage", new { source = f.Source, results });
            }
            if (f.Kind == "gain" || f.Kind == "loss")
            {
                var subjects = facts.GroupBy(x => x.TargetId).ToArray();
                var names = subjects.Select(g => Message.Raw(g.First().Target)).ToArray();
                var targets = names.Length < 2 ? Message.Join("", names) : Message.Localized(Loc.Table,
                    names.Length == 2 ? "log.list_pair" : "log.list_last", new
                    { head = Message.Join(", ", names.Take(names.Length - 1).ToArray()), tail = names.Last() });
                var effects = subjects.First().GroupBy(x => new { x.EffectId, Complete = x.Kind == "loss" && x.Amount == 0 })
                    .Select(g => Message.Raw(g.Key.Complete ? g.First().Effect : Loc.T(f.Kind == "gain" ? "log.gained_stacks" : "log.stacks", new
                    { amount = g.Sum(x => x.Amount), effect = g.First().Effect }))).ToArray();
                var effectsText = effects.Length < 2 ? Message.Join("", effects) : Message.Localized(Loc.Table,
                    effects.Length == 2 ? "log.list_pair" : "log.list_last", new
                    { head = Message.Join(", ", effects.Take(effects.Length - 1).ToArray()), tail = effects.Last() });
                return Loc.T("log." + f.Kind, new { target = targets, effects = effectsText });
            }
            if (f.Kind == "death")
            {
                var names = facts.GroupBy(x => x.TargetId).Select(g => Message.Raw(g.First().Target)).ToArray();
                var targets = names.Length < 2 ? Message.Join("", names) : Message.Localized(Loc.Table,
                    names.Length == 2 ? "log.list_pair" : "log.list_last", new
                    { head = Message.Join(", ", names.Take(names.Length - 1).ToArray()), tail = names.Last() });
                return Loc.T("log.death", new { targets });
            }
            return Loc.T("log." + f.Kind, new { source = f.Source, target = f.Target, amount = f.Amount, effect = f.Effect, otherEffect = f.OtherEffect });
        }
    }
}
