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
        internal Combat.CombatOutcome Outcome;
        internal bool Critical, Counter;
        internal int PreviousStacks, NewStacks;
        internal int[] ReadUnits;
        internal string Cause, Resolution, Pickup;
        internal bool Transfer;
        internal bool StartsBossPhase;
        internal long HitId, TransferFrom;
        internal bool AdditiveDamage;
        internal bool ScopedBarrier;
        internal bool IsImmunity => Kind == "immune" || Kind == "no_longer_immune";
        internal bool IsResource => Outcome?.Kind == "will" || Outcome?.Kind == "movement";
        internal bool IsDisplacement => Outcome?.Kind == "push" || Outcome?.Kind == "pull"
            || Outcome?.Kind == "teleport" || Outcome?.Kind == "move";
        internal string ResolutionKey => Resolution ?? (Cause == null ? null : EventOrder.Root(Cause));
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
        internal bool ReportsStatus(int target, Combat.CombatOutcome change)
            => change.StatusId != null && _pending.Any(f => f.TargetId == target && f.EffectId == change.StatusId
                && f.Kind == (change.StatusRemoved ? "loss" : "gain"));
        internal bool HasCurrencyGains => _currencyPending.Count > 0;
        internal void ReleaseCurrency(int? target = null)
        {
            var gains = _currencyPending.Where(f => !target.HasValue || f.TargetId == target.Value).ToList();
            _pending.AddRange(gains);
            foreach (var gain in gains) _currencyPending.Remove(gain);
        }
        internal void Add(LogFact fact)
        {
            if (fact.Kind == "damage" && fact.Amount == 0 && fact.HealthLoss == 0 && fact.ShieldLoss == 0) return;
            if (fact.Kind == "currency_gain") { _currencyPending.Add(fact); return; }
            // Finish this recipient's gains before spending. Other players can keep
            // collecting their own rewards, and later gains never net against this loss.
            if (fact.Kind == "currency_loss") ReleaseCurrency(fact.TargetId);
            // ThreadCount_Hidden_StatusEffect rebuilds Shielding independently of
            // the visible counter. Keep only the difference for this recipient.
            var stat = fact.Outcome;
            if (stat?.Kind == "stat" && stat.StatusId == "opxwBcBW" && !stat.StatusRemoved && stat.Amount > 0)
            {
                int index = _pending.FindLastIndex(f => f.TargetId == fact.TargetId
                    && f.Outcome?.StatusId == stat.StatusId && f.Outcome.Id == stat.Id);
                if (index >= 0 && _pending[index].Outcome.StatusRemoved)
                {
                    var loss = _pending[index].Outcome;
                    long delta = loss.Amount + stat.Amount;
                    if (delta < 0) loss.Amount = delta;
                    else _pending.RemoveAt(index);
                    if (delta <= 0) return;
                    stat.Amount = delta;
                }
            }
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
            EventOrder.OrderBossTransitions(_pending);
            EventOrder.OrderTurnBonuses(_pending);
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
                else if (first.IsResource)
                {
                    var resolution = first.ResolutionKey;
                    bool MatchesResource(LogFact f) => f.IsResource && f.TargetId == first.TargetId
                        && f.Category == first.Category && f.People == first.People && f.ResolutionKey == resolution
                        && Math.Sign(f.Outcome.Amount) == Math.Sign(first.Outcome.Amount);
                    group = _pending.TakeWhile(f => MatchesResource(f) || (resolution != null && f.ScopedBarrier)
                        || EventOrder.IndependentPickupReward(first, f)).Where(MatchesResource).ToList();
                }
                else if (first.Kind == "gain" || first.Kind == "loss")
                {
                    // Direct changes and triggered effects share an attack or tick.
                    // Keep the full trigger paths on the facts for damage ordering.
                    var resolutions = _pending.Where(f => f.Kind == first.Kind).GroupBy(f => f.TargetId)
                        .ToDictionary(g => g.Key, g => g.First().ResolutionKey);
                    var candidates = EventOrder.Select(_pending, f => f.Kind == first.Kind
                        && f.StartsBossPhase == first.StartsBossPhase
                        && f.ResolutionKey == resolutions[f.TargetId]);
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
                if (first.IsResource)
                {
                    var movement = group.Where(f => f.Outcome.Kind == "movement").Sum(f => f.Outcome.Amount);
                    if (movement != 0) first.Detail = Combat.CombatOutcome.MovementDetail(movement);
                }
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
            if (a.IsImmunity) return a.ResolutionKey == b.ResolutionKey;
            if (a.Kind == "heal" || a.Kind == "dodge")
                return a.ResolutionKey == b.ResolutionKey && a.SourceId == b.SourceId && a.EffectId == b.EffectId;
            if (a.IsDisplacement)
                return a.Outcome.Kind == b.Outcome?.Kind && a.ResolutionKey == b.ResolutionKey;
            if (a.Outcome?.Kind == "stat")
                return a.TargetId == b.TargetId && a.People == b.People && a.Outcome.Matches(b.Outcome)
                    && a.Outcome.StatSource == b.Outcome.StatSource
                    && a.Resolution == b.Resolution && (a.Resolution != null || a.Cause == b.Cause);
            if (a.Outcome?.Kind == "summoned")
                return b.Outcome?.Kind == "summoned" && a.TargetId == b.TargetId && a.People == b.People
                    && a.Resolution == b.Resolution && (a.Resolution != null || a.Cause == b.Cause);
            if (a.Outcome != null) return a.TargetId == b.TargetId && a.People == b.People
                && a.Cause == b.Cause && a.Outcome.Matches(b.Outcome);
            if (a.Kind == "damage" && (a.Resolution != null || b.Resolution != null))
                return a.Resolution == b.Resolution;
            if (a.Cause != b.Cause) return false;
            if (a.Kind == "death") return true;
            if (a.Kind == "critical_charge") return a.TargetId == b.TargetId && a.People == b.People;
            if (a.Kind == "shield") return a.TargetId == b.TargetId && a.SourceId == b.SourceId && a.EffectId == b.EffectId;
            return a.Kind == "damage" && a.SourceId == b.SourceId && a.EffectId == b.EffectId
                && a.DamageType == b.DamageType && a.Critical == b.Critical;
        }

        // A final removal subsumes any earlier partial losses of the same effect.
        private static IEnumerable<(string Id, string Effect, int Amount)> StatusTotals(IEnumerable<LogFact> facts)
            => facts.GroupBy(f => f.EffectId).Select(g => (g.Key, g.First().Effect,
                g.Any(f => f.Kind == "loss" && f.Amount == 0) ? 0 : g.Sum(f => f.Amount)));

        private static string StatusSignature(IEnumerable<LogFact> facts) => string.Join("|", StatusTotals(facts)
            .OrderBy(s => s.Id, StringComparer.Ordinal).Select(s => s.Id + ":" + s.Amount));

        private static string Format(List<LogFact> facts)
        {
            var f = facts[0];
            if (f.IsResource)
            {
                var will = Math.Abs(facts.Where(x => x.Outcome.Kind == "will").Sum(x => x.Outcome.Amount));
                var movement = Math.Abs(facts.Where(x => x.Outcome.Kind == "movement").Sum(x => x.Outcome.Amount));
                string resource = will == 0 ? "movement" : movement == 0 ? "will" : "resources";
                return Loc.T("outcome.log." + resource + (f.Outcome.Amount < 0 ? "_loss" : "_gain"),
                    new { target = f.Target, amount = will + movement, will, movement });
            }
            if (f.Kind == "heal" || f.Kind == "dodge" || f.IsDisplacement)
                return FormatRecipients(facts);
            if (f.Outcome != null) return Combat.CombatOutcome.Describe(facts.Select(x => x.Outcome).ToList(),
                f.Target, f.People == LogPeople.Allies);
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
            if (f.Kind == "damage") return DamageSummary.Format(facts);
            if (f.Kind == "gain" || f.Kind == "loss")
            {
                var subjects = facts.GroupBy(x => x.TargetId).ToArray();
                var names = subjects.Select(g => Message.Raw(g.First().Target)).ToArray();
                var targets = names.Length < 2 ? Message.Join("", names) : Message.Localized(Loc.Table,
                    names.Length == 2 ? "log.list_pair" : "log.list_last", new
                    { head = Message.Join(", ", names.Take(names.Length - 1).ToArray()), tail = names.Last() });
                var effects = StatusTotals(subjects.First())
                    .Select(s => Message.Raw(f.Kind == "loss" && s.Amount == 0 ? s.Effect : Loc.T(f.Kind == "gain" ? "log.gained_stacks" : "log.stacks", new
                    { amount = s.Amount, effect = s.Effect }))).ToArray();
                var effectsText = effects.Length < 2 ? Message.Join("", effects) : Message.Localized(Loc.Table,
                    effects.Length == 2 ? "log.list_pair" : "log.list_last", new
                    { head = Message.Join(", ", effects.Take(effects.Length - 1).ToArray()), tail = effects.Last() });
                return Loc.T("log." + f.Kind, new { target = targets, effects = effectsText });
            }
            if (f.Kind == "death" || f.IsImmunity)
            {
                var names = facts.GroupBy(x => x.TargetId).Select(g => Message.Raw(g.First().Target)).ToArray();
                var targets = names.Length < 2 ? Message.Join("", names) : Message.Localized(Loc.Table,
                    names.Length == 2 ? "log.list_pair" : "log.list_last", new
                    { head = Message.Join(", ", names.Take(names.Length - 1).ToArray()), tail = names.Last() });
                if (f.IsImmunity) return Loc.T(f.Kind == "immune" ? "log.gain" : "log.loss",
                    new { target = targets, effects = Loc.T("preview.immune") });
                return Loc.T("log.death", new { targets });
            }
            return Loc.T("log." + f.Kind, new { source = f.Source, target = f.Target, amount = f.Amount, effect = f.Effect, otherEffect = f.OtherEffect });
        }

        private static string FormatRecipients(List<LogFact> facts)
        {
            var first = facts[0];
            var clauses = new List<Message>();
            // Total each recipient first, then share a clause only for equal results.
            var recipients = facts.GroupBy(f => f.TargetId).Select(g => new
            {
                g.First().Target, Position = g.First().Outcome?.Position,
                Amount = first.Kind == "dodge" ? g.Count() : g.Sum(f => (long)f.Amount)
            }).ToArray();
            foreach (var result in recipients.GroupBy(r => new { r.Amount, r.Position }))
            {
                var names = result.Select(r => Message.Raw(r.Target)).ToArray();
                var target = names.Length == 1 ? names[0] : Message.Localized(Loc.Table,
                    names.Length == 2 ? "log.list_pair" : "log.list_last", new
                    { head = Message.Join(", ", names.Take(names.Length - 1).ToArray()), tail = names.Last() });
                if (names.Length == recipients.Length)
                {
                    if (first.Kind == "heal") return Loc.T("log.heal", new { target, amount = result.Key.Amount });
                    if (first.Kind == "dodge" && result.Key.Amount == 1)
                        return Loc.T("log.dodge", new { target, source = first.Source });
                    if (first.IsDisplacement && names.Length == 1)
                        return Combat.CombatOutcome.Describe(new List<Combat.CombatOutcome> { first.Outcome }, first.Target);
                }
                string key;
                if (first.Kind == "heal") key = clauses.Count == 0 ? "heal_first" : "heal_more";
                else if (first.Kind == "dodge") key = result.Key.Amount == 1 ? "dodge_once" : "dodge_multiple";
                else key = first.Outcome.Kind + (names.Length > 1 && (first.Outcome.Kind == "push" || first.Outcome.Kind == "pull") ? "_plural" : "");
                clauses.Add(Message.Localized(Loc.Table, "log.result." + key,
                    new { target, source = first.Source, amount = result.Key.Amount, position = result.Key.Position }));
            }
            var results = clauses.Count == 1 ? clauses[0] : Message.Localized(Loc.Table,
                clauses.Count == 2 ? "log.list_pair" : "log.list_last", new
                { head = Message.Join(", ", clauses.Take(clauses.Count - 1).ToArray()), tail = clauses.Last() });
            return Loc.T("log.result.sentence", new { results });
        }
    }
}
