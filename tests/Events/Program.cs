using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using InkboundAccess.Events;
using InkboundAccess.Combat;
using InkboundAccess.Localization;

namespace InkboundAccess { public static class TextUtil { public static string StripRichText(string text) => text?.Trim(); } }
namespace InkboundAccess.Localization { public static class LocalizationManager { public static bool Has(string table, string key) => true; } }
// This fixture exercises journal aggregation without a mounted UI or game-thread dispatcher.
namespace InkboundAccess.Screens
{
    internal static class ScreenLifecycle { internal static void Schedule(Action update) { } }
    internal static class EventLogScreen { internal static void Tick() { } }
}

internal static class Program
{
    private static int checks;
    private static LogFact Hit(int target, string name, int amount, string effect = "binding", bool critical = false)
        => new LogFact { Kind = "damage", Source = "Alex", SourceId = 1, TargetId = target, Target = name,
            EffectId = effect, Amount = amount, Critical = critical, DamageType = "", Category = LogCategory.Combat, People = LogPeople.Self, ReadUnits = new[] { 1 } };
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
    private static LogFact Status(string kind, int target, string name, string effect, int amount)
        => new LogFact { Kind = kind, TargetId = target, Target = name, Effect = effect, EffectId = effect, Amount = amount, Category = LogCategory.Effects, ReadUnits = Array.Empty<int>() };
    private static LogFact Money(string currency, long amount, long balance, int target = 1)
        => new LogFact { Kind = "currency_gain", TargetId = target, Target = target == 1 ? "Alex" : "Sam",
            CurrencyAmount = amount, Balance = balance, Effect = currency, EffectId = currency,
            Category = LogCategory.Currency, People = target == 1 ? LogPeople.Self : LogPeople.Allies };
    public static int Main()
    {
        try { Run(); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
    private static void Run()
    {
        Check(EventTypes.All.Select(t => t.ToString()).SequenceEqual(new[] { "Combat", "Turns", "Actions", "Effects", "Resources", "Currency", "Items", "Upgrades", "Progression", "Exploration" }),
            "UI and mod settings share exactly the agreed event type catalog");
        var view = new EventViewFilters();
        var reviewed = new LogEntry { Category = LogCategory.Combat, People = LogPeople.Self | LogPeople.Enemies };
        Check(view.Matches(reviewed), "Review filters initially show every type and participant");
        view.Set(LogCategory.Combat, false);
        Check(!view.Matches(reviewed), "UI type checkbox hides matching recorded messages");
        view.Set(LogCategory.Combat, true); view.Set(LogPeople.Self, false);
        Check(view.Matches(reviewed), "Participant review filters preserve any-matching-participant semantics");
        view.Set(LogPeople.Enemies, false);
        Check(!view.Matches(reviewed), "Hiding all involved participants hides the row");
        view.Set(LogPeople.Self, true);
        Check(view.Matches(reviewed), "Rechecking a review filter restores retained messages");
        EventOutput Output(EventOutput category, LogPeople people, EventOutput self, EventOutput enemy = EventOutput.Disabled)
            => EventDelivery.Resolve(category, people, p => p == LogPeople.Self ? self : p == LogPeople.Enemies ? enemy : EventOutput.Disabled);
        Check(Output(EventOutput.Disabled, LogPeople.Self, EventOutput.LogAndSpeech) == EventOutput.Disabled, "Disabled category blocks log and speech");
        Check(Output(EventOutput.LogOnly, LogPeople.Self, EventOutput.LogAndSpeech) == EventOutput.LogOnly, "Log-only category never speaks");
        Check(Output(EventOutput.LogAndSpeech, LogPeople.Self, EventOutput.LogOnly) == EventOutput.LogOnly, "Log-only participant limits speech");
        Check(Output(EventOutput.LogAndSpeech, LogPeople.Self, EventOutput.Disabled) == EventOutput.Disabled, "Disabled participant is excluded");
        Check(Output(EventOutput.LogAndSpeech, LogPeople.Self, EventOutput.LogAndSpeech) == EventOutput.LogAndSpeech, "Speech requires category and participant permission");
        Check(Output(EventOutput.LogAndSpeech, LogPeople.Self | LogPeople.Enemies, EventOutput.LogOnly, EventOutput.LogAndSpeech) == EventOutput.LogAndSpeech, "Mixed events retain any-participant matching");
        Check(Output(EventOutput.LogAndSpeech, LogPeople.Self | LogPeople.Enemies, EventOutput.LogOnly) == EventOutput.LogOnly, "Mixed events without speech-enabled participant stay log only");
        Check(Output(EventOutput.LogAndSpeech, 0, EventOutput.LogAndSpeech) == EventOutput.Disabled, "No eligible participant is excluded");
        var locale = Directory.GetFiles("assets/locale/en-US", "*.json").SelectMany(path =>
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.EnumerateObject().Select(property =>
                (property.Name, Value: property.Value.GetString())).ToArray();
        }).ToDictionary(entry => entry.Name, entry => entry.Value);
        Message.LocalizationResolver = (table, key) => locale[key];
        var journal = new EventJournal();
        var supplemental = new EventJournal();
        supplemental.Add(Status("gain", 1, "Sam", "Resistant", 1));
        var resistGain = new CombatOutcome { Kind = "stat", Name = "Damage Resist", Amount = 25, StatusId = "Resistant" };
        var resistLoss = new CombatOutcome { Kind = "stat", Name = "Damage Resist", Amount = -25, StatusId = "Resistant", StatusRemoved = true };
        Check(supplemental.ReportsStatus(1, resistGain) && !supplemental.ReportsStatus(2, resistGain)
            && !supplemental.ReportsStatus(1, resistLoss) && !supplemental.ReportsStatus(1, new CombatOutcome { StatusId = "Offensive Mode" }),
            "Only a reported status on the matching recipient and direction covers a stat change");
        supplemental.Flush();
        Check(!supplemental.ReportsStatus(1, resistGain), "Earlier status entries cannot hide later stat adjustments");
        supplemental.Add(Status("loss", 1, "Sam", "Resistant", 0));
        Check(supplemental.ReportsStatus(1, resistLoss) && !supplemental.ReportsStatus(1, resistGain),
            "A status removal covers the associated loss only");
        supplemental.Flush();
        void Record(CombatOutcome change, LogPeople people = LogPeople.Self)
        {
            supplemental.Add(new LogFact { Kind = "outcome", Target = "Sam", TargetId = 1, People = people,
                Outcome = change });
        }
        Record(new CombatOutcome { Kind = "movement", Amount = -15 });
        Record(new CombatOutcome { Kind = "movement", Amount = 10 });
        var movement = supplemental.Flush();
        Check(movement[0].Text == "Sam lost 15 Movement." && movement[0].Review(true) ==
            "Sam lost 15 Movement.\n" + (1.5).ToString("0.#") + " meters", "Detailed Movement loss preserves exact tenths");
        Check(movement[1].Review(true) == "Sam gained 10 Movement.\n1 meter", "Singular Movement gain distance");
        Record(new CombatOutcome { Kind = "collected", Name = "Power Orb" });
        supplemental.Add(new LogFact { Kind = "outcome", Target = "Sam", TargetId = 1, Resolution = "pickup:1",
            Outcome = new CombatOutcome { Kind = "will", Amount = 1 } });
        supplemental.Add(new LogFact { Kind = "order_barrier", ScopedBarrier = true, TargetId = 1 });
        supplemental.Add(new LogFact { Kind = "outcome", Target = "Sam", TargetId = 1, Resolution = "pickup:1",
            Cause = "proc:2", Outcome = new CombatOutcome { Kind = "movement", Amount = 10 } });
        Check(supplemental.Flush().Select(e => e.Review(true)).SequenceEqual(new[] {
            "Sam collected Power Orb.", "Sam gained 1 Will and 10 Movement.\n1 meter" }),
            "Power Orb keeps collection separate and combines direct and triggered resources");
        void OrbReward(string kind, long amount, string pickup = "pickup:3", int target = 1)
            => supplemental.Add(new LogFact { Kind = "outcome", Target = target == 1 ? "FlatArther" : "Sam",
                TargetId = target, ReadUnits = new[] { target }, Pickup = pickup, Resolution = pickup,
                Category = kind == "stat" ? LogCategory.Effects : LogCategory.Resources,
                Outcome = new CombatOutcome { Kind = kind, Name = kind == "stat" ? "Omni Damage" : "Mission Leader",
                    Id = kind, Amount = amount } });
        OrbReward("will", 1);
        OrbReward("ready", 0);
        OrbReward("movement", 10);
        Check(supplemental.Flush().Select(e => e.Review(true)).SequenceEqual(new[] {
            "FlatArther gained 1 Will and 10 Movement.\n1 meter", "Mission Leader ready." }),
            "Readiness follows the collector's combined rewards exactly once");
        foreach (var interrupted in new[] { "will", "stat" })
        {
            OrbReward(interrupted, 1);
            OrbReward("cooldown", -1);
            OrbReward("charge", 1);
            OrbReward("ready", 0);
            foreach (var kind in new[] { "shield", "heal", "critical_charge", "gain", "loss" })
                supplemental.Add(new LogFact { Kind = kind, Target = "FlatArther", TargetId = 1,
                    Pickup = "pickup:3", Effect = "Test", Amount = 1, ReadUnits = new[] { 1 } });
            OrbReward(interrupted == "will" ? "stat" : "will", 5);
            OrbReward(interrupted, 2);
            var rewards = supplemental.Flush();
            Check(rewards.Count == 10 && rewards[0].Text == (interrupted == "will"
                ? "FlatArther gained 3 Will." : "FlatArther gained 3 Omni Damage."),
                "Other pickup rewards stay visible without splitting " + interrupted + ": " + string.Join(" | ", rewards.Select(r => r.Text)));
        }
        OrbReward("will", 1);
        OrbReward("will", 2, target: 2);
        OrbReward("movement", 10);
        OrbReward("movement", -5);
        OrbReward("will", 1);
        OrbReward("movement", 10, "pickup:4");
        Check(supplemental.Flush().Select(e => e.Text).SequenceEqual(new[] {
            "FlatArther gained 1 Will and 10 Movement.", "Sam gained 2 Will.", "FlatArther lost 5 Movement.",
            "FlatArther gained 1 Will.", "FlatArther gained 10 Movement." }), "Pickup totals respect recipient, spending and next pickup");
        OrbReward("will", 1);
        OrbReward("ready", 0, "unrelated");
        OrbReward("movement", 10);
        Check(supplemental.Flush().Count == 3, "Unrelated readiness still separates rewards");
        foreach (var sign in new[] { 1, -1 })
        {
            Record(new CombatOutcome { Kind = "movement", Amount = sign * 5 });
            Record(new CombatOutcome { Kind = "will", Amount = sign });
            Record(new CombatOutcome { Kind = "movement", Amount = sign * 15 });
            Record(new CombatOutcome { Kind = "will", Amount = sign * 2 });
        }
        Check(supplemental.Flush().Select(e => e.Review(true)).SequenceEqual(new[] {
            "Sam gained 3 Will and 20 Movement.\n2 meters", "Sam lost 3 Will and 20 Movement.\n2 meters" }),
            "Resource totals keep opposing directions separate and convert the combined distance");
        Record(new CombatOutcome { Kind = "stat", Name = "Omni Damage", Amount = 10, Duration = "turn" });
        Check(supplemental.Flush().Single().Text == "Sam gained 10 Omni Damage this turn.", "Stimulate bonus");
        void ThreadShield(int amount)
            => Record(new CombatOutcome { Kind = "stat", Name = "Shielding", Id = "shielding",
                StatusId = "opxwBcBW", StatusRemoved = amount < 0, Amount = amount,
                Duration = amount > 0 ? "combat" : null, StatSource = amount > 0 ? "Thread Count" : null });
        ThreadShield(2);
        for (int i = 0; i < 4; i++) { ThreadShield(-2); ThreadShield(2); }
        Check(supplemental.Flush().Single().Text == "Sam gained 2 Shielding this combat from Thread Count.",
            "Thread Count refreshes preserve only the original Shielding gain");
        ThreadShield(-2); ThreadShield(3);
        Check(supplemental.Flush().Single().Text == "Sam gained 1 Shielding this combat from Thread Count.",
            "Thread Count increase retains its source");
        ThreadShield(-3); ThreadShield(1);
        Check(supplemental.Flush().Single().Text == "Sam lost 2 Shielding.", "Thread Count decrease");
        ThreadShield(-1);
        Check(supplemental.Flush().Single().Text == "Sam lost 1 Shielding.", "Last thread removed");
        void Omni(string action, string cause, string duration = "turn", int amount = 20, int target = 1, string source = null)
            => supplemental.Add(new LogFact { Kind = "outcome", Category = LogCategory.Effects,
                TargetId = target, Target = target == 1 ? "FlatArther" : "Sam", ReadUnits = new[] { target },
                Cause = cause, Resolution = action, Outcome = new CombatOutcome { Kind = "stat",
                    Id = "omni", Name = "Omni Damage", Amount = amount, Duration = duration, StatSource = source } });
        Omni("turn-start:6", "brick", "combat", source: "Blessed Brickstones");
        Omni("turn-start:6", "relic", source: "Unearthed Relic");
        supplemental.Add(new LogFact { Kind = "shield", TargetId = 1, Target = "FlatArther", Amount = 1, ReadUnits = new[] { 1 } });
        supplemental.Add(Status("gain", 1, "FlatArther", "Resistant", 1));
        supplemental.Add(Status("gain", 9, "Argolath", "Shocked", 1));
        Omni("turn-start:6", "relic", source: "Unearthed Relic");
        Check(supplemental.Flush().Select(e => e.Text).SequenceEqual(new[] {
            "FlatArther gained 20 Omni Damage this combat from Blessed Brickstones.",
            "FlatArther gained 1 shield.", "FlatArther gained 1 Resistant.", "Argolath gained 1 Shocked.",
            "FlatArther gained 40 Omni Damage this turn from Unearthed Relic." }), "Shield triggers precede the attributed turn bonus");
        Omni("turn-start:7", "a", source: "First"); Omni("turn-start:7", "b", source: "Second");
        Check(supplemental.Flush().Select(e => e.Text).SequenceEqual(new[] {
            "FlatArther gained 20 Omni Damage this turn from First.",
            "FlatArther gained 20 Omni Damage this turn from Second." }), "Distinct sources keep their own totals");
        Omni("turn-start:8", "a", source: "First"); Omni("turn-start:8", "b");
        Check(supplemental.Flush().Select(e => e.Text).SequenceEqual(new[] {
            "FlatArther gained 20 Omni Damage this turn from First.", "FlatArther gained 20 Omni Damage this turn." }),
            "Partial attribution cannot credit a single source with the entire bonus");
        Omni("turn-start:9", "a"); supplemental.Add(Hit(2, "Enemy", 10)); Omni("turn-start:9", "b");
        Check(supplemental.Flush().Count == 3, "A turn bonus cannot move past dependent damage");
        Omni("turn-start:5", "tick:combat", "combat");
        Omni("turn-start:5", "tick:first");
        supplemental.Add(new LogFact { Kind = "order_barrier", ScopedBarrier = true, TargetId = 1 });
        Omni("turn-start:5", "tick:second");
        Check(supplemental.Flush().Select(e => e.Text).SequenceEqual(new[] {
            "FlatArther gained 20 Omni Damage this combat.", "FlatArther gained 40 Omni Damage this turn." }),
            "Turn-start bonuses from different effects sum by duration across internal bookkeeping");
        Omni("cast:1", null); Omni("cast:1", "cast:1/proc");
        Omni("cast:2", null); Omni("cast:2", "cast:2/proc", target: 2);
        Check(supplemental.Flush().Select(e => e.Text).SequenceEqual(new[] {
            "FlatArther gained 40 Omni Damage this turn.", "FlatArther gained 20 Omni Damage this turn.",
            "Sam gained 20 Omni Damage this turn." }), "Stat totals respect cast and recipient");
        Omni("cast:3", "a", null); Omni("cast:3", "b", null, -5); Omni("cast:3", "c", null);
        Check(supplemental.Flush().Count == 3, "An opposite stat change separates gains");
        Omni("cast:4", "a"); supplemental.Add(Hit(2, "Enemy", 10)); Omni("cast:4", "b");
        Check(supplemental.Flush().Count == 3, "Stat totals cannot move a later bonus ahead of dependent damage");
        Record(new CombatOutcome { Kind = "ready", Name = "Bonk" });
        Record(new CombatOutcome { Kind = "ready", Name = "Zap" });
        Check(supplemental.Flush().Single().Text == "Bonk and Zap ready.", "Grouped readiness");
        Record(new CombatOutcome { Kind = "cooldown", Name = "Zap", Amount = -1 }, LogPeople.Allies);
        Check(supplemental.Flush().Single().Text == "Sam's Zap cooldown decreased by 1.", "Explicit teammate cooldown");
        Record(new CombatOutcome { Kind = "collected", Name = "Power Orb" });
        Check(supplemental.Flush().Single().Text == "Sam collected Power Orb.", "Native pickup name");
        for (int i = 0; i < 2; i++)
            Record(new CombatOutcome { Kind = "created", Name = "Power Orb", Id = "orb", Position = "N 3" });
        Check(supplemental.Flush().Single().Text == "Power Orb, 2 appeared.", "Grouped pickups keep the localized name once");
        void Summon(string name, string id, string cast, int owner = 9)
            => supplemental.Add(new LogFact { Kind = "outcome", Target = owner == 9 ? "Argolath" : "Other",
                TargetId = owner, Resolution = cast, ReadUnits = new[] { owner },
                Outcome = new CombatOutcome { Kind = "summoned", Name = name, Id = id, Position = "N 3" } });
        Summon("Ink Slapper 5", "slapper", "phase2");
        supplemental.Add(new LogFact { Kind = "order_barrier", ScopedBarrier = true, TargetId = 5 });
        Summon("Ink Slapper 6", "slapper", "phase2");
        Summon("Ink Slapper 7", "slapper", "phase2");
        Summon("Ink Slapper 8", "slapper", "phase2");
        Check(supplemental.Flush().Single().Text == "Argolath summoned Ink Slapper 5, Ink Slapper 6, Ink Slapper 7, and Ink Slapper 8.",
            "One names-only summon list across silent setup changes");
        Summon("Ink Slapper", "slapper", "a");
        Summon("Inkling", "inkling", "a");
        Summon("Ink Slapper 2", "slapper", "b");
        Summon("Inkling 2", "inkling", "b", 10);
        Check(supplemental.Flush().Select(e => e.Text).SequenceEqual(new[] { "Argolath summoned Ink Slapper and Inkling.",
            "Argolath summoned Ink Slapper 2.", "Other summoned Inkling 2." }), "Summon lists respect cast and owner");
        Record(new CombatOutcome { Kind = "stat", Id = "crit", Name = "Crit Chance", Percent = true, Amount = 10 });
        Check(supplemental.Flush().Single().Text == "Sam gained 10% Crit Chance.", "Percentage stat");
        Record(new CombatOutcome { Kind = "pull", Position = "2 east" });
        Check(supplemental.Flush().Single().Text == "Sam was pulled 2 east.", "Keep configured position wording");
        Check(!journal.HasPending, "Idle journal has no immediate work");
        journal.Add(new LogFact { Kind = "stat", Category = LogCategory.Upgrades, Effect = "Max HP",
            StatDelta = 5, People = LogPeople.Self });
        Check(journal.HasPending, "New immediate facts need flushing");
        journal.Add(new LogFact { Kind = "stat", Category = LogCategory.Upgrades, Effect = "Max HP",
            StatDelta = -3, People = LogPeople.Self });
        var stats = journal.Flush();
        Check(!journal.HasPending, "Flushing drains immediate work");
        Check(stats.Select(row => row.Text).SequenceEqual(new[] { "Gained 5 Max HP.", "Lost 3 Max HP." }),
            "Stat gain and loss use the native stat name and omit the player name");
        Check(stats.Count == 2 && stats.All(row => row.Category == LogCategory.Upgrades && row.People == LogPeople.Self),
            "Stat changes retain their Events filters");
        journal.Add(new LogFact { Kind = "use", Source = "Alex", Effect = "Smash", Category = LogCategory.Actions,
            Detail = "Binding description\nKeyword explanation", People = LogPeople.Self });
        journal.Add(Hit(2, "Enemy 1", 12)); journal.Add(Hit(3, "Enemy 2", 12));
        var rows = journal.Flush();
        Check(rows.Count == 2, "One use then one aggregated damage entry");
        Check(rows[0].Text == "Alex used Smash.", "Binding activation first");
        Check(rows[1].Text.Contains("12 damage to Enemy 1 and Enemy 2"), "Equal damage groups targets");
        Check(!rows[1].Text.Contains("each"), "Requested damage wording");
        Check(!rows[0].Text.Contains("description") && rows[0].Detail.Contains("Keyword"), "Details separate from short readout");
        Check(journal.Flush().Count == 0, "Flushed facts cannot replay");

        journal.Add(new LogFact { Kind = "critical_charge", Effect = "Bonk", Category = LogCategory.Resources,
            People = LogPeople.Self, Detail = "Binding description" });
        rows = journal.Flush();
        Check(rows.Count == 1 && rows[0].Text == "Bonk gained critical charge.", "Critical charge names the binding");
        Check(rows[0].Category == LogCategory.Resources && rows[0].People == LogPeople.Self
            && rows[0].Detail == "Binding description", "Critical charge retains filters and panel description");

        LogFact Charge(int owner, string name, string binding = null) => new LogFact
        {
            Kind = "critical_charge", Category = LogCategory.Resources, TargetId = owner, Target = name,
            People = owner == 1 ? LogPeople.Self : LogPeople.Allies, Effect = binding,
            ReadUnits = Array.Empty<int>(),
            Detail = binding == null ? null : binding + " details"
        };
        var charges = new EventJournal();
        charges.HoldTurnStartCharge(Charge(1, "Alex", "Bonk"));
        charges.HoldTurnStartCharge(Charge(2, "Sam"));
        charges.Add(Hit(4, "Enemy 1", 3));
        Check(charges.Flush().Count == 1, "Other events can flush during turn setup");
        charges.HoldTurnStartCharge(Charge(1, "Alex", "Smash"));
        charges.HoldTurnStartCharge(Charge(2, "Sam"));
        charges.HoldTurnStartCharge(Charge(3, "Lee"));
        Check(charges.Flush().Count == 0, "Held charge gains stay silent during setup");
        charges.Add(new LogFact { Kind = "notification", Effect = "Turn 2", Category = LogCategory.Combat, People = LogPeople.Self });
        Check(charges.Flush().Single().Text == "Turn 2", "Turn entry flushes before the held gains");
        charges.ReleaseTurnStartCharges();
        rows = charges.Flush();
        Check(rows.Select(row => row.Text).SequenceEqual(new[] { "Bonk and Smash gained critical charge.",
            "Sam gained 2 critical charges.", "Lee gained critical charge." }), "Held gains group per player across intervening flushes");
        Check(rows[0].People == LogPeople.Self && rows[0].Detail == "Bonk details\nSmash details"
            && rows[1].People == LogPeople.Allies && string.IsNullOrEmpty(rows[1].Detail), "Only local gains expose binding details");
        charges.ReleaseTurnStartCharges();
        Check(charges.Flush().Count == 0, "Held gains release once");
        charges.HoldTurnStartCharge(Charge(2, "Sam"));
        charges.ClearTurnStartCharges();
        charges.ReleaseTurnStartCharges();
        Check(charges.Flush().Count == 0, "Abandoned turn setup drops stale gains");
        charges.Add(Charge(2, "Sam"));
        charges.Add(Charge(2, "Sam"));
        Check(charges.Flush().Single().Text == "Sam gained 2 critical charges.", "In-action gains also group");

        var objectives = new EventJournal();
        const string instruction = "Try walking before committing movement\nPress R to check movement";
        objectives.Add(new LogFact { Kind = "instruction", Effect = instruction,
            Category = LogCategory.Progression, People = LogPeople.Self });
        objectives.Add(Hit(2, "Enemy 1", 3));
        objectives.Add(new LogFact { Kind = "instruction", Effect = instruction,
            Category = LogCategory.Progression, People = LogPeople.Self });
        rows = objectives.Flush();
        Check(rows.Count == 3 && rows[0].Instruction && !rows[1].Instruction && rows[2].Instruction,
            "Objective delivery remains separate from combat outcomes");
        Check(rows[0].Text == instruction && rows[2].Text == instruction && rows[0].Detail == "",
            "Objective text is available directly in the Events buffer");
        Check(objectives.Entries.Count(e => e.Instruction) == 2 && objectives.Entries[1].Text == rows[1].Text,
            "Objectives remain in chronological history around combat events");
        Check(objectives.Flush().Count == 0, "Acknowledged instructions cannot replay after flushing");

        objectives.Add(Hit(2, "Enemy 1", 1)); objectives.Flush();
        Check(!objectives.Entries.Last().Instruction && objectives.Entries.Count(e => e.Instruction) == 2,
            "New combat events follow objectives naturally without moving or deleting them");
        for (int i = 0; i < EventJournal.Capacity + 5; i++) { objectives.Add(Hit(2, "Enemy 1", 1)); objectives.Flush(); }
        Check(objectives.Entries.Count == EventJournal.Capacity && !objectives.Entries.Any(e => e.Instruction),
            "Old objectives use ordinary history capacity rather than special retention");
        journal.Add(Hit(2, "Enemy 1", 5)); journal.Add(Hit(3, "Enemy 2", 8));
        rows = journal.Flush();

        Check(rows.Count == 1 && rows[0].Text.Contains("5 damage to Enemy 1") && rows[0].Text.Contains("8 to Enemy 2"), "Unequal damage preserves amounts");
        journal.Add(Hit(2, "Enemy 1", 5)); journal.Add(Hit(2, "Enemy 1", 7));
        Check(journal.Flush().Single().Text.Contains("12 damage"), "Repeated hits sum per target");
        journal.Add(Hit(2, "Enemy 1", 5)); journal.Add(Hit(2, "Enemy 1", 7, "Burn")); journal.Add(Hit(2, "Enemy 1", 3, critical: true));
        Check(journal.Flush().Count == 3, "Separate effects and critical hits retain attribution");
        LogFact Component(int id, int amount, string effect = null, string resolution = "attack")
        {
            var fact = Hit(id, "Enemy " + id, amount, effect ?? "binding");
            fact.DamageType = effect == null ? "Magic Binding" : "Magic";
            fact.Effect = effect;
            fact.Source = effect ?? "Alex";
            fact.Detail = effect ?? "Binding";
            fact.Resolution = resolution;
            journal.Add(fact);
            return fact;
        }
        Component(1, 100); Component(1, 200); Component(2, 300);
        Component(2, 200, "Frostbite"); Component(1, 200, "Frostbite");
        var shared = journal.Flush().Single();
        Check(shared.Text == "Alex dealt 300 Magic Binding damage and 200 Magic Frostbite damage to Enemy 1 and Enemy 2."
            && shared.Detail == "Binding\nFrostbite", "Shared recipient sets combine across reverse order and retain details");
        Component(1, 300); Component(1, 200, "Frostbite"); Component(2, 300); Component(2, 150, "Frostbite");
        Check(journal.Flush().Single().Text == "Alex dealt 300 Magic Binding damage to Enemy 1 and Enemy 2.\n" +
            "200 Magic Frostbite damage to Enemy 1 and 150 to Enemy 2.", "Shared binding and unequal proc amounts");
        Component(1, 300); Component(1, 200, "Frostbite"); Component(2, 300);
        Check(journal.Flush().Single().Text == "Alex dealt 300 Magic Binding damage to Enemy 1 and Enemy 2.\n" +
            "200 Magic Frostbite damage to Enemy 1.", "Partial recipient set stays explicit");
        Component(1, 300); Component(1, 200).Critical = true;
        Check(journal.Flush().Single().Text == "Alex dealt 300 Magic Binding damage and 200 critical Magic Binding damage to Enemy 1.",
            "Critical and ordinary components stay distinct in one attack");
        Component(1, 300); Component(1, 300, resolution: "next");
        Check(journal.Flush().Count == 2, "Two casts in one batch do not merge");
        Component(1, 300); Component(2, 300);
        var transfer = Component(2, 300, "Leviathan");
        transfer.DamageType = null; transfer.Transfer = true;
        Check(journal.Flush().Single().Text.EndsWith("\nLeviathan transferred 300 damage to Enemy 2."),
            "Direct and transferred damage on one target stay separate");
        Component(1, 300); var protectedHit = Component(2, 300);
        protectedHit.ShieldLoss = 100; protectedHit.HealthLoss = 200;
        Check(journal.Flush().Single().Text == "Alex dealt 300 Magic Binding damage to Enemy 1 and 300 to Enemy 2 (100 shield and 200 health lost).",
            "Only the absorbing target reports shield loss");
        foreach (int changed in new[] { 2, 3, 4 })
        {
            var slasher = Component(2, 44); slasher.Target = "Inkling Slasher 2"; slasher.Cause = "attack";
            var bomb = Component(3, 31); bomb.Target = "Bombbit"; bomb.Cause = "attack";
            journal.Add(new LogFact { Kind = "order_barrier", TargetId = changed,
                ScopedBarrier = true, ReadUnits = Array.Empty<int>() });
            var proc = Component(2, 70, "Frostbite"); proc.Target = slasher.Target;
            proc.Cause = "attack/frost"; proc.ReadUnits = new[] { 1, 2, 4 };
            Check(journal.Flush().Single().Text == "Alex dealt 44 Magic Binding damage to Inkling Slasher 2 and 31 to Bombbit.\n" +
                "70 Magic Frostbite damage to Inkling Slasher 2.", "Silent state changes preserve Thread's full damage breakdown");
        }
        const string four = "Alex dealt 44 Magic Binding damage to Enemy 1, Enemy 2, Enemy 3, and Enemy 4.\n";
        for (int id = 1; id <= 4; id++) Component(id, 44);
        Component(1, 70, "Frostbite"); Component(2, 50, "Frostbite");
        Check(journal.Flush().Single().Text == four + "70 Magic Frostbite damage to Enemy 1 and 50 to Enemy 2.",
            "Only two of four targets take Frostbite");
        for (int id = 1; id <= 4; id++)
        {
            Component(id, 44);
            Component(id, id <= 2 ? 70 : 50, "Frostbite");
        }
        Check(journal.Flush().Single().Text == four +
            "70 Magic Frostbite damage to Enemy 1 and Enemy 2, and 50 to Enemy 3 and Enemy 4.",
            "Each Frostbite amount names its pair of recipients");
        for (int id = 1; id <= 4; id++)
        {
            Component(id, id <= 2 ? 44 : 31);
            Component(id, id % 2 == 1 ? 70 : 50, "Frostbite");
        }
        Check(journal.Flush().Single().Text == "Alex dealt 44 Magic Binding damage to Enemy 1 and Enemy 2, and 31 to Enemy 3 and Enemy 4.\n" +
            "70 Magic Frostbite damage to Enemy 1 and Enemy 3, and 50 to Enemy 2 and Enemy 4.",
            "Crossed recipient sets retain one line per source");
        Component(1, 70, "Frostbite"); Component(2, 70, "Frostbite"); Component(1, 44);
        Check(journal.Flush().Single().Text == "Alex dealt 44 Magic Binding damage to Enemy 1.\n" +
            "70 Magic Frostbite damage to Enemy 1 and Enemy 2.", "Binding leads even when the effect hits more targets first");
        Component(1, 44); Component(2, 31); Component(1, 70, "Frostbite"); Component(2, 50, "Frostbite");
        Check(journal.Flush().Single().Text == "Alex dealt 44 Magic Binding damage to Enemy 1 and 31 to Enemy 2.\n" +
            "70 Magic Frostbite damage to Enemy 1 and 50 to Enemy 2.", "Matching subsets never split either source");
        Component(2, 44);
        journal.Add(new LogFact { Kind = "immune", TargetId = 2, Target = "Enemy 2", ReadUnits = new[] { 2 } });
        Component(2, 70, "Frostbite");
        Check(journal.Flush().Count == 3, "Visible immunity still separates dependent outcomes");
        void SpendFrostbite(string cause)
        {
            var loss = Status("loss", 2, "Lusk the Blightbag", "Frostbite", 1);
            loss.Cause = cause;
            loss.Detail = "Frostbite details";
            journal.Add(loss);
        }
        Component(2, 330, "Smiting Lightning").Target = "Lusk the Blightbag";
        var drone = Component(2, 468, "Sentinel Drone");
        drone.Target = "Lusk the Blightbag";
        drone.DamageType = "Physical";
        foreach (string cause in new[] { "attack/frost", "attack/drone/frost" })
        {
            var hit = Component(2, 264, "Frostbite");
            hit.Target = "Lusk the Blightbag";
            hit.Cause = cause;
            SpendFrostbite(cause);
        }
        journal.Add(Status("loss", 1, "FlatArther", "Sentinel Drone", 0));
        rows = journal.Flush();
        Check(rows.Count == 3 && rows[0].Text.Contains("528 Magic Frostbite damage")
            && rows[1].Text == "Lusk the Blightbag lost 2 Frostbite." && rows[1].Detail == "Frostbite details"
            && rows[2].Text == "FlatArther lost Sentinel Drone.", "Zap and Sentinel Drone spend Frostbite together");
        SpendFrostbite("attack/frost");
        SpendFrostbite("another/drone/frost");
        Check(journal.Flush().Count == 2, "Separate attacks retain separate stack losses");
        SpendFrostbite("attack/frost");
        journal.Add(Status("gain", 2, "Lusk the Blightbag", "Frostbite", 1));
        SpendFrostbite("attack/drone/frost");
        Check(journal.Flush().Count == 3, "Reapplication separates losses even within one attack");
        // Zap applies Shocked to the primary target. Its discharge damages everyone
        // else, and LinkHealth delivers the tentacle hits later in the same cast.
        LogFact ZapHit(int target, int amount, string effect = null, int attached = 3)
        {
            var hit = Component(target, amount, effect);
            hit.Cause = effect == null ? "attack" : "attack/" + effect;
            hit.ReadUnits = new[] { 1, attached, target };
            if (effect == "Shocked") hit.DamageType = null;
            if (effect == "Leviathan") { hit.Transfer = true; hit.DamageType = null; }
            if (effect == "Sentinel Drone") hit.DamageType = "Physical";
            return hit;
        }
        ZapHit(3, 806);
        var appliedShock = Status("gain", 3, "Enemy 3", "Shocked", 2);
        appliedShock.Resolution = "attack";
        journal.Add(appliedShock);
        ZapHit(2, 242); ZapHit(9, 242);
        foreach (int id in new[] { 3, 2 })
        {
            ZapHit(id, 161, "Smiting Lightning", id);
            ZapHit(id, id == 3 ? 304 : 310, "Sentinel Drone", id);
        }
        foreach (int id in new[] { 9, 4, 2, 5 }) ZapHit(id, 604, "Shocked");
        ZapHit(9, 2860, "Leviathan");
        var discharged = Status("loss", 3, "Enemy 3", "Shocked", 0);
        discharged.Cause = "attack/Shocked";
        journal.Add(discharged);
        ZapHit(9, 161, "Frostbite", 9);
        ZapHit(9, 161, "Smiting Lightning", 9);
        ZapHit(9, 316, "Sentinel Drone", 9);
        ZapHit(9, 465, "Leviathan");
        void SpendOnBoss(string cause)
        {
            var loss = Status("loss", 9, "Enemy 9", "Frostbite", 1);
            loss.Cause = cause;
            journal.Add(loss);
        }
        SpendOnBoss("attack/Frostbite");
        ZapHit(9, 97, "Frostbite", 9);
        ZapHit(9, 471, "Leviathan", 2);
        SpendOnBoss("attack/drone/Frostbite");
        rows = journal.Flush();
        Check(rows.Count == 4 && rows[0].Text.Contains("258 Magic Frostbite damage")
            && rows[0].Text.EndsWith("Leviathan transferred 3796 damage to Enemy 9.")
            && rows[1].Text == "Enemy 3 gained 2 Shocked." && rows[2].Text == "Enemy 3 lost Shocked."
            && rows[3].Text == "Enemy 9 lost 2 Frostbite.", "Zap resolution: " + string.Join(" | ", rows.Select(e => e.Text)));
        ZapHit(3, 1663).HitId = 1;
        ZapHit(9, 856, "Shocked");
        ZapHit(2, 1712, "Shocked").HitId = 2;
        foreach (int id in new[] { 4, 6, 7 }) ZapHit(id, 1284, "Shocked").HitId = id;
        ZapHit(5, 216, "Shocked").HitId = 5;
        ZapHit(9, 1713, "Leviathan").TransferFrom = 1;
        journal.Add(discharged);
        journal.Add(new LogFact { Kind = "immune", TargetId = 3, Target = "Enemy 3", ReadUnits = new[] { 9 } });
        var might = Status("loss", 3, "Enemy 3", "Inky Might", 0);
        might.ReadUnits = new[] { 9 };
        journal.Add(might);
        foreach (int id in new[] { 2, 4, 6, 7, 5 })
            ZapHit(9, id == 2 ? 1712 : 1284, "Leviathan", id).TransferFrom = id;
        rows = journal.Flush();
        Check(rows.Count == 4 && rows[0].Text.Contains("856 Shocked damage to Enemy 9")
            && rows[0].Text.EndsWith("Leviathan transferred 8561 damage to Enemy 9.")
            && rows[1].Text == "Enemy 3 lost Shocked." && rows[2].Text == "Enemy 3 gained invulnerable."
            && rows[3].Text == "Enemy 3 lost Inky Might.", "Queued transfers: " + string.Join(" | ", rows.Select(e => e.Text)));
        foreach (var boundary in new[] { "recipient", "unknown hit", "different cast" })
        {
            ZapHit(3, 100).HitId = 10;
            journal.Add(new LogFact { Kind = "immune", TargetId = boundary == "recipient" ? 9 : 3,
                Target = "Enemy", ReadUnits = new[] { 9 } });
            var linked = ZapHit(9, 100, "Leviathan");
            linked.TransferFrom = boundary == "unknown hit" ? 11 : 10;
            if (boundary == "different cast") linked.Resolution = "next";
            Check(journal.Flush().Count == 3, "Transfer respects " + boundary);
        }
        ZapHit(3, 806);
        ZapHit(9, 604, "Shocked");
        journal.Add(discharged);
        journal.Add(appliedShock);
        ZapHit(3, 161, "Smiting Lightning");
        rows = journal.Flush();
        Check(rows.Count == 4 && rows[1].Text == "Enemy 3 lost Shocked."
            && rows[2].Text == "Enemy 3 gained 2 Shocked.", "Reapplication fences damage even after a discharge");
        ZapHit(9, 604, "Shocked", 2);
        journal.Add(discharged);
        ZapHit(3, 161, "Smiting Lightning");
        Check(journal.Flush().Count == 3, "Another unit's Shocked discharge cannot absorb a loss");
        ZapHit(9, 161, "Frostbite", 9);
        SpendOnBoss("attack/drone/Frostbite");
        ZapHit(9, 97, "Frostbite", 9);
        SpendOnBoss("attack/Frostbite");
        rows = journal.Flush();
        Check(rows.Count == 2 && rows[0].Text.Contains("258 Magic damage") && rows[1].Text == "Enemy 9 lost 2 Frostbite.",
            "Queued Frostbite losses may arrive in the opposite order from the hits");
        var shield = Hit(2, "Enemy 1", 5); shield.ShieldLoss = 3; shield.HealthLoss = 2;
        journal.Add(shield);
        Check(journal.Flush().Single().Text.Contains("3 shield and 2 health lost"), "Damage preserves shield and health losses");

        journal.Add(new LogFact { Kind = "gain", Target = "Alex", TargetId = 1, Effect = "Burn", EffectId = "burn", Amount = 5, Category = LogCategory.Effects });
        journal.Add(new LogFact { Kind = "gain", Target = "Alex", TargetId = 1, Effect = "Frostbite", EffectId = "frost", Amount = 4, Category = LogCategory.Effects });
        journal.Add(new LogFact { Kind = "loss", Target = "Alex", TargetId = 1, Effect = "Burn", EffectId = "burn", Amount = 2, Category = LogCategory.Effects });
        rows = journal.Flush();
        Check(rows.Count == 2 && rows[0].Text.Contains("5 Burn and 4 Frostbite"), "Status gains aggregate");
        Check(rows[1].Text.Contains("2 Burn"), "Gains and losses never net together");
        journal.Add(new LogFact { Kind = "loss", Target = "Alex", TargetId = 1, Effect = "Burn", EffectId = "burn", Amount = 0, Category = LogCategory.Effects });
        Check(journal.Flush().Single().Text == "Alex lost Burn.", "Complete removal omits zero stacks");
        journal.Add(new LogFact { Kind = "gain", Target = "Alex", TargetId = 1, Effect = "Burn", EffectId = "burn", Amount = 5, Category = LogCategory.Effects });
        journal.Add(new LogFact { Kind = "loss", Target = "Alex", TargetId = 1, Effect = "Burn", EffectId = "burn", Amount = 4, Category = LogCategory.Effects });
        journal.Add(new LogFact { Kind = "gain", Target = "Alex", TargetId = 1, Effect = "Burn", EffectId = "burn", Amount = 2, Category = LogCategory.Effects });
        rows = journal.Flush();
        Check(rows.Count == 3 && rows[0].Text.Contains("5 Burn") && rows[1].Text.Contains("4 Burn") && rows[2].Text.Contains("2 Burn"), "Opposing status changes are chronological barriers");

        foreach (int id in new[] { 2, 3, 4 }) journal.Add(new LogFact { Kind = "death", Target = "Enemy " + id, TargetId = id, Category = LogCategory.Combat });
        Check(journal.Flush().Single().Text == "Enemy 2, Enemy 3, and Enemy 4 died.", "Deaths group completely");
        journal.Add(new LogFact { Kind = "heal", SourceId = 1, Target = "Alex", Amount = 6, EffectId = "potion", Category = LogCategory.Combat });
        journal.AddConsumable(new LogFact { Kind = "use", SourceId = 1, Source = "Alex", Effect = "Potion", EffectId = "potion", Category = LogCategory.Actions });
        rows = journal.Flush();
        Check(rows[0].Text == "Alex used Potion." && rows[1].Text == "Alex healed for 6.", "Native consumption reordered ahead of its effects");
        journal.Add(new LogFact { Kind = "shield", SourceId = 1, Target = "Alex", Amount = 8, Category = LogCategory.Combat });
        journal.AddConsumable(new LogFact { Kind = "use", SourceId = 1, Source = "Alex", Effect = "Shield potion", EffectId = "shield-potion", Category = LogCategory.Actions });
        rows = journal.Flush();
        Check(rows[0].Text == "Alex used Shield potion." && rows[1].Text == "Alex gained 8 shield.", "Consumption precedes shield effects without effect metadata");
        journal.Add(Hit(2, "Enemy 1", 5)); journal.Flush(); journal.Add(Hit(2, "Enemy 1", 5)); journal.Flush();
        Check(journal.Entries.Skip(journal.Entries.Count - 2).All(e => e.Text.Contains("5 damage")), "Action boundaries prevent merging separate casts");
        long previous = journal.Entries.Last().Id;
        for (int i = 0; i < EventJournal.Capacity + 5; i++) { journal.Add(Hit(2, "Enemy 1", 1)); journal.Flush(); }
        Check(journal.Entries.Count == EventJournal.Capacity, "Session history bounded");
        Check(journal.Entries.First().Id > previous && journal.Entries.Select(e => e.Id).Distinct().Count() == EventJournal.Capacity, "Stable monotonic entry identities after pruning");

        // Reproduce the player's Stitch transcript, including different health removed by lethal hits.
        var stitch = new EventJournal();
        stitch.Add(new LogFact { Kind = "use", Source = "FlatArther", Effect = "Stitch", Category = LogCategory.Actions });
        var jabber1 = Hit(2, "Inkling Jabber 1", 70); jabber1.Source = "FlatArther"; jabber1.DamageType = "Magic Binding"; jabber1.HealthLoss = 18;
        var jabber2 = Hit(3, "Inkling Jabber 2", 70); jabber2.Source = "FlatArther"; jabber2.DamageType = "Magic Binding"; jabber2.HealthLoss = 25;
        stitch.Add(jabber1); stitch.Add(jabber2);
        stitch.Add(new LogFact { Kind = "death", TargetId = 2, Target = "Inkling Jabber 1", Category = LogCategory.Combat });
        stitch.Add(new LogFact { Kind = "death", TargetId = 3, Target = "Inkling Jabber 2", Category = LogCategory.Combat });
        stitch.Add(Status("loss", 2, "Inkling Jabber 1", "Threaded", 0));
        stitch.Add(Status("loss", 3, "Inkling Jabber 2", "Threaded", 0));
        stitch.Add(Status("loss", 1, "FlatArther", "Controlled Weaving", 0));
        stitch.Add(Status("gain", 1, "FlatArther", "Controlled Weaving", 1));
        stitch.Add(new LogFact { Kind = "will", Target = "FlatArther", Amount = 4, Category = LogCategory.Combat });
        stitch.Add(Status("loss", 1, "FlatArther", "Controlled Weaving", 0));
        stitch.Add(new LogFact { Kind = "heal", Target = "FlatArther", Amount = 2, Category = LogCategory.Combat });
        rows = stitch.Flush();
        var expected = new[] {
            "FlatArther used Stitch.",
            "FlatArther dealt 70 Magic Binding damage to Inkling Jabber 1 and Inkling Jabber 2.",
            "Inkling Jabber 1 and Inkling Jabber 2 died.",
            "Inkling Jabber 1 and Inkling Jabber 2 lost Threaded.",
            "FlatArther lost Controlled Weaving.",
            "FlatArther gained 1 Controlled Weaving.",
            "FlatArther gained 4 Will.",
            "FlatArther lost Controlled Weaving.",
            "FlatArther healed for 2." };
        Check(rows.Select(e => e.Text).SequenceEqual(expected), "Exact player Stitch transcript uses natural past-tense sentences and correct grouping");
        Check(rows.All(e => !e.Text.Contains('\n')), "Short messages have no newline concatenation");
        var statusJournal = new EventJournal();
        LogFact Outcome(string kind, int target, string name, int amount = 0, params int[] reads)
            => new LogFact { Kind = kind, TargetId = target, Target = name, Amount = amount,
                ReadUnits = reads, Category = LogCategory.Combat };
        var independent = new EventJournal();
        void Batch(string kind, int id, string name, int amount = 0, string position = null, string cast = "cast", int source = 1)
        {
            var fact = Outcome(kind, id, name, amount, source);
            fact.Source = "Boss"; fact.SourceId = source; fact.Resolution = cast;
            if (position != null)
            {
                fact.Kind = "outcome";
                fact.Outcome = new CombatOutcome { Kind = kind, Position = position };
            }
            independent.Add(fact);
        }
        Batch("heal", 2, "Hamada", 8); Batch("heal", 3, "FlatArther", 20); Batch("heal", 2, "Hamada", 12);
        Check(independent.Flush().Single().Text == "Hamada and FlatArther healed for 20.", "Total first, then group equal heals");
        Batch("heal", 2, "Hamada", 20); Batch("heal", 3, "FlatArther", 30); Batch("heal", 4, "Sam", 15);
        Check(independent.Flush().Single().Text == "Hamada healed for 20, FlatArther for 30, and Sam for 15.",
            "Different amounts share one healing verb");
        Batch("heal", 2, "Hamada", 8); independent.Add(Hit(2, "Hamada", 3)); Batch("heal", 2, "Hamada", 12);
        Check(independent.Flush().Count == 3, "Damage separates healing");
        Batch("heal", 2, "Hamada", 8); Batch("heal", 2, "Hamada", 12, source: 3);
        Batch("heal", 2, "Hamada", 12, cast: "another", source: 3);
        Check(independent.Flush().Count == 3, "Healing requires the same source and cast");
        Batch("dodge", 2, "Hamada"); Batch("dodge", 3, "FlatArther");
        Check(independent.Flush().Single().Text == "Hamada and FlatArther dodged Boss's attack.", "Shared dodge");
        Batch("dodge", 2, "Hamada"); Batch("dodge", 2, "Hamada"); Batch("dodge", 3, "Sam");
        Check(independent.Flush().Single().Text == "Hamada dodged 2 attacks from Boss and Sam dodged Boss's attack.", "Dodge counts per recipient");
        Batch("no_longer_immune", 2, "A");
        independent.Add(new LogFact { Kind = "order_barrier", TargetId = 3, ScopedBarrier = true, ReadUnits = Array.Empty<int>() });
        Batch("no_longer_immune", 3, "B");
        Check(independent.Flush().Single().Text == "A and B lost invulnerable.", "Grouped native immunity losses");
        Batch("push", 2, "A", position: "3 north"); Batch("push", 3, "B", position: "3 north");
        Batch("push", 4, "C", position: "2 east");
        Check(independent.Flush().Single().Text == "A and B were pushed 3 north and C was pushed 2 east.", "Push by position");
        Batch("pull", 2, "A", position: "3 north"); Batch("pull", 3, "B", position: "3 north");
        Check(independent.Flush().Single().Text == "A and B were pulled 3 north.", "Plural pull");
        Batch("teleport", 2, "A", position: "N 2"); Batch("teleport", 3, "B", position: "E 4");
        Batch("teleport", 2, "A", position: "W 1");
        Check(independent.Flush().Select(e => e.Text).SequenceEqual(new[] {
            "A teleported N 2 and B teleported E 4.", "A teleported W 1." }), "Distinct teleport directions and successive moves");
        LogFact CausedHit(int target, int amount, string effect, string cause, params int[] reads)
        {
            var fact = Hit(target, "Unit " + target, amount, effect);
            fact.Cause = cause; fact.AdditiveDamage = true; fact.ReadUnits = reads;
            return fact;
        }
        var causal = new EventJournal();
        for (int target = 2; target <= 4; target++)
        {
            causal.Add(CausedHit(target, 100, "binding", "cast", 1));
            causal.Add(CausedHit(9, 100, "transfer", "cast/transfer", 1, target, 9));
            causal.Add(CausedHit(target, 50, "onhit", "cast/onhit", 1, target));
            var loss = Status("loss", target, "Unit " + target, "On-hit status", 1); loss.Cause = "cast/onhit";
            causal.Add(loss);
            causal.Add(CausedHit(9, 50, "transfer", "cast/onhit/transfer", 1, target, 9));
        }
        rows = causal.Flush();
        Check(rows.Count == 5 && rows[1].Text.Contains("300 damage") && rows[4].Text.Contains("150 damage")
            && rows[2].Text.Contains("Unit 2, Unit 3, and Unit 4") && rows[3].Text.Contains("Unit 2, Unit 3, and Unit 4"),
            "Generic causal branches group shared-target additive damage without mixing triggers");
        foreach (string boundary in new[] { "order_barrier", "immune", "no_longer_immune", "death", "heal", "gain", "shield" })
        {
            causal.Add(CausedHit(9, 100, "transfer", "cast/transfer", 1, 2, 9));
            causal.Add(CausedHit(9, 50, "transfer", "cast/onhit/transfer", 1, 2, 9));
            var fact = Outcome(boundary, 9, "Unit 9", 1); fact.Effect = "Changed"; fact.EffectId = "changed";
            causal.Add(fact);
            causal.Add(CausedHit(9, 100, "transfer", "cast/transfer", 1, 3, 9));
            rows = causal.Flush();
            Check(rows.Count == (boundary == "order_barrier" ? 3 : 4)
                && rows[0].Text.Contains("100 damage") && rows.Last().Text.Contains("100 damage"),
                "Causal regrouping respects intervening " + boundary);
        }
        causal.Add(CausedHit(9, 100, "transfer", "cast/transfer", 1, 2, 9));
        var absorbed = CausedHit(9, 50, "transfer", "cast/onhit/transfer", 1, 2, 9);
        absorbed.AdditiveDamage = false; absorbed.ShieldLoss = 50;
        causal.Add(absorbed);
        causal.Add(CausedHit(9, 100, "transfer", "cast/transfer", 1, 3, 9));
        Check(causal.Flush().Count == 3, "Shield absorption cannot be reordered as additive health damage");
        causal.Add(CausedHit(9, 100, "transfer", "cast1/transfer", 1, 2, 9));
        causal.Add(CausedHit(9, 50, "transfer", "cast1/onhit/transfer", 1, 2, 9));
        causal.Add(CausedHit(9, 100, "transfer", "cast2/transfer", 1, 3, 9));
        Check(causal.Flush().Count == 3, "Different initiating actions never share a transfer group");
        causal.Add(CausedHit(9, 100, "binding", "cast", 1, 9));
        causal.Add(CausedHit(9, 50, "transfer", "cast/transfer", 1, 9));
        causal.Add(CausedHit(9, 100, "binding", "cast", 1, 9));
        Check(causal.Flush().Count == 3, "A child effect cannot move ahead of or behind its same-target parent hits");
        causal.Add(CausedHit(9, 100, "transfer", "cast/transfer", 1, 2, 9));
        var capped = CausedHit(9, 39, "transfer", "cast/onhit/transfer", 1, 2, 9); capped.AdditiveDamage = false;
        causal.Add(capped);
        causal.Add(CausedHit(9, 100, "transfer", "cast/transfer", 1, 3, 9));
        Check(causal.Flush().Count == 3, "HP-limited damage is not treated as freely additive");
        causal.Add(CausedHit(9, 100, "transfer", "cast/transfer", 1, 2, 9));
        causal.Add(CausedHit(9, 50, "transfer", "cast/onhit/transfer", 1, 2, 9));
        var rewarded = Status("gain", 1, "Alex", "Kill reward", 1); rewarded.Cause = "cast/onkill";
        causal.Add(rewarded);
        causal.Add(CausedHit(9, 100, "transfer", "cast/transfer", 1, 3, 9));
        Check(causal.Flush().Count == 4, "A caster reward still blocks later damage even when shared-target damage could otherwise commute");
        independent.Add(Hit(2, "Jabber 1", 150, "Flurry"));
        independent.Add(Outcome("death", 2, "Jabber 1"));
        independent.Add(Hit(3, "Jabber 2", 150, "Flurry"));
        independent.Add(Outcome("death", 3, "Jabber 2"));
        rows = independent.Flush();
        Check(rows.Select(e => e.Text).SequenceEqual(new[] {
            "Alex dealt 150 damage to Jabber 1 and Jabber 2.", "Jabber 1 and Jabber 2 died." }),
            "Independent Flurry target chains group damage and deaths with no death-specific exception");
        independent.Add(Hit(2, "Enemy 1", 10));
        independent.Add(Outcome("immune", 2, "Enemy 1"));
        independent.Add(Hit(3, "Enemy 2", 10));
        independent.Add(Outcome("immune", 3, "Enemy 2"));
        rows = independent.Flush();
        Check(rows.Count == 2 && rows[0].Text.Contains("Enemy 1 and Enemy 2")
            && rows[1].Text == "Enemy 1 and Enemy 2 gained invulnerable.", "Immunity groups after independent damage");
        independent.Add(Hit(2, "Enemy 1", 10));
        independent.Add(Hit(2, "Enemy 1", 5, "Frostbite"));
        independent.Add(Hit(3, "Enemy 2", 10));
        independent.Add(Hit(3, "Enemy 2", 5, "Frostbite"));
        rows = independent.Flush();
        Check(rows.Count == 2 && rows[0].Text.Contains("10 damage to Enemy 1 and Enemy 2")
            && rows[1].Text.Contains("5 damage to Enemy 1 and Enemy 2"), "Independent binding/on-hit chains group by effect without reversing target dependencies");
        independent.Add(Outcome("shield", 1, "Alex", 1));
        independent.Add(Outcome("shield", 1, "Alex", 1));
        independent.Add(Outcome("shield", 1, "Alex", 1));
        Check(independent.Flush().Single().Text == "Alex gained 3 shield.", "Consecutive shield procs sum rather than repeating identical entries");
        independent.Add(Outcome("shield", 1, "Alex", 1));
        var incoming = Hit(1, "Alex", 1); incoming.SourceId = 9; incoming.Source = "Enemy"; incoming.ReadUnits = new[] { 9 };
        independent.Add(incoming);
        independent.Add(Outcome("shield", 1, "Alex", 1));
        Check(independent.Flush().Count == 3, "An intervening hit prevents shield gains merging across shield consumption");
        independent.Add(Hit(2, "Enemy 1", 10));
        independent.Add(Outcome("death", 2, "Enemy 1"));
        independent.Add(Status("gain", 1, "Alex", "Bounty reward", 1));
        independent.Add(Hit(3, "Enemy 2", 20));
        Check(independent.Flush().Count == 4, "An on-kill caster reward prevents later damage moving ahead of that reward");
        // Exercise the scheduling invariant across every ordering of multiple independent
        // chains, cross-unit reactions and unknown-context fences. Every conflicting pair
        // must remain ordered, even if a different compatible event is ready first.
        var model = new[] { Hit(2, "A", 10), Hit(3, "B", 10), Outcome("death", 2, "A"),
            Outcome("shield", 1, "Alex", 1, 2), Hit(3, "B", 5, "Frostbite"),
            new LogFact { Kind = "notification", Effect = "Fence" } };
        int simulations = 0;
        void Permute(int start)
        {
            if (start == model.Length)
            {
                var pending = model.ToList(); var positions = new System.Collections.Generic.Dictionary<LogFact, int>();
                int groupIndex = 0;
                while (pending.Count > 0)
                {
                    var first = pending[0];
                    var group = EventOrder.Select(pending, f => f.Kind == first.Kind && f.EffectId == first.EffectId);
                    if (group.Count == 0) throw new Exception("Dependency scheduler stalled");
                    foreach (var fact in group) { positions.Add(fact, groupIndex); pending.Remove(fact); }
                    groupIndex++;
                }
                for (int left = 0; left < model.Length; left++)
                    for (int right = left + 1; right < model.Length; right++)
                        if (EventOrder.Depends(model[left], model[right]) && positions[model[left]] > positions[model[right]])
                            throw new Exception("A simulation reversed a dependency");
                simulations++;
                return;
            }
            for (int index = start; index < model.Length; index++)
            {
                var temp = model[start]; model[start] = model[index]; model[index] = temp;
                Permute(start + 1);
                temp = model[start]; model[start] = model[index]; model[index] = temp;
            }
        }
        Permute(0);
        Check(simulations == 720, "All 720 simulated interleavings preserve dependencies and conserve every fact");
        independent.Add(Status("gain", 2, "A", "Burn", 1));
        independent.Add(Status("gain", 4, "C", "Burn", 1));
        var dependentStatus = Status("gain", 2, "A", "Spiked", 1); dependentStatus.ReadUnits = new[] { 4 };
        independent.Add(dependentStatus);
        independent.Add(Status("gain", 3, "B", "Burn", 1));
        independent.Add(Status("gain", 3, "B", "Spiked", 1));
        rows = independent.Flush();
        Check(rows.Select(e => e.Text).SequenceEqual(new[] { "A gained 1 Burn.", "C gained 1 Burn.",
            "A gained 1 Spiked.", "B gained 1 Burn and 1 Spiked." }),
            "Dependency pruning cannot attach an incomplete subject to another subject's full status set");
        var ordered = new EventJournal();
        ordered.Add(Hit(2, "Tentacle", 219));
        var transfer1 = Hit(3, "Boss", 219, "Leviathan"); transfer1.ReadUnits = new[] { 1, 2 };
        ordered.Add(transfer1);
        ordered.Add(Hit(2, "Tentacle", 177, "Frostbite"));
        var transfer2 = Hit(3, "Boss", 177, "Leviathan"); transfer2.ReadUnits = new[] { 1, 2 };
        ordered.Add(transfer2);
        rows = ordered.Flush();
        Check(rows.Select(e => e.Text).SequenceEqual(new[] {
            "Alex dealt 219 damage to Tentacle.", "Alex dealt 219 damage to Boss.",
            "Alex dealt 177 damage to Tentacle.", "Alex dealt 177 damage to Boss." }),
            "Transferred damage cannot jump ahead of the intervening on-hit effect");
        ordered.Add(Hit(2, "Enemy 1", 5));
        ordered.Add(new LogFact { Kind = "heal", Target = "Alex", Amount = 2 });
        ordered.Add(Hit(2, "Enemy 1", 7));
        Check(ordered.Flush().Count == 3, "Damage cannot aggregate across healing");
        ordered.Add(Hit(2, "Enemy 1", 5));
        ordered.Add(Status("gain", 2, "Enemy 1", "Marked", 1));
        ordered.Add(Hit(2, "Enemy 1", 10));
        Check(ordered.Flush().Count == 3, "A target's status change separates its earlier and later hits");
        for (int dummy = 1; dummy <= 3; dummy++)
        {
            ordered.Add(Status("loss", dummy, "Dummy " + dummy, "Stunned", 0));
            ordered.Add(Status("gain", dummy, "Dummy " + dummy, "Stunned", 1));
        }
        rows = ordered.Flush();
        Check(rows.Select(e => e.Text).SequenceEqual(new[] {
            "Dummy 1, Dummy 2, and Dummy 3 lost Stunned.",
            "Dummy 1, Dummy 2, and Dummy 3 gained 1 Stunned." }),
            "Per-dummy loss/reapplication groups across other dummies without netting Stunned");
        for (int dummy = 6; dummy >= 3; dummy--)
        {
            var removed = Status("loss", dummy, "Dummy " + dummy, "Stunned", 0);
            removed.Cause = "turn/expiry-" + dummy;
            removed.ReadUnits = new[] { dummy };
            ordered.Add(removed);
            ordered.Add(new LogFact { Kind = "order_barrier", TargetId = dummy,
                ReadUnits = Array.Empty<int>(), ScopedBarrier = true });
            var applied = Status("gain", dummy, "Dummy " + dummy, "Stunned", 1);
            applied.Cause = "turn/reapply-" + dummy;
            applied.ReadUnits = new[] { dummy };
            ordered.Add(applied);
        }
        rows = ordered.Flush();
        Check(rows.Select(e => e.Text).SequenceEqual(new[] {
            "Dummy 6, Dummy 5, Dummy 4, and Dummy 3 lost Stunned.",
            "Dummy 6, Dummy 5, Dummy 4, and Dummy 3 gained 1 Stunned." }),
            "Per-recipient causes and native scoped bookkeeping retain grouped Stunned stages");
        foreach (string effectName in new[] { "Marked", "Dazed", "Dormant" })
        {
            foreach (string kind in new[] { "gain", "loss" })
            {
                for (int dummy = 2; dummy <= 3; dummy++)
                {
                    var status = Status(kind, dummy, "Dummy " + dummy, effectName, kind == "gain" ? 1 : 0);
                    status.Cause = "turn/proc-" + dummy;
                    ordered.Add(status);
                    ordered.Add(new LogFact { Kind = "order_barrier", TargetId = dummy,
                        ReadUnits = Array.Empty<int>(), ScopedBarrier = true });
                }
                rows = ordered.Flush();
                Check(rows.Count == 1 && rows[0].Text.StartsWith("Dummy 2 and Dummy 3 "),
                    effectName + " " + kind + " groups across independent native bookkeeping");
            }
        }
        ordered.Add(Status("gain", 2, "Dummy 2", "Marked", 1));
        ordered.Add(new LogFact { Kind = "order_barrier", TargetId = 2,
            ReadUnits = Array.Empty<int>(), ScopedBarrier = true });
        ordered.Add(Status("gain", 2, "Dummy 2", "Marked", 1));
        Check(ordered.Flush().Count == 2, "Scoped bookkeeping still separates changes on its own recipient");
        ordered.Add(Status("gain", 2, "Dummy 2", "Marked", 1));
        ordered.Add(new LogFact { Kind = "order_barrier", TargetId = 2,
            ReadUnits = Array.Empty<int>(), ScopedBarrier = true });
        var scopedDependentStatus = Status("gain", 3, "Dummy 3", "Marked", 1);
        scopedDependentStatus.ReadUnits = new[] { 2 };
        ordered.Add(scopedDependentStatus);
        Check(ordered.Flush().Count == 2, "Status cannot cross bookkeeping of a participant its action reads");
        var firstStatusStage = Status("gain", 2, "Dummy 2", "Poison", 1);
        firstStatusStage.Cause = "cast/onhit";
        var secondStatusStage = Status("gain", 2, "Dummy 2", "Poison", 1);
        secondStatusStage.Cause = "reaction:cast/retaliation";
        ordered.Add(firstStatusStage); ordered.Add(secondStatusStage);
        Check(ordered.Flush().Count == 2, "Distinct causes on the same recipient retain separate status stages");
        void TriggeredStatus(string kind, string effect, int amount, string path)
        {
            var change = Status(kind, 4, "Ink Slapper 4", effect, amount);
            if (path == null) change.Resolution = "cast";
            else change.Cause = "cast/" + path;
            ordered.Add(change);
        }
        LogFact Bonus(int target, params int[] reads) => new LogFact { Kind = "outcome", TargetId = target,
            Target = "FlatArther", ReadUnits = reads, Outcome = new CombatOutcome {
                Kind = "stat", Amount = 10, Name = "Omni Damage", Duration = "turn" } };
        foreach (var direction in new[] { "gain", "loss" })
        {
            TriggeredStatus(direction, "Frostbite", 1, null);
            ordered.Add(Bonus(1, 1, 4));
            var shock = Status(direction, 4, "Ink Slapper 4", "Shocked", 1);
            shock.ReadUnits = new[] { 1, 4 };
            shock.Cause = "cast/shock";
            ordered.Add(shock);
            rows = ordered.Flush();
            Check(rows.Count == 2 && rows[0].Text.EndsWith("1 Frostbite and 1 Shocked.")
                && rows[1].Text == "FlatArther gained 10 Omni Damage this turn.", "Stimulate " + direction);
        }
        var resistant = Status("gain", 1, "FlatArther", "Resistant", 1);
        resistant.Resolution = "cast";
        ordered.Add(resistant);
        ordered.Add(new LogFact { Kind = "order_barrier", TargetId = 1, ScopedBarrier = true, ReadUnits = new[] { 1 } });
        ordered.Add(Bonus(1, 1));
        var droneGain = Status("gain", 1, "FlatArther", "Sentinel Drone", 1);
        droneGain.Cause = "cast/drone";
        ordered.Add(droneGain);
        ordered.Add(Status("loss", 1, "FlatArther", "Sentinel Drone", 1));
        rows = ordered.Flush();
        Check(rows.Count == 3 && rows[0].Text == "FlatArther gained 1 Resistant and 1 Sentinel Drone."
            && rows[2].Text == "FlatArther lost 1 Sentinel Drone.", "Self buffs group before actual stack use");
        foreach (int recipient in new[] { 1, 3 })
        {
            var direct = Hit(4, "Slapper", 247);
            direct.Cause = direct.Resolution = "cast";
            ordered.Add(direct);
            ordered.Add(Bonus(recipient, 1, 4));
            var triggered = Hit(4, "Slapper", 402, "Drone");
            triggered.Cause = "cast/drone";
            triggered.Resolution = "cast";
            ordered.Add(triggered);
            Check(ordered.Flush().Count == (recipient == 1 ? 3 : 2), "Only an uninvolved ally's bonus can move past damage");
        }
        TriggeredStatus("gain", "Frostbite", 3, null);
        TriggeredStatus("gain", "Shocked", 2, "shock");
        TriggeredStatus("gain", "Frostbite", 2, "drone/frost");
        TriggeredStatus("loss", "Frostbite", 1, "frost");
        TriggeredStatus("loss", "Shocked", 0, "shock");
        TriggeredStatus("loss", "Frostbite", 1, "drone/frost");
        ordered.Add(Outcome("immune", 4, "Ink Slapper 4"));
        rows = ordered.Flush();
        Check(rows.Select(e => e.Text).SequenceEqual(new[] { "Ink Slapper 4 gained 5 Frostbite and 2 Shocked.",
            "Ink Slapper 4 lost 2 Frostbite and Shocked.", "Ink Slapper 4 gained invulnerable." }),
            "Direct and triggered gains and losses combine before immunity");
        TriggeredStatus("loss", "Shocked", 0, "shock");
        TriggeredStatus("loss", "Frostbite", 7, "frost");
        Check(ordered.Flush().Single().Text == "Ink Slapper 4 lost Shocked and 7 Frostbite.", "Complete loss first");
        TriggeredStatus("loss", "Frostbite", 1, "frost");
        TriggeredStatus("loss", "Frostbite", 0, "drone/frost");
        Check(ordered.Flush().Single().Text == "Ink Slapper 4 lost Frostbite.", "Final removal supersedes partial loss");
        ordered.Add(Status("loss", 6, "Dummy 6", "Stunned", 0));
        ordered.Add(Status("gain", 6, "Dummy 6", "Stunned", 1));
        ordered.Add(Status("loss", 5, "Dummy 5", "Stunned", 0));
        ordered.Add(Status("gain", 5, "Dummy 5", "Stunned", 1));
        ordered.Add(Status("loss", 4, "Dummy 4", "Marked", 0));
        ordered.Add(Status("loss", 4, "Dummy 4", "Stunned", 0));
        ordered.Add(Status("gain", 4, "Dummy 4", "Stunned", 1));
        ordered.Add(Status("loss", 3, "Dummy 3", "Stunned", 0));
        ordered.Add(Status("gain", 3, "Dummy 3", "Stunned", 1));
        rows = ordered.Flush();
        Check(rows.Any(e => e.Text == "Dummy 6, Dummy 5, and Dummy 3 lost Stunned.")
            && rows.Any(e => e.Text == "Dummy 4 lost Marked and Stunned."),
            "An extra Marked loss preserves accurate effect sets without splitting other dummies");
        LogFact Counter(string kind, int before, int after)
        {
            var fact = Status(kind, 1, "FlatArther", "Thread Count", kind == "loss" && after == 0 ? 0 : Math.Abs(after - before));
            fact.Counter = true; fact.PreviousStacks = before; fact.NewStacks = after;
            return fact;
        }
        ordered.Add(Counter("loss", 3, 0)); ordered.Add(Counter("gain", 0, 3));
        Check(ordered.Flush().Count == 0, "Unchanged counter refresh is silent and absent from history");
        ordered.Add(Counter("loss", 3, 0)); ordered.Add(Counter("gain", 0, 4));
        Check(ordered.Flush().Single().Text == "FlatArther gained 1 Thread Count.", "Counter refresh reports only the gained stack");
        ordered.Add(Counter("loss", 3, 0)); ordered.Add(Counter("gain", 0, 2));
        Check(ordered.Flush().Single().Text == "FlatArther lost 1 Thread Count.", "Counter refresh reports only the lost stack");
        ordered.Add(Counter("loss", 3, 0));
        Check(ordered.Flush().Single().Text == "FlatArther lost Thread Count.", "Complete counter removal retains existing wording");
        ordered.Add(Counter("loss", 4, 3)); ordered.Add(Counter("gain", 3, 4));
        Check(ordered.Flush().Count == 2, "Ordinary partial counter consumption and gain remain separate");
        ordered.Add(new LogFact { Kind = "immune", Target = "Enemy 1", Category = LogCategory.Combat });
        ordered.Add(Hit(2, "Enemy 1", 10));
        ordered.Add(new LogFact { Kind = "no_longer_immune", Target = "Enemy 1", Category = LogCategory.Combat });
        rows = ordered.Flush();
        Check(rows[0].Text == "Enemy 1 gained invulnerable." && rows[2].Text == "Enemy 1 lost invulnerable.",
            "Immunity transitions use the requested wording in event order");
        ordered.Add(Hit(2, "Boss", 0, "Frostbite"));
        var dodged = Hit(2, "Boss", 0); dodged.Kind = "dodge"; ordered.Add(dodged);
        var shieldOnly = Hit(2, "Boss", 0); shieldOnly.ShieldLoss = 3; ordered.Add(shieldOnly);
        rows = ordered.Flush();
        Check(rows.Count == 2 && rows[0].Text.Contains("dodged") && rows[1].Text.Contains("3"),
            "Only zero hits without shield or health loss disappear");
        const string bossName = "Argolath, Terror of the Inky Depths";
        LogFact PhaseStatus(string kind, string name)
        {
            var f = Status(kind, 9, bossName, name, kind == "loss" ? 0 : 1);
            f.Resolution = "stimulate";
            f.ReadUnits = new[] { 1, 9 };
            f.StartsBossPhase = name == "Phase Shift";
            return f;
        }
        ordered.Add(new LogFact { Kind = "use", Source = "FlatArther", Target = "FlatArther", Effect = "Stimulate" });
        var bindingHit = Hit(9, bossName, 277);
        bindingHit.Source = "FlatArther"; bindingHit.DamageType = "Physical Binding";
        bindingHit.Cause = bindingHit.Resolution = "stimulate";
        ordered.Add(bindingHit);
        ordered.Add(PhaseStatus("gain", "Frostbite"));
        ordered.Add(PhaseStatus("gain", "Shocked"));
        ordered.Add(PhaseStatus("loss", "Frostbite"));
        ordered.Add(new LogFact { Kind = "order_barrier", TargetId = 9, ScopedBarrier = true, ReadUnits = Array.Empty<int>() });
        ordered.Add(new LogFact { Kind = "immune", TargetId = 9, Target = bossName, ReadUnits = new[] { 9 } });
        ordered.Add(PhaseStatus("gain", "Phase Shift"));
        var droneHit = Hit(9, bossName, 113, "Sentinel Drone");
        droneHit.Source = droneHit.Effect = "Sentinel Drone"; droneHit.DamageType = "Physical";
        droneHit.Cause = "stimulate/drone"; droneHit.Resolution = "stimulate";
        ordered.Add(droneHit);
        ordered.Add(PhaseStatus("loss", "Shocked"));
        ordered.Add(Hit(9, bossName, 0, "Frostbite"));
        ordered.Add(Charge(1, "FlatArther", "Stimulate"));
        rows = ordered.Flush();
        Check(rows.Select(r => r.Text).SequenceEqual(new[] {
            "FlatArther used Stimulate.",
            "FlatArther dealt 277 Physical Binding damage and 113 Physical Sentinel Drone damage to " + bossName + ".",
            bossName + " gained 1 Frostbite and 1 Shocked.",
            bossName + " lost Frostbite and Shocked.",
            bossName + " gained 1 Phase Shift.",
            "Stimulate gained critical charge." }), "Phase threshold: " + string.Join(" | ", rows.Select(r => r.Text)));
        ordered.Add(new LogFact { Kind = "immune", TargetId = 3, Target = "Slapper", ReadUnits = new[] { 3 } });
        ordered.Add(PhaseStatus("gain", "Phase Shift"));
        var nextCast = Hit(9, bossName, 40); nextCast.Resolution = "next cast"; ordered.Add(nextCast);
        rows = ordered.Flush();
        Check(rows.Count == 3 && rows[0].Text.Contains("invulnerable") && rows[1].Text.Contains("Phase Shift")
            && rows[2].Text.Contains("40 damage"), "Other units and later casts keep their order");
        statusJournal.Add(Status("gain", 1, "Alex", "Burn", 5)); statusJournal.Add(Status("gain", 2, "Sam", "Burn", 5));
        Check(statusJournal.Flush().Single().Text == "Alex and Sam gained 5 Burn.", "Shared status gains preserve the amount per subject");
        statusJournal.Add(Status("gain", 1, "Alex", "Burn", 5)); statusJournal.Add(Status("gain", 2, "Sam", "Burn", 4));
        Check(statusJournal.Flush().Count == 2, "Different stack amounts stay separate across subjects");
        statusJournal.Add(Status("gain", 1, "Alex", "Burn", 5)); statusJournal.Add(Status("gain", 1, "Alex", "Frostbite", 4));
        statusJournal.Add(Status("gain", 2, "Sam", "Frostbite", 4)); statusJournal.Add(Status("gain", 2, "Sam", "Burn", 5));
        Check(statusJournal.Flush().Single().Text == "Alex and Sam gained 5 Burn and 4 Frostbite.", "Matching effect sets group without doubling stacks");
        statusJournal.Add(new LogFact { Kind = "upgrade", Source = "Alex", Effect = "Stitch", OtherEffect = "Augment", Category = LogCategory.Items });
        statusJournal.Add(new LogFact { Kind = "ascend", Source = "Alex", Effect = "Stitch", OtherEffect = "Ascended Stitch", Category = LogCategory.Items });
        rows = statusJournal.Flush();
        Check(rows[0].Text == "Alex upgraded Stitch with Augment." && rows[1].Text == "Alex ascended Stitch to Ascended Stitch.", "Upgrade and ascension values form single sentences");
        var critical = Hit(2, "Enemy 1", 8, critical: true); critical.DamageType = "Magic Binding";
        statusJournal.Add(critical);
        Check(statusJournal.Flush().Single().Text == "Alex dealt 8 critical Magic Binding damage to Enemy 1.", "Critical type and amount spacing");

        // Audit every emitted event kind, including non-combat equipment notifications.
        var cases = new (LogFact Fact, string Expected)[] {
            (new LogFact { Kind = "use", Source = "Alex", Effect = "Stitch", Category = LogCategory.Actions }, "Alex used Stitch."),
            (new LogFact { Kind = "use", Source = "Alex", Effect = "Potion", Category = LogCategory.Actions }, "Alex used Potion."),
            (Hit(2, "Enemy 1", 12), "Alex dealt 12 damage to Enemy 1."),
            (Hit(2, "Enemy 1", 12, critical: true), "Alex dealt 12 critical damage to Enemy 1."),
            (new LogFact { Kind = "dodge", Target = "Alex", Source = "Enemy 1", Category = LogCategory.Combat }, "Alex dodged Enemy 1's attack."),
            (new LogFact { Kind = "heal", Target = "Alex", Amount = 6, Category = LogCategory.Combat }, "Alex healed for 6."),
            (new LogFact { Kind = "shield", Target = "Alex", Amount = 8, Category = LogCategory.Combat }, "Alex gained 8 shield."),
            (Status("gain", 1, "Alex", "Burn", 5), "Alex gained 5 Burn."),
            (Status("loss", 1, "Alex", "Burn", 2), "Alex lost 2 Burn."),
            (Status("loss", 1, "Alex", "Burn", 0), "Alex lost Burn."),
            (new LogFact { Kind = "death", Target = "Enemy 1", TargetId = 2, Category = LogCategory.Combat }, "Enemy 1 died."),
            (new LogFact { Kind = "will", Target = "Alex", Amount = 4, Category = LogCategory.Combat }, "Alex gained 4 Will."),
            (new LogFact { Kind = "draft_binding", Source = "Alex", Effect = "Stitch", Category = LogCategory.Items }, "Alex chose binding Stitch."),
            (new LogFact { Kind = "upgrade", Source = "Alex", Effect = "Stitch", OtherEffect = "Augment", Category = LogCategory.Items }, "Alex upgraded Stitch with Augment."),
            (new LogFact { Kind = "ascend", Source = "Alex", Effect = "Stitch", OtherEffect = "Ascended Stitch", Category = LogCategory.Items }, "Alex ascended Stitch to Ascended Stitch."),
            (new LogFact { Kind = "draft_vestige", Source = "Alex", Effect = "Test Vestige", Category = LogCategory.Items }, "Alex chose vestige Test Vestige."),
            (new LogFact { Kind = "pickup", Source = "Alex", Effect = "Test Vestige", Category = LogCategory.Items }, "Alex picked up vestige Test Vestige."),
            (new LogFact { Kind = "drop", Source = "Alex", Effect = "Test Vestige", Category = LogCategory.Items }, "Alex dropped vestige Test Vestige."),
            (new LogFact { Kind = "pickup_consumable", Source = "Alex", Effect = "Healing Potion", Category = LogCategory.Items }, "Alex picked up consumable Healing Potion."),
            (new LogFact { Kind = "drop_consumable", Source = "Sam", Effect = "Healing Potion", Category = LogCategory.Items }, "Sam dropped consumable Healing Potion.")
        };
        foreach (var test in cases)
        {
            var audit = new EventJournal(); audit.Add(test.Fact);
            var text = audit.Flush().Single().Text;
            Check(text == test.Expected, "All-event sentence audit: " + test.Fact.Kind);
            Check(!text.Contains('\n') && !text.Contains("  ") && !text.Contains('{'), "No line breaks, doubled spaces or unresolved variables: " + test.Fact.Kind);
        }
        var listAudit = new EventJournal();
        var resources = new EventJournal();
        resources.Add(new LogFact { Kind = "currency_gain", Target = "Alex", CurrencyAmount = 3000000000L,
            Balance = 3000000050L, Effect = "Kwillings", Category = LogCategory.Currency, People = LogPeople.Self });
        resources.Add(new LogFact { Kind = "currency_loss", Target = "Alex", CurrencyAmount = 50,
            Balance = 3000000000L, Effect = "Kwillings", Category = LogCategory.Currency, People = LogPeople.Self });
        resources.Add(new LogFact { Kind = "currency_gain", Target = "Alex", CurrencyAmount = 2,
            Balance = 4, Effect = "Glyphs", Category = LogCategory.Currency, People = LogPeople.Self });
        rows = resources.Flush();
        Check(rows.Select(e => e.Text).SequenceEqual(new[] { "Alex gained 3000000000 Kwillings. Balance: 3000000050.",
            "Alex lost 50 Kwillings. Balance: 3000000000.", "Alex gained 2 Glyphs. Balance: 4." }),
            "Currency gains, losses and long balances preserve order without netting");
        Check(rows.All(e => e.Category == LogCategory.Currency && e.People == LogPeople.Self), "Resources retain category and participant filters");
        Check(resources.Flush().Count == 0, "Resource events cannot replay on another flush");
        resources.Add(Money("Kwillings", 3000000000L, 3000000050L));
        resources.Add(Money("Glyphs", 2, 4));
        resources.Add(Money("Kwillings", 25, 3000000075L));
        var currencyReward = resources.Flush().Single();
        Check(currencyReward.Text == "Alex gained 3000000025 Kwillings and 2 Glyphs. Balance: 3000000075 Kwillings and 4 Glyphs.",
            "Reward gains share one entry with long totals and the final balance of each currency");
        Check(currencyReward.Category == LogCategory.Currency && currencyReward.People == LogPeople.Self,
            "Combined currency reward retains output filters");
        Check(resources.Flush().Count == 0, "Combined currency gains cannot replay");
        resources.Add(Money("Glyphs", 1, 5)); resources.Add(Money("Glyphs", 2, 7));
        Check(resources.Flush().Single().Text == "Alex gained 3 Glyphs. Balance: 7.", "Repeated gains of one currency sum");
        resources.Add(Money("Glyphs", 1, 8)); resources.Add(Money("Kwillings", 5, 20, 2));
        resources.Add(Money("Kwillings", 10, 3000000085L));
        rows = resources.Flush();
        Check(rows.Count == 2 && rows[0].Text.Contains("1 Glyphs and 10 Kwillings")
            && rows[1].Text.StartsWith("Sam gained") && rows[1].People == LogPeople.Allies,
            "Alternating players share one reward entry per recipient and retain participant filters");
        resources.Add(Money("Glyphs", 1, 9));
        resources.Add(new LogFact { Kind = "notification", Effect = "Reward claimed", Category = LogCategory.Progression });
        resources.Add(Money("Kwillings", 10, 3000000095L));
        rows = resources.Flush();
        Check(rows.Count == 2 && rows[0].Text == "Reward claimed" && rows[1].Text.Contains("1 Glyphs and 10 Kwillings"),
            "Progression notices remain immediate without splitting the collected reward");
        resources.Add(Money("Glyphs", 1, 10)); resources.Flush();
        resources.Add(Money("Kwillings", 10, 3000000105L));
        Check(resources.Flush().Single().Text == "Alex gained 10 Kwillings. Balance: 3000000105.",
            "Explicit reward completion starts a separate currency summary");
        var coopRewards = new EventJournal();
        for (int index = 1; index <= 3; index++)
        {
            coopRewards.Add(Money("Kwillings", 10, index * 10));
            coopRewards.Add(Money("Kwillings", 20, index * 20, 2));
            coopRewards.Add(new LogFact { Kind = "notification", Effect = "Quest progress " + index, Category = LogCategory.Progression });
            coopRewards.Add(Money("Glyphs", 2, index * 2));
            Check(coopRewards.FlushImmediate().Single().Text == "Quest progress " + index,
                "Quest flush does not publish or split alternating co-op currency gains");
        }
        rows = coopRewards.Flush();
        Check(rows.Select(e => e.Text).SequenceEqual(new[] {
            "Alex gained 30 Kwillings and 6 Glyphs. Balance: 30 Kwillings and 6 Glyphs.",
            "Sam gained 60 Kwillings. Balance: 60." }), "Co-op reward burst retains sums and final balances across presentation flushes");
        Check(!coopRewards.HasCurrencyGains && coopRewards.Flush().Count == 0, "Published currency summaries are retired exactly once");
        coopRewards.Add(Money("Kwillings", 10, 10)); coopRewards.Add(Money("Kwillings", 20, 20, 2));
        coopRewards.Add(new LogFact { Kind = "currency_loss", TargetId = 1, Target = "Alex", Effect = "Kwillings", EffectId = "Kwillings",
            CurrencyAmount = 5, Balance = 5, Category = LogCategory.Currency, People = LogPeople.Self });
        rows = coopRewards.FlushImmediate();
        Check(rows.Count == 2 && rows[0].Text.Contains("gained 10") && rows[1].Text.Contains("lost 5")
            && coopRewards.HasCurrencyGains, "Spending closes only that player's gains before the loss");
        coopRewards.Add(Money("Kwillings", 2, 7)); coopRewards.Add(Money("Kwillings", 3, 23, 2));
        rows = coopRewards.Flush();
        Check(rows.Count == 2 && rows.Any(e => e.Text == "Sam gained 23 Kwillings. Balance: 23.")
            && rows.Any(e => e.Text == "Alex gained 2 Kwillings. Balance: 7."),
            "Another player's reward continues across teammate spending without netting the spender's later gains");
        var burstClock = new CurrencyBurst();
        burstClock.Gain(0, false);
        Check(!burstClock.Due(.49f) && burstClock.Due(.5f), "Currency burst completes after its own half-second quiet period");
        burstClock.Gain(.4f, true);
        Check(!burstClock.Due(.8f) && burstClock.Due(.91f), "A later gain extends the quiet period across players");
        burstClock.Gain(1.9f, true);
        Check(burstClock.Due(2f), "Continuous rewards publish at the two-second bound");
        burstClock.Gain(10f, false);
        Check(!burstClock.Due(10.1f), "New reward burst resets the previous collection deadline");
        for (int id = 1; id <= 3; id++) listAudit.Add(Status("loss", id, "Enemy " + id, "Threaded", 0));
        Check(listAudit.Flush().Single().Text == "Enemy 1, Enemy 2, and Enemy 3 lost Threaded.", "Three-subject status list uses natural conjunction");
        listAudit.Add(Status("gain", 1, "Alex", "Burn", 5)); listAudit.Add(Status("gain", 1, "Alex", "Frostbite", 4));
        listAudit.Add(Status("gain", 1, "Alex", "Threaded", 1));
        Check(listAudit.Flush().Single().Text == "Alex gained 5 Burn, 4 Frostbite, and 1 Threaded.", "Three-effect status list uses natural conjunction");
        var notifications = new EventJournal();
        notifications.Add(new LogFact { Kind = "notification", Effect = "Level up", Category = LogCategory.Progression, People = LogPeople.Self });
        notifications.Add(new LogFact { Kind = "notification", Effect = "Find the pages\n3 / 4", Category = LogCategory.Progression, People = LogPeople.Self });
        notifications.Add(new LogFact { Kind = "notification", Effect = "Level up", Category = LogCategory.Progression, People = LogPeople.Self });
        rows = notifications.Flush();
        Check(rows.Select(e => e.Text).SequenceEqual(new[] { "Level up", "Find the pages\n3 / 4", "Level up" }),
            "Presented banners preserve text, progress counts, ordering and later repeated notifications");
        Check(rows.Select(e => e.Category).SequenceEqual(new[] { LogCategory.Progression, LogCategory.Progression, LogCategory.Progression }),
            "Notification categories survive journal collection for independent filtering");
        Check(rows.All(e => e.People == LogPeople.Self) && rows.Select(e => e.Id).Distinct().Count() == 3,
            "Passive notifications retain self eligibility and individual stable history IDs");
        notifications.Add(new LogFact { Kind = "notification", Effect = "Reward claimed\n100 Vault Dust", Category = LogCategory.Progression, People = LogPeople.Self });
        var reward = notifications.Flush().Single();
        Check(reward.Text == "Reward claimed\n100 Vault Dust" && reward.Category == LogCategory.Progression
            && reward.People == LogPeople.Self, "Timed rewards preserve title and description under Progression");
        Check(notifications.Flush().Count == 0, "Timed reward entries do not replay on later flushes");
        notifications.Add(new LogFact { Kind = "notification", Effect = "Vestige unlocked: Example vestige",
            Detail = "Vestige effect\nKeyword explanation", Category = LogCategory.Progression });
        notifications.Add(new LogFact { Kind = "notification", Effect = "Cosmetic unlocked: Example cosmetic",
            Detail = "Cosmetic description\nArtwork description", Category = LogCategory.Progression });
        rows = notifications.Flush();
        Check(rows.Count == 2 && rows[0].Detail == "Vestige effect\nKeyword explanation"
            && rows[1].Detail == "Cosmetic description\nArtwork description",
            "Unlock history retains vestige and cosmetic descriptions for Events UI rows");
        Check(rows[0].Text == "Vestige unlocked: Example vestige" && rows[1].Text == "Cosmetic unlocked: Example cosmetic",
            "Unlock automatic readouts remain short while history carries separate descriptions");
        var turns = new TurnAnnouncementState();
        Check(!turns.PlayerTurnReady("arena:5"), "Forecast waits for real turn announcement");
        Check(turns.StartPlayer("arena:5") && !turns.PlayerTurnReady("arena:5"), "Turn setup announces the number without enabling the forecast");
        Check(!turns.StartPlayer("arena:5"), "Repeated setup phase does not duplicate the turn number");
        var setupLog = new EventJournal();
        setupLog.Add(new LogFact { Kind = "notification", Effect = "Turn 5", Category = LogCategory.Combat });
        setupLog.Add(Hit(2, "Enemy 1", 50, "Smite"));
        var setupRows = setupLog.Flush();
        Check(setupRows[0].Text == "Turn 5" && setupRows[1].Text.Contains("50 damage"), "Turn number precedes turn-start damage in journal delivery");
        Check(!turns.Player("arena:5") && turns.PlayerTurnReady("arena:5"), "Actionable player phase enables the forecast without repeating the turn number");
        Check(!turns.HazardReady("arena:5", true), "Queued player phase cannot start hazards during prep even with stale unlocked input");
        turns.DeliverPlayerPhase("arena:5");
        Check(!turns.HazardReady("arena:5", false), "Delivered player phase still waits for input");
        Check(turns.HazardReady("arena:5", true) && turns.HazardReady("arena:5", false), "First unlock starts hazards and later bindings do not restart them");
        turns.DeliverPlayerPhase(null);
        Check(!turns.HazardReady("arena:5", true), "Leaving player phase retires hazard readiness");
        Check(!turns.Player("arena:5"), "Repeated player phase does not duplicate turn event");
        Check(turns.Completed("arena:5", true), "Confirmed end is announced");
        Check(!turns.Completed("arena:5", true), "Duplicate confirmed end is silent");
        Check(turns.Completed("arena:5", false), "Confirmed resume is announced");
        Check(!turns.Completed("arena:5", false), "Duplicate confirmed resume is silent");
        Check(turns.Completed("arena:5", true), "Ending again after resume is announced");
        Check(turns.Enemy("arena:5") && !turns.Enemy("arena:5"), "Enemy phase has one event per round");
        Check(!turns.PlayerTurnReady("arena:6") && turns.Player("arena:6"), "New round requires its own turn event");
        turns.Seed("arena:6", true, false, true);
        Check(!turns.Player("arena:6") && turns.PlayerTurnReady("arena:6"), "Player-phase reconnect seeds silently and permits forecast");
        Check(!turns.HazardReady("arena:6", false) && turns.HazardReady("arena:6", true), "Active reconnect waits for input without needing a second phase event");
        Check(!turns.Completed("arena:6", true), "Reconnect does not replay ended state");
        turns.Seed("arena:6", false, true, true);
        Check(!turns.Enemy("arena:6"), "Enemy-phase reconnect does not manufacture enemy turn event");
        Check(turns.Player("other-arena:6"), "Arena identity separates same-numbered turns");
        turns.Seed("arena:7", false, false, false, starting: true);
        Check(!turns.StartPlayer("arena:7") && !turns.PlayerTurnReady("arena:7"), "Reconnect during setup seeds the announcement silently but keeps forecast locked");
        Check(!turns.Player("arena:7") && turns.PlayerTurnReady("arena:7"), "Setup reconnect becomes ready without replaying the turn announcement");
        Check(turns.StartPlayer("arena:8") && !turns.PlayerTurnReady("arena:8"), "A subsequent setup invalidates the previous turn's readiness");
        Check(!turns.PlayerTurnReady("arena:8"), "Combat ending during setup never becomes forecast-ready");
        var turnLog = new EventJournal();
        turnLog.Add(new LogFact { Kind = "notification", Category = LogCategory.Combat, People = LogPeople.Self,
            Effect = Loc.T("incoming.turn", new { turn = 5 }) });
        turnLog.Add(new LogFact { Kind = "notification", Category = LogCategory.Combat, People = LogPeople.Enemies,
            Effect = Loc.T("turn.enemies") });
        rows = turnLog.Flush();
        Check(rows.Count == 2 && rows[0].Text == "Turn 5" && rows[1].Text == "Enemies' turn", "Turn and enemy phase remain distinct ordered event lines");
        Check(rows[0].People == LogPeople.Self && rows[1].People == LogPeople.Enemies, "Turn entries preserve participant filters");
        Console.WriteLine("PASS: " + checks + " Events log and turn announcement checks");
    }
}
