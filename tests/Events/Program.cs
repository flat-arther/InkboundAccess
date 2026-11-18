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
            EffectId = effect, Amount = amount, Critical = critical, DamageType = "", Category = LogCategory.Combat, People = LogPeople.Self };
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
    private static LogFact Status(string kind, int target, string name, string effect, int amount)
        => new LogFact { Kind = kind, TargetId = target, Target = name, Effect = effect, EffectId = effect, Amount = amount, Category = LogCategory.Status };
    private static LogFact Money(string currency, long amount, long balance, int target = 1)
        => new LogFact { Kind = "currency_gain", TargetId = target, Target = target == 1 ? "Alex" : "Sam",
            CurrencyAmount = amount, Balance = balance, Effect = currency, EffectId = currency,
            Category = LogCategory.Resources, People = target == 1 ? LogPeople.Self : LogPeople.Allies };
    public static void Main()
    {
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
        using var locale = JsonDocument.Parse(File.ReadAllText("assets/locale/en-US/ui.json"));
        Message.LocalizationResolver = (table, key) => locale.RootElement.GetProperty(key).GetString();
        var journal = new EventJournal();
        journal.Add(new LogFact { Kind = "stat", Category = LogCategory.Stats, Effect = "Max HP",
            StatDelta = 5, People = LogPeople.Self });
        journal.Add(new LogFact { Kind = "stat", Category = LogCategory.Stats, Effect = "Max HP",
            StatDelta = -3, People = LogPeople.Self });
        var stats = journal.Flush();
        Check(stats.Select(row => row.Text).SequenceEqual(new[] { "Gained 5 Max HP.", "Lost 3 Max HP." }),
            "Stat gain and loss use the native stat name and omit the player name");
        Check(stats.Count == 2 && stats.All(row => row.Category == LogCategory.Stats && row.People == LogPeople.Self),
            "Stat changes retain their Events filters");
        journal.Add(new LogFact { Kind = "use", Source = "Alex", Effect = "Smash", Category = LogCategory.Binding,
            Detail = "Binding description\nKeyword explanation", People = LogPeople.Self });
        journal.Add(Hit(2, "Enemy 1", 12)); journal.Add(Hit(3, "Enemy 2", 12));
        var rows = journal.Flush();
        Check(rows.Count == 2, "One use then one aggregated damage entry");
        Check(rows[0].Text == "Alex used Smash.", "Binding activation first");
        Check(rows[1].Text.Contains("12 damage to Enemy 1 and Enemy 2"), "Equal damage groups targets");
        Check(!rows[1].Text.Contains("each"), "Requested damage wording");
        Check(!rows[0].Text.Contains("description") && rows[0].Detail.Contains("Keyword"), "Details separate from short readout");
        Check(journal.Flush().Count == 0, "Flushed facts cannot replay");

        journal.Add(new LogFact { Kind = "critical_charge", Effect = "Bonk", Category = LogCategory.Binding,
            People = LogPeople.Self, Detail = "Binding description" });
        rows = journal.Flush();
        Check(rows.Count == 1 && rows[0].Text == "Bonk gained critical charge.", "Critical charge names the binding");
        Check(rows[0].Category == LogCategory.Binding && rows[0].People == LogPeople.Self
            && rows[0].Detail == "Binding description", "Critical charge retains filters and panel description");

        LogFact Charge(int owner, string name, string binding = null) => new LogFact
        {
            Kind = "critical_charge", Category = LogCategory.Binding, TargetId = owner, Target = name,
            People = owner == 1 ? LogPeople.Self : LogPeople.Allies, Effect = binding,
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

        Check(rows.Count == 1 && rows[0].Text.Contains("5 damage to Enemy 1") && rows[0].Text.Contains("8 damage to Enemy 2"), "Unequal damage preserves amounts");
        journal.Add(Hit(2, "Enemy 1", 5)); journal.Add(Hit(2, "Enemy 1", 7));
        Check(journal.Flush().Single().Text.Contains("12 damage"), "Repeated hits sum per target");
        journal.Add(Hit(2, "Enemy 1", 5)); journal.Add(Hit(2, "Enemy 1", 7, "Burn")); journal.Add(Hit(2, "Enemy 1", 3, critical: true));
        Check(journal.Flush().Count == 3, "Separate effects and critical hits retain attribution");
        var shield = Hit(2, "Enemy 1", 5); shield.ShieldLoss = 3; shield.HealthLoss = 2;
        journal.Add(shield);
        Check(journal.Flush().Single().Text.Contains("3 shield and 2 health lost"), "Damage preserves shield and health losses");

        journal.Add(new LogFact { Kind = "gain", Target = "Alex", TargetId = 1, Effect = "Burn", EffectId = "burn", Amount = 5, Category = LogCategory.Status });
        journal.Add(new LogFact { Kind = "gain", Target = "Alex", TargetId = 1, Effect = "Frostbite", EffectId = "frost", Amount = 4, Category = LogCategory.Status });
        journal.Add(new LogFact { Kind = "loss", Target = "Alex", TargetId = 1, Effect = "Burn", EffectId = "burn", Amount = 2, Category = LogCategory.Status });
        rows = journal.Flush();
        Check(rows.Count == 2 && rows[0].Text.Contains("+5 Burn and +4 Frostbite"), "Status gains aggregate");
        Check(rows[1].Text.Contains("2 Burn"), "Gains and losses never net together");
        journal.Add(new LogFact { Kind = "loss", Target = "Alex", TargetId = 1, Effect = "Burn", EffectId = "burn", Amount = 0, Category = LogCategory.Status });
        Check(journal.Flush().Single().Text == "Alex lost Burn.", "Complete removal omits zero stacks");
        journal.Add(new LogFact { Kind = "gain", Target = "Alex", TargetId = 1, Effect = "Burn", EffectId = "burn", Amount = 5, Category = LogCategory.Status });
        journal.Add(new LogFact { Kind = "loss", Target = "Alex", TargetId = 1, Effect = "Burn", EffectId = "burn", Amount = 4, Category = LogCategory.Status });
        journal.Add(new LogFact { Kind = "gain", Target = "Alex", TargetId = 1, Effect = "Burn", EffectId = "burn", Amount = 2, Category = LogCategory.Status });
        rows = journal.Flush();
        Check(rows.Count == 3 && rows[0].Text.Contains("+5 Burn") && rows[1].Text.Contains("4 Burn") && rows[2].Text.Contains("+2 Burn"), "Opposing status changes are chronological barriers");

        foreach (int id in new[] { 2, 3, 4 }) journal.Add(new LogFact { Kind = "death", Target = "Enemy " + id, TargetId = id, Category = LogCategory.Combat });
        Check(journal.Flush().Single().Text == "Enemy 2, Enemy 3, and Enemy 4 died.", "Deaths group completely");
        journal.Add(new LogFact { Kind = "heal", SourceId = 1, Target = "Alex", Amount = 6, EffectId = "potion", Category = LogCategory.Combat });
        journal.AddConsumable(new LogFact { Kind = "use", SourceId = 1, Source = "Alex", Effect = "Potion", EffectId = "potion", Category = LogCategory.Consumable });
        rows = journal.Flush();
        Check(rows[0].Text == "Alex used Potion." && rows[1].Text == "Alex healed 6.", "Native consumption reordered ahead of its effects");
        journal.Add(new LogFact { Kind = "shield", SourceId = 1, Target = "Alex", Amount = 8, Category = LogCategory.Combat });
        journal.AddConsumable(new LogFact { Kind = "use", SourceId = 1, Source = "Alex", Effect = "Shield potion", EffectId = "shield-potion", Category = LogCategory.Consumable });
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
        stitch.Add(new LogFact { Kind = "use", Source = "FlatArther", Effect = "Stitch", Category = LogCategory.Binding });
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
            "FlatArther gained +1 Controlled Weaving.",
            "FlatArther gained 4 Will.",
            "FlatArther lost Controlled Weaving.",
            "FlatArther healed 2." };
        Check(rows.Select(e => e.Text).SequenceEqual(expected), "Exact player Stitch transcript uses natural past-tense sentences and correct grouping");
        Check(rows.All(e => !e.Text.Contains('\n')), "Short messages have no newline concatenation");
        var statusJournal = new EventJournal();
        statusJournal.Add(Status("gain", 1, "Alex", "Burn", 5)); statusJournal.Add(Status("gain", 2, "Sam", "Burn", 5));
        Check(statusJournal.Flush().Single().Text == "Alex and Sam gained +5 Burn.", "Shared status gains preserve the amount per subject");
        statusJournal.Add(Status("gain", 1, "Alex", "Burn", 5)); statusJournal.Add(Status("gain", 2, "Sam", "Burn", 4));
        Check(statusJournal.Flush().Count == 2, "Different stack amounts stay separate across subjects");
        statusJournal.Add(Status("gain", 1, "Alex", "Burn", 5)); statusJournal.Add(Status("gain", 1, "Alex", "Frostbite", 4));
        statusJournal.Add(Status("gain", 2, "Sam", "Frostbite", 4)); statusJournal.Add(Status("gain", 2, "Sam", "Burn", 5));
        Check(statusJournal.Flush().Single().Text == "Alex and Sam gained +5 Burn and +4 Frostbite.", "Matching effect sets group without doubling stacks");
        statusJournal.Add(new LogFact { Kind = "upgrade", Source = "Alex", Effect = "Stitch", OtherEffect = "Augment", Category = LogCategory.Equipment });
        statusJournal.Add(new LogFact { Kind = "ascend", Source = "Alex", Effect = "Stitch", OtherEffect = "Ascended Stitch", Category = LogCategory.Equipment });
        rows = statusJournal.Flush();
        Check(rows[0].Text == "Alex upgraded Stitch with Augment." && rows[1].Text == "Alex ascended Stitch to Ascended Stitch.", "Upgrade and ascension values form single sentences");
        var critical = Hit(2, "Enemy 1", 8, critical: true); critical.DamageType = "Magic Binding";
        statusJournal.Add(critical);
        Check(statusJournal.Flush().Single().Text == "Alex dealt 8 critical Magic Binding damage to Enemy 1.", "Critical type and amount spacing");

        // Audit every emitted event kind, including non-combat equipment notifications.
        var cases = new (LogFact Fact, string Expected)[] {
            (new LogFact { Kind = "use", Source = "Alex", Effect = "Stitch", Category = LogCategory.Binding }, "Alex used Stitch."),
            (new LogFact { Kind = "use", Source = "Alex", Effect = "Potion", Category = LogCategory.Consumable }, "Alex used Potion."),
            (Hit(2, "Enemy 1", 12), "Alex dealt 12 damage to Enemy 1."),
            (Hit(2, "Enemy 1", 12, critical: true), "Alex dealt 12 critical damage to Enemy 1."),
            (new LogFact { Kind = "dodge", Target = "Alex", Source = "Enemy 1", Category = LogCategory.Combat }, "Alex dodged Enemy 1's attack."),
            (new LogFact { Kind = "heal", Target = "Alex", Amount = 6, Category = LogCategory.Combat }, "Alex healed 6."),
            (new LogFact { Kind = "shield", Target = "Alex", Amount = 8, Category = LogCategory.Combat }, "Alex gained 8 shield."),
            (Status("gain", 1, "Alex", "Burn", 5), "Alex gained +5 Burn."),
            (Status("loss", 1, "Alex", "Burn", 2), "Alex lost 2 Burn."),
            (Status("loss", 1, "Alex", "Burn", 0), "Alex lost Burn."),
            (new LogFact { Kind = "death", Target = "Enemy 1", TargetId = 2, Category = LogCategory.Combat }, "Enemy 1 died."),
            (new LogFact { Kind = "will", Target = "Alex", Amount = 4, Category = LogCategory.Combat }, "Alex gained 4 Will."),
            (new LogFact { Kind = "draft_binding", Source = "Alex", Effect = "Stitch", Category = LogCategory.Equipment }, "Alex chose binding Stitch."),
            (new LogFact { Kind = "upgrade", Source = "Alex", Effect = "Stitch", OtherEffect = "Augment", Category = LogCategory.Equipment }, "Alex upgraded Stitch with Augment."),
            (new LogFact { Kind = "ascend", Source = "Alex", Effect = "Stitch", OtherEffect = "Ascended Stitch", Category = LogCategory.Equipment }, "Alex ascended Stitch to Ascended Stitch."),
            (new LogFact { Kind = "draft_vestige", Source = "Alex", Effect = "Test Vestige", Category = LogCategory.Equipment }, "Alex chose vestige Test Vestige."),
            (new LogFact { Kind = "pickup", Source = "Alex", Effect = "Test Vestige", Category = LogCategory.Equipment }, "Alex picked up vestige Test Vestige."),
            (new LogFact { Kind = "drop", Source = "Alex", Effect = "Test Vestige", Category = LogCategory.Equipment }, "Alex dropped vestige Test Vestige.")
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
            Balance = 3000000050L, Effect = "Kwillings", Category = LogCategory.Resources, People = LogPeople.Self });
        resources.Add(new LogFact { Kind = "currency_loss", Target = "Alex", CurrencyAmount = 50,
            Balance = 3000000000L, Effect = "Kwillings", Category = LogCategory.Resources, People = LogPeople.Self });
        resources.Add(new LogFact { Kind = "currency_gain", Target = "Alex", CurrencyAmount = 2,
            Balance = 4, Effect = "Glyphs", Category = LogCategory.Resources, People = LogPeople.Self });
        rows = resources.Flush();
        Check(rows.Select(e => e.Text).SequenceEqual(new[] { "Alex gained 3000000000 Kwillings. Balance: 3000000050.",
            "Alex lost 50 Kwillings. Balance: 3000000000.", "Alex gained 2 Glyphs. Balance: 4." }),
            "Currency gains, losses and long balances preserve order without netting");
        Check(rows.All(e => e.Category == LogCategory.Resources && e.People == LogPeople.Self), "Resources retain category and participant filters");
        Check(resources.Flush().Count == 0, "Resource events cannot replay on another flush");
        resources.Add(Money("Kwillings", 3000000000L, 3000000050L));
        resources.Add(Money("Glyphs", 2, 4));
        resources.Add(Money("Kwillings", 25, 3000000075L));
        var currencyReward = resources.Flush().Single();
        Check(currencyReward.Text == "Alex gained 3000000025 Kwillings and 2 Glyphs. Balance: 3000000075 Kwillings and 4 Glyphs.",
            "Reward gains share one entry with long totals and the final balance of each currency");
        Check(currencyReward.Category == LogCategory.Resources && currencyReward.People == LogPeople.Self,
            "Combined currency reward retains output filters");
        Check(resources.Flush().Count == 0, "Combined currency gains cannot replay");
        resources.Add(Money("Glyphs", 1, 5)); resources.Add(Money("Glyphs", 2, 7));
        Check(resources.Flush().Single().Text == "Alex gained 3 Glyphs. Balance: 7.", "Repeated gains of one currency sum");
        resources.Add(Money("Glyphs", 1, 8)); resources.Add(Money("Kwillings", 5, 20, 2));
        resources.Add(Money("Kwillings", 10, 3000000085L));
        rows = resources.Flush();
        Check(rows.Count == 3 && rows[1].Text.StartsWith("Sam gained") && rows[1].People == LogPeople.Allies,
            "Another player's gain remains separate and preserves order and filters");
        resources.Add(Money("Glyphs", 1, 9));
        resources.Add(new LogFact { Kind = "notification", Effect = "Reward claimed", Category = LogCategory.Progression });
        resources.Add(Money("Kwillings", 10, 3000000095L));
        rows = resources.Flush();
        Check(rows.Count == 3 && rows[1].Text == "Reward claimed", "Intervening events are currency aggregation barriers");
        resources.Add(Money("Glyphs", 1, 10)); resources.Flush();
        resources.Add(Money("Kwillings", 10, 3000000105L));
        Check(resources.Flush().Single().Text == "Alex gained 10 Kwillings. Balance: 3000000105.",
            "Separate presentation batches never merge currency rewards");
        for (int id = 1; id <= 3; id++) listAudit.Add(Status("loss", id, "Enemy " + id, "Threaded", 0));
        Check(listAudit.Flush().Single().Text == "Enemy 1, Enemy 2, and Enemy 3 lost Threaded.", "Three-subject status list uses natural conjunction");
        listAudit.Add(Status("gain", 1, "Alex", "Burn", 5)); listAudit.Add(Status("gain", 1, "Alex", "Frostbite", 4));
        listAudit.Add(Status("gain", 1, "Alex", "Threaded", 1));
        Check(listAudit.Flush().Single().Text == "Alex gained +5 Burn, +4 Frostbite, and +1 Threaded.", "Three-effect status list uses natural conjunction");
        var notifications = new EventJournal();
        notifications.Add(new LogFact { Kind = "notification", Effect = "Level up", Category = LogCategory.Progression, People = LogPeople.Self });
        notifications.Add(new LogFact { Kind = "notification", Effect = "Find the pages\n3 / 4", Category = LogCategory.Quests, People = LogPeople.Self });
        notifications.Add(new LogFact { Kind = "notification", Effect = "Level up", Category = LogCategory.Progression, People = LogPeople.Self });
        rows = notifications.Flush();
        Check(rows.Select(e => e.Text).SequenceEqual(new[] { "Level up", "Find the pages\n3 / 4", "Level up" }),
            "Presented banners preserve text, progress counts, ordering and later repeated notifications");
        Check(rows.Select(e => e.Category).SequenceEqual(new[] { LogCategory.Progression, LogCategory.Quests, LogCategory.Progression }),
            "Notification categories survive journal collection for independent filtering");
        Check(rows.All(e => e.People == LogPeople.Self) && rows.Select(e => e.Id).Distinct().Count() == 3,
            "Passive notifications retain self eligibility and individual stable history IDs");
        notifications.Add(new LogFact { Kind = "notification", Effect = "Reward claimed\n100 Vault Dust", Category = LogCategory.Progression, People = LogPeople.Self });
        var reward = notifications.Flush().Single();
        Check(reward.Text == "Reward claimed\n100 Vault Dust" && reward.Category == LogCategory.Progression
            && reward.People == LogPeople.Self, "Timed rewards preserve title and description under Progression");
        Check(notifications.Flush().Count == 0, "Timed reward entries do not replay on later flushes");
        var spawns = new EventJournal();
        foreach (int id in new[] { 80, 81, 80 }) spawns.Add(new LogFact { Kind = "incoming_spawn", TargetId = id,
            Category = LogCategory.Combat, People = LogPeople.Enemies, Detail = "Incoming spawn " + id });
        var spawnEntry = spawns.Flush().Single();
        Check(spawnEntry.Text == "Incoming enemy spawns: 2", "Spawn batch counts distinct markers rather than duplicate records");
        Check(spawnEntry.Category == LogCategory.Combat && spawnEntry.People == LogPeople.Enemies, "Spawn notices use existing Combat/Enemies filters");
        Check(spawnEntry.Detail.Contains("Incoming spawn 80") && !spawnEntry.Text.Contains("80"), "Per-marker details remain separate from grouped announcement");
        Check(spawns.Flush().Count == 0, "Incoming-spawn batch is not replayed by later flushes");
        var turns = new TurnAnnouncementState();
        Check(!turns.ForecastReady("arena:5"), "Forecast waits for real turn announcement");
        Check(turns.Player("arena:5") && turns.ForecastReady("arena:5"), "Real turn enables subsequent forecast");
        Check(!turns.Player("arena:5"), "Repeated player phase does not duplicate turn event");
        Check(turns.Completed("arena:5", true), "Confirmed end is announced");
        Check(!turns.Completed("arena:5", true), "Duplicate confirmed end is silent");
        Check(turns.Completed("arena:5", false), "Confirmed resume is announced");
        Check(!turns.Completed("arena:5", false), "Duplicate confirmed resume is silent");
        Check(turns.Completed("arena:5", true), "Ending again after resume is announced");
        Check(turns.Enemy("arena:5") && !turns.Enemy("arena:5"), "Enemy phase has one event per round");
        Check(!turns.ForecastReady("arena:6") && turns.Player("arena:6"), "New round requires its own turn event");
        turns.Seed("arena:6", true, false, true);
        Check(!turns.Player("arena:6") && turns.ForecastReady("arena:6"), "Player-phase reconnect seeds silently and permits forecast");
        Check(!turns.Completed("arena:6", true), "Reconnect does not replay ended state");
        turns.Seed("arena:6", false, true, true);
        Check(!turns.Enemy("arena:6"), "Enemy-phase reconnect does not manufacture enemy turn event");
        Check(turns.Player("other-arena:6"), "Arena identity separates same-numbered turns");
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
