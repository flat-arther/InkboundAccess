using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Localization;

namespace InkboundAccess.Events
{
    // Selection has already established a common resolution and respected order fences.
    internal static class DamageSummary
    {
        internal static string Format(List<LogFact> facts)
        {
            var lines = new List<Message>();
            foreach (var section in facts.GroupBy(f => f.Transfer).OrderBy(g => g.Key))
            {
                var first = section.FirstOrDefault(f => f.Resolution != null && f.Cause == f.Resolution)
                    ?? section.FirstOrDefault(f => string.IsNullOrEmpty(f.Effect)) ?? section.First();
                var totals = section.GroupBy(f => new
                {
                    f.TargetId, f.EffectId, f.Critical, f.DamageType
                }).Select(g => new
                {
                    Hit = g.First(), Amount = g.Sum(f => f.Amount), Shield = g.Sum(f => f.ShieldLoss),
                    Health = g.Sum(f => f.ShieldLoss) > 0 ? g.Sum(f => f.HealthLoss) : 0
                });
                // First find the recipients of each amount. Then factor out shared
                // recipient lists, even when the game visits them in different orders.
                var buckets = totals.GroupBy(t => new
                {
                    Component = new { t.Hit.EffectId, t.Hit.Critical, t.Hit.DamageType },
                    t.Amount, t.Shield, t.Health
                }).Select(g => new
                {
                    g.Key, Hit = g.First().Hit, Names = g.Select(t => Message.Raw(t.Hit.Target)).ToArray(),
                    Recipients = string.Join(",", g.Select(t => t.Hit.TargetId).OrderBy(id => id))
                });
                // Keep every amount of one component on the same line. Only
                // uniform components can share a single list of recipients.
                var rows = buckets.GroupBy(b => b.Key.Component)
                    .OrderBy(component => component.Any(b => b.Hit == first || string.IsNullOrEmpty(b.Hit.Effect)) ? 0 : 1)
                    .GroupBy(component => new
                    {
                        Recipients = component.Count() == 1 ? component.First().Recipients : null,
                        Separate = component.Count() == 1 ? null : component.Key
                    });
                bool leading = true;
                foreach (var row in rows)
                {
                    var related = row.SelectMany(component => component).GroupBy(b => b.Recipients);
                    var clauses = related.Select((set, index) =>
                    {
                        var names = set.First().Names;
                        var targets = names.Length == 1 ? names[0] : Message.Localized(Loc.Table,
                            names.Length == 2 ? "log.list_pair" : "log.list_last", new
                            { head = Message.Join(", ", names.Take(names.Length - 1).ToArray()), tail = names.Last() });
                        var parts = set.Select(b =>
                        {
                            var hit = b.Hit;
                            string type = hit.DamageType;
                            if (!string.IsNullOrWhiteSpace(hit.Effect) && hit.Effect != first.Source)
                                type = string.IsNullOrWhiteSpace(type) ? hit.Effect
                                    : Loc.T("log.damage_effect", new { type, effect = hit.Effect });
                            string key = string.IsNullOrWhiteSpace(type)
                                ? (hit.Critical ? "log.critical_part" : "log.damage_part")
                                : (hit.Critical ? "log.typed_critical_part" : "log.typed_damage_part");
                            var part = Message.Localized(Loc.Table, index > 0
                                ? "log.damage_amount" : key, new { amount = b.Key.Amount, type });
                            if (set.Count() > 1 && b.Key.Shield > 0)
                                part = Message.Localized(Loc.Table, "log.damage_with_shield", new
                                { damage = part, losses = Loc.T("log.damage_split", new { health = b.Key.Health, shield = b.Key.Shield }) });
                            return part;
                        }).ToArray();
                        var partsText = parts.Length == 1 ? parts[0] : Message.Localized(Loc.Table,
                            parts.Length == 2 ? "log.list_pair" : "log.list_last", new
                            { head = Message.Join(", ", parts.Take(parts.Length - 1).ToArray()), tail = parts.Last() });
                        var damage = Message.Localized(Loc.Table, "log.damage_to", new { parts = partsText, targets });
                        var amount = set.First().Key;
                        return parts.Length == 1 && amount.Shield > 0 ? Message.Localized(Loc.Table, "log.damage_with_shield", new
                        { damage, losses = Loc.T("log.damage_split", new { health = amount.Health, shield = amount.Shield }) }) : damage;
                    }).ToArray();
                    var results = clauses.Length == 1 ? clauses[0] : Message.Localized(Loc.Table,
                        clauses.Length == 2 && related.First().First().Names.Length == 1 ? "log.list_pair" : "log.list_last", new
                        { head = Message.Join(", ", clauses.Take(clauses.Length - 1).ToArray()), tail = clauses.Last() });
                    lines.Add(Message.Localized(Loc.Table, !leading ? "log.damage_more" :
                        section.Key ? "log.transferred" : "log.damage", new { source = first.Source, results }));
                    leading = false;
                }
            }
            return Message.Join("\n", lines.ToArray()).Resolve();
        }
    }
}
