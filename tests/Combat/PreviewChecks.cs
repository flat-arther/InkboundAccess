using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using InkboundAccess.Combat;
using InkboundAccess.Localization;

namespace InkboundAccess { public static class TextUtil { public static string StripRichText(string text) => text?.Trim(); } }
namespace InkboundAccess.Localization { public static class LocalizationManager { public static bool Has(string table, string key) => true; } }

internal static class PreviewChecks
{
    private static int _checks;
    private static void Equal(string expected, string actual)
    {
        if (expected != actual) throw new Exception($"Expected [{expected}], got [{actual}]");
        _checks++;
    }
    private static PreviewReadout.Target Target(int id, string result) => new PreviewReadout.Target
        { Id = id, Name = "Inkling " + id, Result = result };
    public static void Main()
    {
        var locale = new Dictionary<string, string>();
        foreach (var path in Directory.GetFiles("assets/locale/en-US", "*.json"))
        {
            using var part = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var property in part.RootElement.EnumerateObject()) locale[property.Name] = property.Value.GetString();
        }
        Message.LocalizationResolver = (table, key) => locale[key];
        Equal("", Message.Raw(null).Resolve());
        Equal("24 damage", Message.Join("\n", Message.Raw(null), Message.Raw("24 damage")).Resolve());
        var hazardTargets = new List<PreviewReadout.Target>
        {
            new PreviewReadout.Target { Id = 1, Name = "You", Result = "20 damage" },
            new PreviewReadout.Target { Id = 2, Name = "Ally", Result = "20 damage" },
            new PreviewReadout.Target { Id = 3, Name = "Dummy 1", Result = "Affected" },
            new PreviewReadout.Target { Id = 4, Name = "Dummy 2", Result = "Affected" },
            new PreviewReadout.Target { Id = 5, Name = "Enemy", Result = "10 damage" },
        };
        var hazardEntries = new PreviewReadout().Entries(hazardTargets, repeat: true);
        Equal("3", hazardEntries.Count.ToString());
        Equal("You and Ally: 20 damage", hazardEntries[0]);
        Equal("Dummy 1 and Dummy 2: Affected", hazardEntries[1]);
        Equal("Enemy: 10 damage", hazardEntries[2]);
        var readout = new PreviewReadout();
        var targets = new List<PreviewReadout.Target> { Target(1, "lethal"), Target(2, "lethal"), Target(3, "24 damage"), Target(4, "Burn") };
        Equal("Inkling 1 and Inkling 2: lethal\nInkling 3: 24 damage\nInkling 4: Burn", readout.Read(targets, false));
        Equal("", readout.Read(targets, false));
        targets.Add(Target(5, "Burn")); targets.Add(Target(6, "Burn"));
        Equal("Inkling 5 and Inkling 6 in: Burn", readout.Read(targets, false));
        targets[2].Result = "24 damage and Marked";
        Equal("Inkling 3: 24 damage and Marked", readout.Read(targets, false));
        targets[2].Result = "24 damage";
        Equal("Inkling 3: 24 damage", readout.Read(targets, false));
        targets.RemoveAll(t => t.Id == 1 || t.Id == 2);
        Equal("Inkling 1 and Inkling 2 out", readout.Read(targets, false));
        Equal("Inkling 3: 24 damage\nInkling 4, Inkling 5, and Inkling 6: Burn", readout.Read(targets, true));
        Equal("", readout.Read(targets, false));
        targets.Clear();
        Equal("Inkling 3, Inkling 4, Inkling 5, and Inkling 6 out", readout.Read(targets, false));
        Equal("", readout.Read(targets, false));
        Equal("No targets", readout.Read(targets, true));
        readout.Reset();
        Equal("No targets", readout.Read(targets, false));
        targets.Add(Target(7, "heal 12 and shield 8"));
        Equal("Inkling 7 in: heal 12 and shield 8", readout.Read(targets, false));
        readout.Reset();
        Equal("Inkling 7: heal 12 and shield 8", readout.Read(targets, false));
        targets.Add(Target(8, "heal 5 and shield 8"));
        Equal("Inkling 8 in: heal 5 and shield 8", readout.Read(targets, false));

