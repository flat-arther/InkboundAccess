using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using InkboundAccess.Tutorials;

internal static class Program
{
    private static int checks;
    private static void Check(bool value, string reason) { if (!value) throw new Exception(reason); checks++; }
    private static LessonProgress At(Lesson step) { var p = new LessonProgress(); p.Move(step); return p; }
    private static LessonProgress Start(Lesson step) { var p = At(step); p.Practising = true; return p; }

    public static void Main()
    {
        CheckLocale();
        CheckExploration();
        CheckFirstFight();
        CheckInterruptions();
        CheckRemainingPrologue();
        CheckPersistence();
        CheckMigration();
        CheckCatalog();
        Console.WriteLine("PASS: " + checks + " tutorial progression, migration, catalog and locale checks");
    }

    private static void CheckLocale()
    {
        using var document = JsonDocument.Parse(File.ReadAllText("assets/locale/en-US/ui.json"));
        var locale = document.RootElement.EnumerateObject().Where(x => x.Name.StartsWith("tutorial."))
            .ToDictionary(x => x.Name, x => x.Value.GetString());
        string source = File.ReadAllText("src/Screens/TutorialText.cs").Replace("\r\n", "\n");
        // Game titles and descriptions replace mod text where they exist.
        var native = Regex.Matches(source, @"\[""(\w+)""\] = new Native \{([^}]*)\}")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        var ids = Enum.GetValues(typeof(Lesson)).Cast<Lesson>().Where(LessonProgress.HasDialog).Select(x => x.ToString())
            .Concat(TutorialCatalog.Popups).ToArray();
        Check(native.Keys.All(ids.Contains), "Native text belongs to a current tutorial");
        Check(ids.Distinct().Count() == ids.Length, "Lessons and popups have distinct IDs");
        foreach (string id in ids)
        {
            bool nativeTitle = native.TryGetValue(id, out var entry) && entry.Contains("Title =");
            bool nativeText = entry != null && entry.Contains("Text =");
            Check(nativeTitle != locale.ContainsKey("tutorial.title." + id), "Exactly one title source: " + id);
            Check(nativeText || locale.ContainsKey("tutorial.text." + id) || id == "hazardaudio", "The dialog is never empty: " + id);
            Check(nativeTitle == locale.ContainsKey("tutorial.fallback." + id), "Every game title has a fallback: " + id);
            if (!locale.TryGetValue("tutorial.text." + id, out var text)) continue;
            Check(text.Split('\n').Length <= 5, "At most five rows: " + id);
            Check(text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length <= 140, "Dialog stays concise: " + id);
            Check(text.Split('\n').All(row => row.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length <= 48), "Short rows: " + id);
        }
        var listed = TutorialCatalog.HelpGroups.SelectMany(group => group.Value).ToArray();
        Check(listed.Length == ids.Length && !ids.Except(listed).Any(), "Help lists every tutorial exactly once");
        Check(TutorialCatalog.HelpGroups[0].Value.SequenceEqual(ids.Take(14)), "Help lists the prologue in lesson order");
        foreach (var group in TutorialCatalog.HelpGroups)
            Check(document.RootElement.TryGetProperty("help.group." + group.Key, out _), "Help group has a name: " + group.Key);
        foreach (Lesson step in Enum.GetValues(typeof(Lesson)))
            Check(locale.TryGetValue("tutorial.objective." + step, out var objective) && objective.Length > 0, "Objective exists: " + step);
        foreach (string key in locale.Keys)
        {
            var parts = key.Split('.');
            if (parts[1] == "text" || parts[1] == "title") Check(ids.Contains(parts[2]), "No text for a removed tutorial: " + key);
            if (parts[1] == "objective") Check(Enum.TryParse(parts[2], out Lesson _), "No objective for a removed step: " + key);
            Check(parts[1] != "explanation" && parts[1] != "concept_heading" && parts[1] != "lesson" && parts[1] != "heading",
                "No text from the previous tutorials: " + key);
        }
        int start = source.IndexOf("private static object Arguments()", StringComparison.Ordinal);
        var arguments = Regex.Matches(source.Substring(start), @"\b(\w+) = ").Select(m => m.Groups[1].Value).ToHashSet();
        foreach (var pair in locale.Where(x => Regex.IsMatch(x.Key, @"^tutorial\.(text|objective|end_turn_binding|walltones)")))
            foreach (Match argument in Regex.Matches(pair.Value, @"\{(\w+)\}"))
                Check(arguments.Contains(argument.Groups[1].Value), "Placeholder is supplied: " + pair.Key + " " + argument.Value);
        // Every binding ID named in the source is a registered action, apart from the numbered equipment slots.
        string code = string.Join("\n", Directory.GetFiles("src", "*.cs", SearchOption.AllDirectories)
            .Where(x => !Path.GetFileName(x).StartsWith("Tutorial") && !x.Contains("obj") && !x.Contains("bin")).Select(File.ReadAllText));
        foreach (Match binding in Regex.Matches(source, @"Binding\(""(\w+)""\)"))
        {
            string id = Regex.Replace(binding.Groups[1].Value, @"(Fine|Precise|\d)$", "");
            string group = Regex.Replace(id, "^ScannerReview(Next|Previous)", "");
            Check(code.Contains("\"" + id + "\"") || code.Contains("\"" + group + "\""), "Binding exists: " + binding.Groups[1].Value);
        }
        foreach (string key in new[] { "off", "outside.Tones", "outside.Pulse", "inside.Nearest", "inside.Pulse", "inside.commit",
            "bed", "bed_sizzles", "transitions.stacked", "transitions.combined", "notes" })
            Check(locale.ContainsKey("tutorial.hazard." + key), "Hazard audio row exists: " + key);
        Check(locale["tutorial.walltones"].Contains("{wallToggle}"), "Moving explains wall tones and how to turn them off");
        string sounds = File.ReadAllText("src/Exploration/HazardAudioSystem.cs") + File.ReadAllText("src/Exploration/WallToneSystem.cs")
            + File.ReadAllText("src/Exploration/SonarSystem.cs");
        var previews = locale.Keys.Where(x => x.StartsWith("tutorial.sound.")).Select(x => x.Substring(15)).ToArray();
        Check(previews.Length == 14 && previews.All(x => sounds.Contains("\"" + x + "\"")), "Every preview name belongs to a sound");
        Check(locale.ContainsKey("tutorial.preview_sound") && locale.ContainsKey("tutorial.sonar.explore")
            && locale.ContainsKey("tutorial.sonar.combat"), "Preview tooltip and sonar explanations exist");
        foreach (var pair in new Dictionary<string, (int Line, string Text)> { ["FindNpc"] = (1, "{charactersNext}"),
            ["FindExit"] = (2, "open passages"), ["FindEnemy"] = (0, "{enemiesNext}"), ["CollectOrb"] = (1, "{itemsNext}") })
            Check(locale["tutorial.text." + pair.Key].Split('\n')[pair.Value.Line].Contains(pair.Value.Text)
                && source.Contains("[nameof(Lesson." + pair.Key + ")] = " + (pair.Value.Line + 1)),
                "Sonar sounds follow the text about them: " + pair.Key);
        Check(locale["tutorial.hazard.off"].Contains("{hazardToggle}"), "Disabled hazard audio explains how to turn it on");
        // Remappable keys must come from live bindings.
        foreach (var pair in locale)
            Check(!Regex.IsMatch(pair.Value, @"\b(WASD|Backspace|Page ?Up|Page ?Down|Ctrl\+Space|Ctrl\+F\d|Shift\+[A-Z]\b|Alt\+[A-Z]\b)"),
                "No hard-coded remappable key: " + pair.Key);
        foreach (var pair in locale)
            Check(!Regex.IsMatch(pair.Value, "telegraph", RegexOptions.IgnoreCase), "Current terminology: " + pair.Key);
        var all = document.RootElement.EnumerateObject().ToDictionary(x => x.Name, x => x.Value.GetString());
        foreach (var pair in all.Where(x => x.Key.StartsWith("tutorial.text.") || x.Key.StartsWith("tutorial.hazard.")
            || x.Key.StartsWith("hazard_audio.") || x.Key.StartsWith("modsettings.option.InsideMode.")))
            Check(!Regex.IsMatch(pair.Value, @"obstacle|\bring\b|glowing|flame|goop", RegexOptions.IgnoreCase),
                "No obstacle warnings or visual cues: " + pair.Key);
        foreach (string key in new[] { "tutorial.hazard.bed", "tutorial.hazard.bed_sizzles", "hazard_audio.bed_desc", "modsettings.help.InsideBed" })
            Check(all[key].Contains("thrum"), "The inside sound is a thrum: " + key);
        foreach (string id in new[] { "ApproachNpc", "FindExit", "FindEnemy", "CollectOrb" })
        {
            string text = locale["tutorial.text." + id];
            Check(text.Contains("{targetPosition}") && (!text.Contains("{travel}") || text.IndexOf("{targetPosition}") < text.IndexOf("{travel}"))
                && !locale["tutorial.objective." + id].Contains("{travel}"), "Walking comes before automatic travel: " + id);
        }
        Check(locale["tutorial.current_objective"] == "Tutorial objective\n{objective}" && locale["tutorial.text.Walk"].Contains("{quests}"),
            "Objectives have a header, and the first lesson gives the key that repeats them");
        int words = locale.Where(x => Regex.IsMatch(x.Key, @"^tutorial\.((title|text|objective|hazard|sound|sonar)\.|walltones$|preview_sound$)"))
            .Sum(x => x.Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length);
        Check(words < 3150, "Mod tutorial text stays within budget: " + words);
    }

