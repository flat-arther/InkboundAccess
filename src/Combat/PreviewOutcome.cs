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
        internal bool HasBindingEffect => Hit || Dodges || HealingAttempt || ShieldGain > 0 || Effects.Count > 0;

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
            if (detailed || (!Kills && !Despawns))
                foreach (var effect in Effects.Values)
                {
                    parts.Add(effect.Describe());
                }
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