        // Simultaneous changes: leavers first, entrants second, retained outcomes last.
        targets.RemoveAll(t => t.Id == 8);
        targets[0].Result = "24 damage";
        targets.Add(Target(9, "lethal")); targets.Add(Target(10, "lethal"));
        Equal("Inkling 8 out\nInkling 9 and Inkling 10 in: lethal\nInkling 7: 24 damage", readout.Read(targets, false));
        // Explicit inspections repeat unchanged results and establish the next polling baseline.
        Equal("Inkling 7: 24 damage\nInkling 9 and Inkling 10: lethal", readout.Read(targets, true));
        Equal("Inkling 7: 24 damage\nInkling 9 and Inkling 10: lethal", readout.Read(targets, true));
        Equal("", readout.Read(targets, false));

        var outcome = new PreviewOutcome { Hit = true, Damage = 20, Hp = 10, MaxHp = 30, Shield = 0, ShieldChanged = false };
        Equal("20 damage", outcome.Describe());
        Equal("20 damage and 10 HP remaining", outcome.Describe(true));
        Equal("55% HP left", HealthReadout.Current(33, 60, true, true).Resolve());
        Equal("55% HP left", HealthReadout.Current(33, 60, true, false).Resolve());
        Equal("33 of 60 HP", HealthReadout.Current(33, 60, false, true).Resolve());
        Equal("33 HP", HealthReadout.Current(33, 60, false, false).Resolve());
        Equal("55% HP left", HealthReadout.Remaining(33, 60, true).Resolve());
        Equal("33 HP remaining", HealthReadout.Remaining(33, 60, false).Resolve());
        Equal("0% HP left", HealthReadout.Current(0, 60, true, true).Resolve());
        Equal("100% HP left", HealthReadout.Current(60, 60, true, true).Resolve());
        Equal("1% HP left", HealthReadout.Current(1, 1000, true, true).Resolve());
        Equal("99% HP left", HealthReadout.Current(999, 1000, true, true).Resolve());
        Equal("99% HP left", HealthReadout.Current(int.MaxValue - 1, int.MaxValue, true, true).Resolve());
        Equal("", HealthReadout.Current(30, 0, true, true).Resolve());
        var teammate = new PreviewOutcome { Hp = 33, MaxHp = 60, PercentHealth = true };
        Equal("55% HP left", teammate.Describe(true));
        teammate.Consequences.Add("counter", "4 retaliation damage");
        Equal("4 retaliation damage and 55% HP left", teammate.DescribeConsequences(true));
        Equal("4 retaliation damage", teammate.DescribeConsequences());
        teammate.PercentHealth = false;
        Equal("4 retaliation damage and 33 HP remaining", teammate.DescribeConsequences(true));
        outcome.Effects.Add("burn", new PreviewStatus { Name = "Burn", Amount = 1 });
        outcome.Effects.Add("marked", new PreviewStatus { Name = "Marked", Amount = 1 });
        Equal("20 damage, +1 Burn, and +1 Marked", outcome.Describe());
        outcome.Hit = false;
        Equal("+1 Burn and +1 Marked", outcome.Describe());
        outcome.Kills = true;
        Equal("20 damage and lethal", outcome.Describe());
        Equal("20 damage, lethal, +1 Burn, and +1 Marked", outcome.Describe(true));
        outcome.Kills = false; outcome.Despawns = true;
        Equal("despawns", outcome.Describe());
        outcome.Despawns = false; outcome.Effects.Clear(); outcome.Dodges = true;
        Equal("dodges", outcome.Describe());
        outcome.Dodges = false; outcome.Immune = true;
        Equal("invulnerable", outcome.Describe());
        outcome.Immune = false; outcome.Hit = true; outcome.Damage = 0;
        Equal("0 damage", outcome.Describe());
        outcome.Hit = false; outcome.HealingAttempt = true; outcome.Healing = 12; outcome.ShieldGain = 8;
        Equal("heal 12 and shield 8", outcome.Describe());
        outcome.Hit = true; outcome.Damage = 4;
        Equal("4 damage, heal 12, and shield 8", outcome.Describe());
        outcome.Hit = false;
        outcome.Healing = 0; outcome.Hp = outcome.MaxHp;
        Equal("Full HP and shield 8", outcome.Describe());
        outcome.ShieldGain = 0;
        Equal("Full HP", outcome.Describe());
        outcome.HealingAttempt = false;
        Equal("affects", outcome.Describe());
        outcome.Effects.Add("marked:loss", new PreviewStatus { Name = "Marked", Amount = 1, Removed = true });
        Equal("-1 Marked", outcome.Describe());
        outcome.Effects["marked:loss"].Amount = 3;
        Equal("-3 Marked", outcome.Describe());
        // A partial native stack loss is a signed delta, not removal of the whole effect.
        outcome.Effects.Clear();
        outcome.Effects.Add("frostbite:loss", new PreviewStatus { Name = "Frostbite", Amount = 1, Removed = true });
        Equal("-1 Frostbite", outcome.Describe());
        outcome.Effects.Add("frostbite:gain", new PreviewStatus { Name = "Frostbite", Amount = 2 });
        Equal("+2 Frostbite and -1 Frostbite", outcome.Describe());