    private static void CheckExploration()
    {
        var p = new LessonProgress();
        Check(!p.Practising && p.Step == Lesson.Walk, "A new player starts with moving");
        p.Acknowledge();
        Check(p.Step == Lesson.FindNpc && !p.Practising, "Moving leads straight to scanning");
        Check(!p.Observe(new LessonFacts { SelectedNpc = true }), "Scanning waits for its explanation");
        p.Acknowledge();
        Check(!p.Observe(new LessonFacts { SelectedEnemy = true }), "Another target does not count");
        Check(p.Observe(new LessonFacts { SelectedNpc = true }) && p.Step == Lesson.ApproachNpc, "Scanning the characters counts");
        Check(Start(Lesson.FindNpc).Observe(new LessonFacts { NearNpc = true }), "Walking straight there counts");
        p.Acknowledge();
        Check(!p.Observe(new LessonFacts { NearNpc = true }), "Arriving is not talking");
        Check(p.Observe(new LessonFacts { OpeningComplete = true }) && p.Step == Lesson.FindExit, "Talking leads to exits");
        p.Acknowledge();
        Check(!p.Practising, "Exits wait for appearance");
        p.ConfirmAppearance();
        p.Acknowledge();
        Check(p.Practising, "Exits follow appearance");
        p.ConfirmAppearance();
        Check(p.Practising, "Confirming twice does not reopen exits");
        Check(p.Reconcile(true, true, false, false, true, 0) && p.Step == Lesson.CombatIntro && p.AppearanceConfirmed,
            "Combat starts the fight lessons and keeps appearance");
        Check(Start(Lesson.FindNpc).Reconcile(true, true, false, false, false, 0), "Combat can start ahead of exploration lessons");
    }

