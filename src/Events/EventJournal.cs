using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Localization;

namespace InkboundAccess.Events
{
    internal enum LogCategory { Combat, Turns, Actions, Effects, Resources, Currency, Items, Upgrades, Progression, Exploration }
    [Flags] internal enum LogPeople { Self = 1, Allies = 2, Enemies = 4 }

    // Only copied values live here. No pooled events, Components, Unity viewers or live entities.
    internal sealed class LogFact
    {
        internal string Kind, Source, Target, Effect, OtherEffect, EffectId, Detail, DamageType;
        internal int SourceId, TargetId, Amount, HealthLoss, ShieldLoss;
        internal long CurrencyAmount, Balance, StatDelta;
        internal bool Critical, Counter;
        internal int PreviousStacks, NewStacks;
        internal int[] ReadUnits;
        internal string Cause;
        internal bool AdditiveDamage;
        internal bool ScopedBarrier;
        internal LogCategory Category;
        internal LogPeople People;
    }

    internal sealed class LogEntry
    {
        internal long Id;
        internal string Text, Detail;
        // History entries are immutable once published. Reuse the expanded text
        // when the buffer enumerates history on each navigation gesture.
        private string _expanded;
        internal string Review(bool details)
        {
            if (!details || string.IsNullOrEmpty(Detail) || Detail == Text) return Text;
            return _expanded ??= Message.Join("\n", Message.Raw(Text), Message.Raw(Detail)).Resolve();
        }

        internal LogCategory Category;
        internal LogPeople People;
        internal bool Instruction;
    }

    internal sealed class EventJournal
    {
        internal const int Capacity = 1000;
        internal readonly List<LogEntry> Entries = new List<LogEntry>();
        private readonly List<LogFact> _pending = new List<LogFact>();
        private readonly List<LogFact> _currencyPending = new List<LogFact>();
        private readonly List<LogFact> _turnStartCharges = new List<LogFact>();
        private long _nextId;
        internal int Revision { get; private set; }
        internal bool HasPending => _pending.Count > 0;
        internal bool HasCurrencyGains => _currencyPending.Count > 0;
        internal void ReleaseCurrency(int? target = null)
        {
            var gains = _currencyPending.Where(f => !target.HasValue || f.TargetId == target.Value).ToList();
            _pending.AddRange(gains);
            foreach (var gain in gains) _currencyPending.Remove(gain);
        }
        internal void Add(LogFact fact)
        {
            if (fact.Kind == "currency_gain") { _currencyPending.Add(fact); return; }
            // Finish this recipient's gains before spending. Other players can keep
            // collecting their own rewards, and later gains never net against this loss.
            if (fact.Kind == "currency_loss") ReleaseCurrency(fact.TargetId);
            // A HUD counter's remove/recreate pair is a recalculation. Ordinary
            // statuses retain real consumption and reapplication events.
            if (fact.Counter && fact.Kind == "gain")
            {
                int index = _pending.FindLastIndex(f => f.Counter && f.TargetId == fact.TargetId
                    && f.SourceId == fact.SourceId && f.EffectId == fact.EffectId);
                if (index >= 0)
                {
                    var loss = _pending[index];
                    if (loss.Kind == "loss" && loss.NewStacks == 0 && fact.PreviousStacks == 0)
                    {
                        int delta = fact.NewStacks - loss.PreviousStacks;
                        if (delta == 0) _pending.RemoveAt(index);
                        else
                        {
                            loss.Kind = delta > 0 ? "gain" : "loss";
                            loss.Amount = Math.Abs(delta);
                            loss.NewStacks = fact.NewStacks;
                            loss.Detail = fact.Detail;
                            loss.ReadUnits = loss.ReadUnits == null || fact.ReadUnits == null ? null
                                : loss.ReadUnits.Concat(fact.ReadUnits).Distinct().ToArray();
                            _pending.RemoveAt(index);
                            _pending.Add(loss);
                        }
                        return;
                    }
                }
            }
            _pending.Add(fact);
        }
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

        internal List<LogEntry> Flush() => FlushCore(includeCurrency: true);
        internal List<LogEntry> FlushImmediate() => FlushCore(includeCurrency: false);
        private List<LogEntry> FlushCore(bool includeCurrency)
        {
            if (includeCurrency) ReleaseCurrency();
            var result = new List<LogEntry>();
            while (_pending.Count > 0)
            {
                var first = _pending[0];
                List<LogFact> group;
                if (first.Kind == "currency_gain")
                {
                    group = _pending.TakeWhile(f => !(f.Kind == "currency_loss" && f.TargetId == first.TargetId))
                        .Where(f => f.Kind == first.Kind && f.TargetId == first.TargetId
                            && f.Category == first.Category && f.People == first.People).ToList();
                }
                else if (first.Kind == "gain" || first.Kind == "loss")
                {
                    // Different recipients can reach equivalent status changes through
                    // different proc paths. Keep cause stages within each recipient,
                    // rather than requiring every recipient to share one path.
                    var causes = _pending.Where(f => f.Kind == first.Kind).GroupBy(f => f.TargetId)
                        .ToDictionary(g => g.Key, g => g.First().Cause);
                    var candidates = EventOrder.Select(_pending, f => f.Kind == first.Kind
                        && f.Cause == causes[f.TargetId]);
                    while (true)
                    {
                        var subjects = candidates.GroupBy(f => f.TargetId).ToArray();
                        string signature = StatusSignature(subjects.First());
                        var matching = new HashSet<LogFact>(subjects.Where(g => StatusSignature(g) == signature).SelectMany(g => g));
                        // Removing a nonmatching subject can expose dependencies and
                        // shorten another subject's set. Reconcile to a stable set before
                        // formatting one shared effect list for all selected subjects.
                        group = EventOrder.Select(_pending, matching.Contains);
                        if (group.Count == candidates.Count) break;
                        candidates = group;
                    }
                }
                else
                {
                    group = EventOrder.Select(_pending, f => Compatible(first, f));
                }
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
            if (a.Cause != b.Cause) return false;
            if (a.Kind == "death") return true;
            if (a.Kind == "critical_charge") return a.TargetId == b.TargetId && a.People == b.People;
            if (a.Kind == "shield") return a.TargetId == b.TargetId && a.SourceId == b.SourceId && a.EffectId == b.EffectId;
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
            if (f.Kind == "notification" || f.Kind == "instruction") return f.Effect;
            if (f.Kind == "order_barrier") return "";
            if (f.Kind == "shield") return Loc.T("log.shield", new { target = f.Target, amount = facts.Sum(x => x.Amount) });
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
