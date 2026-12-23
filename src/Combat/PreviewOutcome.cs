using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Localization;

namespace InkboundAccess.Combat
{
    // Copied simulation facts and eligible status chances. No mutable native state.
    internal sealed class PreviewStatus
    {
        internal string Name;
        internal int Amount;
        internal bool Removed;
        internal int Chance = 100;

        internal Message Describe() => Chance < 100
            ? Message.Localized(Loc.Table, Removed ? "preview.status_loss_chance" : "preview.status_chance",
                new { chance = Chance, name = Message.Raw(Name) })
            : Message.Localized(Loc.Table, Removed ? "preview.status_loss" : "preview.status_gain",
                new { amount = Amount, name = Message.Raw(Name) });
    }

    internal sealed class PreviewOutcome
    {
        public int Damage, Hp, Shield, MaxHp, Healing, ShieldGain;
        public bool Hit, Kills, Despawns, Dodges, Immune, HealingAttempt, ShieldChanged, PercentHealth;
        public readonly SortedDictionary<string, PreviewStatus> Effects = new SortedDictionary<string, PreviewStatus>();
        public readonly SortedDictionary<string, string> Consequences = new SortedDictionary<string, string>();
        internal readonly List<CombatOutcome> Changes = new List<CombatOutcome>();
        internal bool HasBindingEffect => Hit || Dodges || HealingAttempt || ShieldGain > 0 || Effects.Count > 0
            || CombatOutcome.Preview(Changes).Any();

        private static string StatusKey(string id, bool removed, int chance)
            => chance < 100 ? id + ":chance:" + removed + ":" + chance : id;

        internal void AddStatus(string id, string name, int amount, bool removed, int chance = 100)
        {
            // A possible proc must never cancel a guaranteed change or a different roll.
            if (chance < 100)
            {
                Effects[StatusKey(id, removed, chance)] =
                    new PreviewStatus { Name = name, Amount = amount, Removed = removed, Chance = chance };
                return;
            }
            int delta = removed ? -amount : amount;
            if (Effects.TryGetValue(id, out var previous))
                delta += previous.Removed ? -previous.Amount : previous.Amount;
            if (delta == 0) Effects.Remove(id);
            else Effects[id] = new PreviewStatus { Name = name, Amount = System.Math.Abs(delta), Removed = delta < 0 };
        }

        /// <param name="empty">Locale key read when the cast changes nothing for the unit.</param>
        internal string Describe(bool detailed = false, bool includeConsequences = true, string empty = "preview.affects")
        {
            if (Immune) return Loc.T("preview.immune");
            var parts = includeConsequences ? Consequences.Values.Select(text => Message.Raw(text)).ToList() : new List<Message>();
            if (Hit || (Kills && Damage > 0))
                parts.Add(Message.Localized(Loc.Table, "preview.damage", new { amount = Damage }));
            if (Despawns) parts.Add(Message.Localized(Loc.Table, "preview.despawns"));
            else if (Kills) parts.Add(Message.Localized(Loc.Table, "preview.lethal"));
            else
            {
                if (Dodges && !Hit) parts.Add(Message.Localized(Loc.Table, "preview.dodges"));
                if (Healing > 0) parts.Add(Message.Localized(Loc.Table, "preview.heal", new { amount = Healing }));
                else if (HealingAttempt && Hp >= MaxHp)
                    parts.Add(Message.Localized(Loc.Table, "preview.full_hp"));
                if (ShieldGain > 0) parts.Add(Message.Localized(Loc.Table, "preview.shield", new { amount = ShieldGain }));
                if (detailed && MaxHp > 0)
                    parts.Add(HealthReadout.Remaining(Hp, MaxHp, PercentHealth));
                if (detailed && (Shield > 0 || ShieldGain > 0 || ShieldChanged))
                    parts.Add(Message.Localized(Loc.Table, "preview.shield_after", new { amount = Shield }));
            }
            bool showStatuses = detailed || (!Kills && !Despawns);
            if (showStatuses)
                foreach (var effect in Effects.Values)
                {
                    parts.Add(effect.Describe());
                }
            // Filter before adding stat deltas together. An independent bonus to
            // the same stat must survive even if a visible effect also grants it.
            parts.AddRange(CombatOutcome.Preview(Changes.Where(c => !showStatuses || c.StatusId == null
                || !Effects.ContainsKey(StatusKey(c.StatusId, c.StatusRemoved, c.Chance)))));
            if (parts.Count == 0) return Loc.T(empty);
            return (parts.Count < 2 ? Message.Join("", parts.ToArray()) : Message.Localized(Loc.Table,
                parts.Count == 2 ? "log.list_pair" : "log.list_last", new
                { head = Message.Join(", ", parts.Take(parts.Count - 1).ToArray()), tail = parts.Last() })).Resolve();
        }

        internal string DescribeConsequences(bool detailed = false)
        {
            var result = new PreviewOutcome { Hp = Hp, MaxHp = MaxHp, Shield = Shield,
                ShieldChanged = ShieldChanged, Kills = Kills, Despawns = Despawns, PercentHealth = PercentHealth };
            foreach (var consequence in Consequences) result.Consequences.Add(consequence.Key, consequence.Value);
            return result.Describe(detailed);
        }

    }
}
