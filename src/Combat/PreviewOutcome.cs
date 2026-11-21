using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Localization;

namespace InkboundAccess.Combat
{
    // Copied simulation facts only. No Unity objects or mutable native state.
    internal sealed class PreviewStatus
    {
        internal string Name;
        internal int Amount;
        internal bool Removed;
    }

    internal sealed class PreviewOutcome
    {
        public int Damage, Hp, Shield, MaxHp, Healing, ShieldGain;
        public bool Hit, Kills, Despawns, Dodges, Immune, HealingAttempt, ShieldChanged;
        public readonly SortedDictionary<string, PreviewStatus> Effects = new SortedDictionary<string, PreviewStatus>();
        public readonly SortedDictionary<string, string> Consequences = new SortedDictionary<string, string>();
        internal bool HasBindingEffect => Hit || Dodges || HealingAttempt || ShieldGain > 0 || Effects.Count > 0;

        internal string Describe(bool detailed = false, bool includeConsequences = true)
        {
            var parts = includeConsequences ? Consequences.Values.Select(text => Message.Raw(text)).ToList() : new List<Message>();
            if ((!Immune || Damage > 0) && (Hit || (Kills && Damage > 0)))
                parts.Add(Message.Localized(Loc.Table, "preview.damage", new { amount = Damage }));
            if (Despawns) parts.Add(Message.Localized(Loc.Table, "preview.despawns"));
            else if (Kills) parts.Add(Message.Localized(Loc.Table, "preview.lethal"));
            else
            {
                if (Immune) parts.Add(Message.Localized(Loc.Table, "preview.immune"));
                else if (Dodges && !Hit) parts.Add(Message.Localized(Loc.Table, "preview.dodges"));
                if (Healing > 0) parts.Add(Message.Localized(Loc.Table, "preview.heal", new { amount = Healing }));
                else if (HealingAttempt && Hp >= MaxHp)
                    parts.Add(Message.Localized(Loc.Table, "preview.full_hp"));
                if (ShieldGain > 0) parts.Add(Message.Localized(Loc.Table, "preview.shield", new { amount = ShieldGain }));
                if (detailed && MaxHp > 0)
                    parts.Add(Message.Localized(Loc.Table, "preview.hp_after", new { hp = Hp }));
                if (detailed && (Shield > 0 || ShieldGain > 0 || ShieldChanged))
                    parts.Add(Message.Localized(Loc.Table, "preview.shield_after", new { amount = Shield }));
            }
            if (detailed || (!Kills && !Despawns))
                foreach (var effect in Effects.Values)
                {
                    parts.Add(Message.Localized(Loc.Table,
                        effect.Removed ? "preview.status_loss" : "preview.status_gain",
                        new { amount = effect.Amount, name = Message.Raw(effect.Name) }));
                }
            if (parts.Count == 0) return Loc.T("preview.affects");
            return (parts.Count < 2 ? Message.Join("", parts.ToArray()) : Message.Localized(Loc.Table,
                parts.Count == 2 ? "log.list_pair" : "log.list_last", new
                { head = Message.Join(", ", parts.Take(parts.Count - 1).ToArray()), tail = parts.Last() })).Resolve();
        }

        internal string DescribeConsequences(bool detailed = false)
        {
            var result = new PreviewOutcome { Hp = Hp, MaxHp = MaxHp, Shield = Shield,
                ShieldChanged = ShieldChanged, Kills = Kills, Despawns = Despawns };
            foreach (var consequence in Consequences) result.Consequences.Add(consequence.Key, consequence.Value);
            return result.Describe(detailed);
        }

    }
}