        // Automatic grouping ignores remaining HP; explicit inspection separates unequal HP.
        var first = new PreviewOutcome { Hit = true, Damage = 24, Hp = 16, MaxHp = 40 };
        var second = new PreviewOutcome { Hit = true, Damage = 24, Hp = 8, MaxHp = 32 };
        var third = new PreviewOutcome { Hit = true, Damage = 40, Kills = true, MaxHp = 40 };
        foreach (var result in new[] { first, second })
        {
            result.Effects.Add("burn", new PreviewStatus { Name = "Burn", Amount = 2 });
            result.Effects.Add("frostbite", new PreviewStatus { Name = "Frostbite", Amount = 1, Removed = true });
        }
        readout.Reset();
        Equal("Inkling 1 and Inkling 2: 24 damage, +2 Burn, and -1 Frostbite\nInkling 3 and Inkling 4: 40 damage and lethal",
            readout.Read(new[] { Target(1, first.Describe()), Target(2, second.Describe()),
                Target(3, third.Describe()), Target(4, third.Describe()) }, false));
        Equal("Inkling 1: 24 damage, 16 HP remaining, +2 Burn, and -1 Frostbite\nInkling 2: 24 damage, 8 HP remaining, +2 Burn, and -1 Frostbite\nInkling 3 and Inkling 4: 40 damage and lethal",
            new PreviewReadout().Read(new[] { Target(1, first.Describe(true)), Target(2, second.Describe(true)),
                Target(3, third.Describe(true)), Target(4, third.Describe(true)) }, true));
        second.Hp = first.Hp;
        Equal("Inkling 1 and Inkling 2: 24 damage, 16 HP remaining, +2 Burn, and -1 Frostbite",
            new PreviewReadout().Read(new[] { Target(1, first.Describe(true)), Target(2, second.Describe(true)) }, true));
        // Retaliation first, ordinary results next, immunity last. Entrants keep
        // transition ordering even when immune; a lone departing enemy says out.
        var immune = Target(1, "immune"); immune.Priority = 1;
        var reaction = Target(3, "4 retaliation damage from Razorshade Counter Stance"); reaction.Priority = -1;
        var allyReaction = Target(4, reaction.Result); allyReaction.Priority = -1;
        readout.Reset();
        Equal("Inkling 3 and Inkling 4: 4 retaliation damage from Razorshade Counter Stance\nInkling 2: 8 damage\nInkling 1: immune",
            readout.Read(new[] { immune, Target(2, "8 damage"), reaction, allyReaction }, true));
        var entering = Target(5, "immune"); entering.Priority = 1;
        reaction.Result = "2 retaliation damage from Razorshade Counter Stance";
        Equal("Inkling 1 out\nInkling 5 in: immune\nInkling 3: 2 retaliation damage from Razorshade Counter Stance",
            readout.Read(new[] { Target(2, "8 damage"), reaction, allyReaction, entering }, false));
        readout.Reset();
        Equal("Inkling 1: immune", readout.Read(new[] { immune }, false));
        Equal("Inkling 1 out", readout.Read(Array.Empty<PreviewReadout.Target>(), false));
        Equal("Inkling 1 in: immune", readout.Read(new[] { immune }, false));
        var protectedEnemy = new PreviewOutcome { Hit = true, Immune = true, Hp = 1, MaxHp = 100 };
        Equal("invulnerable", protectedEnemy.Describe());
        Equal("invulnerable", protectedEnemy.Describe(true));
        protectedEnemy.Shield = 20; protectedEnemy.ShieldGain = 10; protectedEnemy.Damage = 12; protectedEnemy.Kills = true;
        protectedEnemy.Effects.Add("marked", new PreviewStatus { Name = "Marked", Amount = 3 });
        Equal("invulnerable", protectedEnemy.Describe(true));
        var possible = new PreviewOutcome();
        possible.Effects.Add("marked", new PreviewStatus { Name = "Marked", Amount = 1, Chance = 30 });
        Equal("30% Marked chance", possible.Describe());
        Equal("30% Marked chance", possible.Describe(true));
        possible.Effects["marked"].Removed = true;
        Equal("30% Marked removal chance", possible.Describe());
        possible.Effects["marked"].Chance = 100;
        Equal("-1 Marked", possible.Describe());
        var retaliation = new PreviewOutcome { Hp = 16, MaxHp = 40 };
        retaliation.Consequences.Add("razor:counter", Loc.T("preview.retaliation", new { amount = 4, name = "Razorshade", effect = "Counter Stance" }));
        Equal("4 retaliation damage from Razorshade Counter Stance", retaliation.Describe());
        Equal("4 retaliation damage from Razorshade Counter Stance and 16 HP remaining", retaliation.Describe(true));
        retaliation.Consequences.Add("razor2:counter", Loc.T("preview.retaliation", new { amount = 2, name = "Razorshade 2", effect = "Counter Stance" }));
        Equal("4 retaliation damage from Razorshade Counter Stance and 2 retaliation damage from Razorshade 2 Counter Stance", retaliation.Describe());
        // Separate reaction identities let equal retaliation group even when one
        // recipient also receives healing from the binding.
        retaliation.Consequences.Remove("razor2:counter");
        retaliation.HealingAttempt = true; retaliation.Healing = 12;
        Equal("heal 12", retaliation.Describe(includeConsequences: false));
        Equal("4 retaliation damage from Razorshade Counter Stance", retaliation.DescribeConsequences());
        var you = new PreviewReadout.Target { Id = 1, Key = "reaction:1", Name = "You", Membership = false,
            Priority = -1, Result = retaliation.DescribeConsequences() };
        var ally = new PreviewReadout.Target { Id = 2, Key = "reaction:2", Name = "Hamada", Membership = false,
            Priority = -1, Result = retaliation.DescribeConsequences() };
        var healing = new PreviewReadout.Target { Id = 1, Name = "You", Result = retaliation.Describe(includeConsequences: false) };
        readout.Reset();
        Equal("You and Hamada: 4 retaliation damage from Razorshade Counter Stance\nYou: heal 12",
            readout.Read(new[] { healing, you, ally }, true));
        Equal("", readout.Read(new[] { healing }, false));
        // Cursor hover is skipped only for units the latest readout gave a result for.
        string Named() => string.Join(",", readout.Named.OrderBy(id => id));
        readout.Reset();
        readout.Read(new[] { Target(1, "12 damage") }, false);
        Equal("1", Named());
        readout.Read(new[] { Target(1, "12 damage") }, false);
        Equal("", Named());
        readout.Read(new[] { Target(1, "12 damage") }, true);
        Equal("1", Named());
        readout.Read(new[] { Target(1, "12 damage"), Target(2, "12 damage") }, false);
        Equal("2", Named());
        readout.Read(new[] { Target(1, "8 damage"), Target(2, "12 damage") }, false);
        Equal("1", Named());
        readout.Read(new[] { Target(2, "12 damage") }, false);
        Equal("", Named());
        readout.Read(new[] { healing, you, ally }, true);
        Equal("1,2", Named());
        Console.WriteLine($"PASS: {_checks} preview checks covering grouping, in/out, outcome changes, repeat, reset, statuses, lethal, immunity, dodge, healing, shielding and retaliation.");
    }
}