    private static void CheckFirstFight()
    {
        var p = At(Lesson.CombatIntro);
        Check(p.EndTurnLocked, "End turn waits for a binding");
        p.Acknowledge();
        Check(p.Step == Lesson.Movement && !p.Practising && p.EndTurnLocked, "The introduction leads to movement");
        p.Acknowledge();
        Check(p.Step == Lesson.FindEnemy && !p.Practising, "Movement has no exercise and leads to finding an enemy");
        p.Acknowledge();
        Check(p.Observe(new LessonFacts { SelectedEnemy = true }) && p.Step == Lesson.Equipment, "Scanning an enemy leads to bindings");
        p.Acknowledge();
        Check(p.Observe(new LessonFacts { Aiming = true }) && p.Step == Lesson.Aim, "Selecting a binding leads to aiming");
        p.Acknowledge();
        Check(!p.Observe(new LessonFacts { Aiming = true }) && p.EndTurnLocked, "Aiming alone does not finish the lesson or unlock End turn");
        Check(p.Observe(new LessonFacts { Played = true }) && p.Step == Lesson.Will && !p.EndTurnLocked, "Using a binding leads to Will and unlocks End turn");
        Check(!p.Observe(new LessonFacts { WillSpent = true }), "Will is explained before it can complete");
        p.Acknowledge();
        Check(!p.Observe(new LessonFacts { Played = true }), "Using another binding with Will left does not complete Will");
        Check(p.Observe(new LessonFacts { WillSpent = true }) && p.Step == Lesson.EndTurn, "Spending Will leads to ending the turn");
        p.Acknowledge();
        Check(!p.Reconcile(true, true, false, false, false, 0), "The same turn continues");
        Check(p.Reconcile(true, false, false, true, false, 0) && p.Step == Lesson.EnemyTurn && p.Waiting, "Ending the turn waits for enemies");
        Check(!p.Reconcile(true, true, false, false, false, 0), "Resuming the same turn is not a new one");
        Check(p.Reconcile(true, true, false, false, false, 1) && p.Step == Lesson.WatchHealth && !p.Practising, "The next turn explains health");
        Check(!p.Observe(new LessonFacts { OrbAvailable = true }), "Health comes before orbs");
        p.Acknowledge();
        Check(p.Step == Lesson.AwaitOrb && p.Waiting, "Health leads to waiting for an orb");
        Check(!p.Observe(new LessonFacts()), "There is no orb explanation without an orb");
        Check(p.Observe(new LessonFacts { OrbAvailable = true }) && p.Step == Lesson.CollectOrb && !p.Practising, "An orb brings its explanation");
        p.Turn = 1;
        Check(!p.Observe(new LessonFacts()), "The orb explanation waits for Continue");
        p.Acknowledge();
        Check(!p.Observe(new LessonFacts { OrbAvailable = true }) && !p.Reconcile(true, true, false, false, false, 1), "The orb is still available");
        foreach (var fact in new[] { new LessonFacts(), new LessonFacts { OrbAvailable = true, Played = true } })
        {
            var orb = Start(Lesson.CollectOrb);
            Check(orb.Observe(fact) && orb.Step == Lesson.FinishCombat && !orb.Practising, "Collecting or skipping the orb both continue");
        }
        Check(p.Reconcile(true, true, false, false, false, 2) && p.Step == Lesson.FinishCombat, "A new turn also moves on from the orb");
        p.Acknowledge();
        Check(p.Step == Lesson.FinishCombat && p.Practising, "Finishing the fight remains the objective");
        Check(p.Reconcile(false, false, false, false, false) && p.Step == Lesson.TalkAfterFight && p.Waiting, "Winning leads to the conversation");
    }

