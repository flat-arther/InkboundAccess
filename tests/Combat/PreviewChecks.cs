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
        var leader = new PreviewOutcome { ShieldGain = 2 };
        leader.AddStatus("drone", "Sentinel Drone", 1, false);
        leader.AddStatus("resistant", "Resistant", 1, false);
        leader.Changes.Add(new CombatOutcome { Kind = "stat", Id = "resist", StatusId = "resistant",
            Name = "Damage Resist", Amount = 25, Duration = "turn" });
        leader.Changes.Add(new CombatOutcome { Kind = "stat", Id = "omni", StatusId = "offensive",
            Name = "Omni Damage", Amount = 20, Duration = "turn", StatSource = "Mission Leader" });
        Equal("shield 2, +1 Sentinel Drone, +1 Resistant, and +20 Omni Damage this turn", leader.Describe());
        Equal("shield 2, 0 shield after, +1 Sentinel Drone, +1 Resistant, and +20 Omni Damage this turn", leader.Describe(true));
        leader.Changes.Add(new CombatOutcome { Kind = "stat", Id = "resist", Name = "Damage Resist", Amount = 5, Duration = "turn" });
        Equal("shield 2, +1 Sentinel Drone, +1 Resistant, +20 Omni Damage this turn, and +5 Damage Resist this turn", leader.Describe());
        var resist = new PreviewOutcome();
        resist.AddStatus("resistant", "Resistant", 1, true);
        resist.Changes.Add(new CombatOutcome { Kind = "stat", Id = "resist", StatusId = "resistant",
            StatusRemoved = true, Name = "Damage Resist", Amount = -25 });
        Equal("-1 Resistant", resist.Describe());
        var possibleResist = new PreviewOutcome();
        possibleResist.AddStatus("resistant", "Resistant", 1, false, 25);
        possibleResist.Changes.Add(new CombatOutcome { Kind = "stat", Id = "resist", StatusId = "resistant",
            Name = "Damage Resist", Amount = 25, Chance = 25 });
        Equal("25% Resistant chance", possibleResist.Describe());
        possibleResist.Changes.Add(new CombatOutcome { Kind = "stat", Id = "omni", StatusId = "stimulate",
            Name = "Omni Damage", Amount = 10, Duration = "turn" });
        Equal("25% Resistant chance and +10 Omni Damage this turn", possibleResist.Describe());
        var bonuses = new PreviewOutcome();
        bonuses.Changes.Add(new CombatOutcome { Kind = "summoned", Name = "Ink Slapper", Id = "slapper" });
        Equal("summoned Ink Slapper", bonuses.Describe());
        bonuses.Changes.Add(new CombatOutcome { Kind = "summoned", Name = "Ink Slapper", Id = "slapper" });
        Equal("Ink Slapper, 2 summoned", bonuses.Describe());
        bonuses.Changes.Clear();
        bonuses.Changes.Add(new CombatOutcome { Kind = "stat", Id = "omni", Name = "Omni Damage", Duration = "turn", Amount = 10 });
        Equal("+10 Omni Damage this turn", bonuses.Describe());
        bonuses.Changes.Add(new CombatOutcome { Kind = "will", Amount = 1 });
        bonuses.Changes.Add(new CombatOutcome { Kind = "ready", Name = "Bonk" });
        Equal("+10 Omni Damage this turn, +1 Will, and Bonk ready", bonuses.Describe());
        bonuses.Changes.Clear();
        bonuses.Changes.Add(new CombatOutcome { Kind = "charge", Name = "Zap", Amount = 1 });
        Equal("Zap gains critical charge", bonuses.Describe());
        bonuses.Changes.Add(new CombatOutcome { Kind = "charge", Name = "Bonk", Amount = 1 });
        Equal("Zap and Bonk gain critical charge", bonuses.Describe());
        foreach (var bonus in bonuses.Changes) bonus.Amount = -1;
        Equal("Zap and Bonk lose critical charge", bonuses.Describe());
        bonuses.Changes.RemoveAt(1);
        Equal("Zap loses critical charge", bonuses.Describe());
        bonuses.Changes.Clear();
        bonuses.Changes.Add(new CombatOutcome { Kind = "movement", Amount = 20 });
        bonuses.Changes.Add(new CombatOutcome { Kind = "movement", Amount = -20 });
        Equal("False", bonuses.HasBindingEffect.ToString());
        bonuses.Changes.Add(new CombatOutcome { Kind = "will", Amount = 1, Chance = 30 });
        Equal("30% chance: +1 Will", bonuses.Describe());
        bonuses.Changes.Clear();
        bonuses.Changes.Add(new CombatOutcome { Kind = "created", Name = "Celestial Spear", Position = "2 east" });
        Equal("Celestial Spear created, 2 east", bonuses.Describe());
        bonuses.Changes.Clear();
        bonuses.Changes.Add(new CombatOutcome { Kind = "stat", Name = "Crit Chance", Id = "crit", Amount = 3, Percent = true });
        Equal("+3% Crit Chance", bonuses.Describe());
        bonuses.Changes.Clear();
        bonuses.Changes.Add(new CombatOutcome { Kind = "cooldown", Name = "Zap", Amount = -2 });
        bonuses.Changes.Add(new CombatOutcome { Kind = "cooldown", Name = "Bonk", Amount = -2 });
        Equal("Zap and Bonk cooldowns -2", bonuses.Describe());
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
        outcome.AddStatus("frostbite", "Frostbite", 1, true);
        Equal("-1 Frostbite", outcome.Describe());
        outcome.AddStatus("frostbite", "Frostbite", 2, false);
        Equal("+1 Frostbite", outcome.Describe());
        outcome.AddStatus("frostbite", "Frostbite", 3, true);
        Equal("-2 Frostbite", outcome.Describe());
        outcome.AddStatus("frostbite", "Frostbite", 1, false, 30);
        Equal("-2 Frostbite and 30% Frostbite chance", outcome.Describe());

        var self = new PreviewOutcome();
        self.AddStatus("drone", "Sentinel Drone", 1, false);
        self.AddStatus("drone", "Sentinel Drone", 1, true);
        self.AddStatus("thread", "Thread Count", 4, true);
        self.AddStatus("thread", "Thread Count", 4, false);
        Equal("False", self.HasBindingEffect.ToString());
        self.AddStatus("thread", "Thread Count", 4, true);
        self.AddStatus("thread", "Thread Count", 5, false);
        Equal("+1 Thread Count", self.Describe());

        var slapper = new PreviewOutcome { Hit = true, Damage = 618 };
        slapper.AddStatus("frost", "Frostbite", 1, false);
        slapper.AddStatus("frost", "Frostbite", 1, true);
        slapper.AddStatus("shock", "Shocked", 1, false);
        var boss = new PreviewOutcome { Hit = true, Damage = 1403 };
        boss.AddStatus("frost", "Frostbite", 1, true);
        boss.AddStatus("frost", "Frostbite", 1, true);
        var linked = new PreviewReadout.Target { Id = 1, Name = "Argolath", Result = boss.Describe() };
        var aimed = new PreviewReadout.Target { Id = 2, Name = "Ink Slapper 2", Result = slapper.Describe() };
        linked.SetBindingOrder(false, false, false, false, 1);
        aimed.SetBindingOrder(true, true, false, false, 0);
        var cast = new PreviewReadout();
        Equal("Ink Slapper 2: 618 damage and +1 Shocked\nArgolath: 1403 damage and -2 Frostbite",
            cast.Read(new[] { linked, aimed }, true));
        var far = Target(3, "4 damage");
        var near = Target(4, "5 damage");
        var friendly = Target(5, "shield 2");
        far.SetBindingOrder(false, true, false, false, 16);
        near.SetBindingOrder(false, true, false, false, 4);
        friendly.SetBindingOrder(false, true, true, false, 0);
        Equal("Inkling 4 in: 5 damage\nInkling 3 in: 4 damage\nInkling 5 in: shield 2",
            cast.Read(new[] { linked, aimed, far, near, friendly }, false));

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