    private static void CheckInterruptions()
    {
        foreach (var step in new[] { Lesson.CombatIntro, Lesson.Movement, Lesson.FindEnemy, Lesson.Equipment, Lesson.Aim })
            foreach (bool acknowledged in new[] { false, true })
            {
                var early = At(step); early.Practising = acknowledged;
                Check(early.Observe(new LessonFacts { Played = true }) && early.Step == Lesson.Will, "A binding used early counts: " + step);
            }
        Check(Start(Lesson.FindEnemy).Observe(new LessonFacts { Aiming = true, SelectedEnemy = true }), "Aiming early counts");
        foreach (var step in new[] { Lesson.Movement, Lesson.FindEnemy, Lesson.Equipment, Lesson.Aim, Lesson.Will, Lesson.EndTurn })
            foreach (bool enemyPhase in new[] { false, true })
            {
                var ended = At(step);
                Check(ended.Reconcile(true, false, enemyPhase, !enemyPhase, false, 0) && ended.Step == Lesson.EnemyTurn,
                    "A turn ending early cannot strand the player: " + step);
            }
        foreach (var step in new[] { Lesson.Will, Lesson.EndTurn, Lesson.EnemyTurn })
        {
            var missed = At(step); missed.Turn = 0;
            missed = LessonProgress.Load(missed.Save());
            Check(!missed.Reconcile(true, true, false, false, false, 0) && missed.Reconcile(true, true, false, false, false, 1)
                && missed.Step == Lesson.WatchHealth, "A missed enemy phase still leads to health: " + step);
        }
        Check(At(Lesson.EnemyTurn).Reconcile(true, true, true, false, false, 0), "An observed enemy phase leads to health");
        foreach (Lesson step in Enum.GetValues(typeof(Lesson)))
            if (step >= Lesson.CombatIntro && step <= Lesson.FinishCombat)
            {
                var won = At(step);
                Check(won.Reconcile(false, false, false, false, true) && won.Step == Lesson.TalkAfterFight, "Winning early moves on: " + step);
            }
        Check(!Start(Lesson.Equipment).ShouldOfferReview(true, 0), "The first turn does not offer review buffers");
        Check(Start(Lesson.Equipment).ShouldOfferReview(true, 1) && Start(Lesson.AwaitOrb).ShouldOfferReview(true, 0)
            && !Start(Lesson.AwaitOrb).ShouldOfferReview(false, 1), "Aiming later offers review buffers");
    }

    private static void CheckRemainingPrologue()
    {
        var p = At(Lesson.TalkAfterFight);
        Check(!p.Observe(new LessonFacts { SelectedNpc = true, OpeningComplete = true }), "The opening conversation does not count");
        Check(p.Observe(new LessonFacts { FollowupComplete = true }) && p.Step == Lesson.StartGuardian, "The second conversation leads onward");
        Check(!p.Reconcile(false, false, false, false, true) && !p.Reconcile(true, true, false, false, true, 0), "Only the Guardian fight counts");
        Check(p.Reconcile(true, true, false, false, true, 0, true) && p.Step == Lesson.GuardianFight && !p.EndTurnLocked, "The Guardian fight has no End turn lock");
        Check(!p.Reconcile(false, false, false, false, true) && !p.Reconcile(true, true, false, false, true, 0, true, true),
            "Victory needs both the record and the end of combat");
        Check(p.Reconcile(false, false, false, false, true, -1, false, true) && p.Step == Lesson.TalkAfterGuardian, "Victory leads to the last conversation");
        Check(!p.Observe(new LessonFacts { FollowupComplete = true }), "The earlier conversation does not count");
        Check(p.Observe(new LessonFacts { FinalConversationComplete = true }) && p.Step == Lesson.LeavePrologue, "The last conversation leads to the hub");
        Check(p.Reconcile(false, false, false, false, true, -1, false, false, true) && p.Done, "Arriving completes the prologue");
        Check(!p.Reconcile(false, false, false, false, true, -1, false, false, true), "Completion happens once");
        foreach (Lesson step in Enum.GetValues(typeof(Lesson)))
            if (step < Lesson.GuardianFight)
            {
                var ahead = At(step);
                Check(ahead.Reconcile(true, true, false, false, true, 0, true) && ahead.Step == Lesson.GuardianFight, "The Guardian fight takes over from: " + step);
            }
    }

    private static void CheckPersistence()
    {
        foreach (Lesson step in Enum.GetValues(typeof(Lesson)))
            foreach (bool practising in new[] { false, true })
            {
                var p = At(step); p.Practising = practising || p.Waiting; p.Flags = 5; p.Turn = 7;
                var restored = LessonProgress.Load(p.Save());
                Check(restored.Save() == p.Save() && restored.LegacyTips.Count == 0, "Progress survives reload: " + step);
            }
        foreach (string bad in new[] { "", null, "junk", "8|Aim|2|0|0", "8|Aim|1|-1|0", "8|4|1|0|0", "8|Cast|1|0|0", "9|Aim|1|0|0", "8|Aim|1|0",
            "999|1|0|0|0", "3|Cast|1|-1|0|0|1", "3|Cast|1|0|NaN|0|1", "3|Cast|1|0|Infinity|0|1", "3|999|1|0|0|0|1", "2|Cast|1|0|0|0|1", "8|Aim|1|0|0|0|1" })
            Check(LessonProgress.Load(bad).Save() == new LessonProgress().Save(), "Malformed progress starts again: " + bad);
    }

    private static void CheckMigration()
    {
        // Old step, acknowledged, expected step, expected acknowledgement.
        var cases = new (string Old, bool Read, Lesson Step, bool Practising)[]
        {
            ("Walk", false, Lesson.Walk, false), ("Walk", true, Lesson.FindNpc, false),
            ("FindNpc", true, Lesson.FindNpc, true), ("ApproachNpc", false, Lesson.ApproachNpc, false),
            ("FindExit", true, Lesson.FindExit, true),
            ("CombatMovement", false, Lesson.CombatIntro, false), ("CombatMovement", true, Lesson.FindEnemy, false),
            ("ReturnAnchor", false, Lesson.FindEnemy, false), ("ReturnAnchor", true, Lesson.FindEnemy, false),
            ("FindEnemy", true, Lesson.FindEnemy, true), ("Equipment", false, Lesson.Equipment, false),
            ("Aim", true, Lesson.Aim, true), ("Cast", false, Lesson.Aim, true), ("Cast", true, Lesson.Aim, true),
            ("EndTurn", false, Lesson.EndTurn, false), ("EndTurn", true, Lesson.EndTurn, true),
            ("EnemyTurn", true, Lesson.EnemyTurn, true), ("NextTurn", false, Lesson.AwaitOrb, true),
            ("AwaitOrb", true, Lesson.AwaitOrb, true), ("CollectOrb", false, Lesson.CollectOrb, false),
            ("CollectOrb", true, Lesson.FinishCombat, true), ("ReviewBuffers", false, Lesson.FinishCombat, true),
            ("FinishCombat", true, Lesson.FinishCombat, true), ("Rewards", false, Lesson.TalkAfterFight, true),
            ("Rewards", true, Lesson.TalkAfterFight, true), ("TalkAfterFight", true, Lesson.TalkAfterFight, true),
            ("StartGuardian", true, Lesson.StartGuardian, true), ("GuardianFight", true, Lesson.GuardianFight, true),
            ("TalkAfterGuardian", true, Lesson.TalkAfterGuardian, true), ("LeavePrologue", true, Lesson.LeavePrologue, true),
        };
        foreach (int version in new[] { 5, 6, 7 })
            foreach (var c in cases)
            {
                var p = LessonProgress.Load(version + "|" + c.Old + "|" + (c.Read ? 1 : 0) + "|15|1.5|-2|9");
                Check(p.Step == c.Step && p.Practising == c.Practising && p.Flags == 7 && p.Turn == 9,
                    "Migrate version " + version + " " + c.Old + (c.Read ? " read" : " unread"));
                Check(LessonProgress.Load(p.Save()).Save() == p.Save(), "Migration is stable: " + c.Old);
            }
        foreach (int version in new[] { 3, 4 })
            Check(LessonProgress.Load(version + "|CombatMovement|1|4|0|0|0").Step == Lesson.CombatIntro,
                "Older combat movement taught something else");
        foreach (var pair in new[] { (3, Lesson.TalkAfterFight), (4, Lesson.TalkAfterFight), (5, Lesson.TalkAfterFight),
            (6, Lesson.GuardianFight), (7, Lesson.Complete) })
            Check(LessonProgress.Load(pair.Item1 + "|Complete|0|4|0|0|1").Step == pair.Item2, "Completion meant a different point in version " + pair.Item1);

        string Tips(string save) => string.Join(",", LessonProgress.Load(save).LegacyTips);
        Check(Tips("7|Walk|0|0|0|0|0") == "" && Tips("7|FindNpc|0|0|0|0|0") == "panels", "Panel controls came with moving");
        Check(Tips("7|ReturnAnchor|1|0|0|0|0") == "panels" && Tips("7|FindEnemy|0|0|0|0|0") == "panels", "Movement is a lesson, not a tip");
        Check(Tips("7|Aim|1|0|0|0|0") == "panels" && Tips("7|Cast|0|0|0|0|0") == "panels,aimingmodes", "Aiming modes were taught before casting");
        Check(Tips("3|FinishCombat|1|0|0|0|9").EndsWith("reviewbuffers") && Tips("3|Complete|0|0|0|0|9").EndsWith("reviewbuffers")
            && !Tips("3|CollectOrb|1|0|0|0|9").Contains("reviewbuffers") && !Tips("4|FinishCombat|1|0|0|0|9").Contains("reviewbuffers"),
            "Only version 3 taught review buffers as a lesson");
        Check(LessonProgress.Load("7|Complete|0|0|0|0|1").LegacyTips.All(TutorialCatalog.IsPopup), "Taught tips are current tutorials");

        LessonProgress Prototype(string save) => LessonProgress.Load(LessonProgress.MigratePrototype(save));
        Check(Prototype("5|1|0|0|0|3").Step == Lesson.FindExit && Prototype("10|1|0|0|0|3").Step == Lesson.CombatIntro
            && Prototype("20|1|0|0|0|3").Step == Lesson.Aim && Prototype("34|0|0|0|0|9").Step == Lesson.TalkAfterFight,
            "Prototype progress migrates through version 7");
        Check(Prototype("26|1|0|0|0|9").Turn == 9 && Prototype("4|0|7|0|0").Flags == 1, "Prototype turn and conversation are kept");
        Check(Prototype("34|0|0|0|0|9").LegacyTips.Count == 2, "Prototype players keep tips they were taught");
        foreach (string bad in new[] { "", null, "35|0|0|0|0", "x|0|0|0|0" })
            Check(Prototype(bad).Save() == new LessonProgress().Save(), "Malformed prototype progress starts again");
    }

    private static void CheckCatalog()
    {
        HashSet<string> Seen(params string[] keys) { var set = new HashSet<string>(keys); TutorialCatalog.MigrateSeen(set); return set; }
        Check(Seen("attackareas").IsSupersetOf(new[] { "attackareas", "areaattacks", "hazardaudio" }), "Old attack areas taught both new topics");
        Check(!Seen("areaattacks").Contains("hazardaudio"), "Reading area attacks alone leaves hazard audio unread");
        foreach (string key in new[] { "creepingblight", "groundeffects", "blight" })
            Check(Seen(key).Contains("groundhazards"), "Ground hazards were taught by " + key);
        Check(TutorialCatalog.MigratePending("blight").SequenceEqual(new[] { "groundhazards" }), "A pending Blight tutorial becomes ground hazards");
        foreach (string key in new[] { "playerstats", "statupgrades", "screen.stats", "screen.upgradedraft.passives" })
            Check(Seen(key).Contains("stats"), "Stats were taught by " + key);
        Check(Seen("screen.upgradedraft.vestiges").Contains("vestiges"), "The vestige draft taught vestiges");
        foreach (string key in new[] { "screen.equipment", "screen.logbook.Quests", "screen.store" })
            Check(Seen(key).Contains("panels") && !Seen(key).Contains("tables"), "Screen tutorials taught panels: " + key);
        foreach (string page in new[] { "Leaderboard", "Milestones", "VictoryBoard" })
            Check(Seen("screen.logbook." + page).Contains("tables"), "This page taught tables: " + page);
        Check(Seen().Count == 0 && !Seen("shields", "carver").Any(TutorialCatalog.IsPopup), "Unrelated topics teach nothing new");
        foreach (string id in TutorialCatalog.Popups)
            Check(Seen(id).SetEquals(new[] { id }), "A current acknowledgement never spreads: " + id);
        var twice = Seen("attackareas", "screen.stats");
        Check(Seen(twice.ToArray()).SetEquals(twice), "Repeating the migration changes nothing");

        Check(TutorialCatalog.MigratePending("attackareas").SequenceEqual(new[] { "areaattacks", "hazardaudio" }), "Pending attack areas become both topics");
        foreach (string id in TutorialCatalog.Popups)
            Check(TutorialCatalog.MigratePending(id).SequenceEqual(new[] { id }), "Current pending topics stay: " + id);
        foreach (string key in new[] { "", "creepingblight", "groundeffects", "movement", "cooldowns", "shields", "carver", "atheneum", "consumables" })
            Check(!TutorialCatalog.MigratePending(key).Any(), "Removed pending topics are dropped: " + key);

        var pending = new List<string> { "crit", "reviewbuffers", "groundhazards", "aimingmodes" };
        Check(TutorialCatalog.Next(pending, true) == "groundhazards" && TutorialCatalog.Next(pending, false) == "reviewbuffers",
            "Blight comes first, and only tips appear in the first fight");
        pending.Remove("groundhazards");
        Check(TutorialCatalog.Next(pending, true) == "crit", "Other topics keep their order");
        Check(TutorialCatalog.Next(new[] { "groundhazards", "crit" }, false) == null && TutorialCatalog.Next(new string[0], true) == null, "Nothing else appears early");
    }
}
