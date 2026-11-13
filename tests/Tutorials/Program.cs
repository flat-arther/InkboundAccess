using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using InkboundAccess.Tutorials;

internal static class Program
{
    private static int checks;
    private static void Check(bool value, string reason) { if (!value) throw new Exception(reason); checks++; }
    private static LessonProgress Start(Lesson step) { var p = new LessonProgress(); p.Move(step); p.Acknowledge(10, 20); return p; }
    public static void Main()
    {
        using var locale = JsonDocument.Parse(File.ReadAllText("assets/locale/en-US/ui.json"));
        var titles = new System.Collections.Generic.HashSet<string>();
        foreach (Lesson step in Enum.GetValues(typeof(Lesson)))
        {
            var p = new LessonProgress(); p.Move(step);
            Check(locale.RootElement.TryGetProperty("tutorial.objective." + step, out var objective) && objective.GetString().Length > 0,
                "Missing review objective: " + step);
            if (!p.Waiting && !p.Done)
            {
                Check(locale.RootElement.TryGetProperty("tutorial.lesson." + step, out var body)
                    && body.GetString().Split('\n').Count(line => line.Length > 0) > 1,
                    "Provide separate explanation rows: " + step);
                if (step != Lesson.Walk && step != Lesson.Equipment)
                    Check(locale.RootElement.TryGetProperty("tutorial.heading." + step, out var heading) && titles.Add(heading.GetString()),
                    "Every dialog has a distinct topic title: " + step);
            }
            p = Start(step); p.Flags = 3; p.Turn = 7;
            var restored = LessonProgress.Load(p.Save());
            if (step == Lesson.ReviewBuffers)
                Check(restored.Step == Lesson.FinishCombat, "Sequential buffer steps migrate to independent explanation progress");
            else Check(restored.Save() == p.Save(), "Persist complete scalar progress: " + step);
        }
        Check(titles.Count == 11, "Sequential titles include anchor return and rewards and exclude independently triggered review buffers");
        foreach (var property in locale.RootElement.EnumerateObject().Where(x => x.Name.StartsWith("tutorial.explanation.") && !x.Name.Contains(".screen.")))
            Check(locale.RootElement.TryGetProperty(property.Name.Replace("tutorial.explanation.", "tutorial.concept_heading."), out _),
                "Concept explanation has a topic title: " + property.Name);
        var explanationSource = File.ReadAllText("src/Screens/TutorialExplanations.cs");
        int argumentStart = explanationSource.IndexOf("new { stats =", StringComparison.Ordinal);
        var argumentSource = explanationSource.Substring(argumentStart,
            explanationSource.IndexOf("});", argumentStart, StringComparison.Ordinal) - argumentStart);
        var argumentNames = System.Text.RegularExpressions.Regex.Matches(argumentSource, @"\b(\w+)\s*=(?!=)")
            .Select(match => match.Groups[1].Value).ToHashSet();
        foreach (var property in locale.RootElement.EnumerateObject().Where(x => x.Name.StartsWith("tutorial.explanation.")))
            foreach (System.Text.RegularExpressions.Match argument in System.Text.RegularExpressions.Regex.Matches(property.Value.GetString(), @"\{(\w+)\}"))
                Check(argumentNames.Contains(argument.Groups[1].Value), "Explanation control is supplied: " + property.Name + ": " + argument.Value);
        foreach (string screen in FirstUseTutorials.Screens)
        {
            var plan = FirstUseTutorials.Get(screen);
            var seen = new System.Collections.Generic.HashSet<string>();
            Check(locale.RootElement.TryGetProperty("tutorial.explanation." + plan.Layout, out var layout)
                && layout.GetString().Split('\n').Length >= 3, "Screen layout has explanatory rows: " + screen);
            Check(FirstUseTutorials.Next(screen, seen.Contains) == plan.Layout,
                "First use opens one combined screen tutorial: " + screen);
            Check(!System.Text.RegularExpressions.Regex.IsMatch(layout.GetString(), @"does not|doesn't|does not mean|next dialog", System.Text.RegularExpressions.RegexOptions.IgnoreCase),
                "Screen tutorial uses affirmative explanations: " + screen);
            if (plan.Concept != null) seen.Add(plan.Concept);
            Check(FirstUseTutorials.Next(screen, seen.Contains) == plan.Layout,
                "Legacy concept-only progress still receives the combined screen tutorial: " + screen);
            seen.Add(plan.Layout);
            Check(FirstUseTutorials.Next(screen, seen.Contains) == null, "Acknowledgement completes the single screen tutorial: " + screen);
            if (plan.Concept != null)
            {
                seen.Remove(plan.Concept);
                Check(FirstUseTutorials.Next(screen, seen.Contains) == null,
                    "Completed layouts stay complete across the format change: " + screen);
            }
        }
        Check(FirstUseTutorials.Next("unknown-screen", key => false) == null, "Unknown screens do not receive fabricated lessons");
        var knownVestiges = new System.Collections.Generic.HashSet<string> { "vestiges", "screen.upgradedraft.vestiges" };
        Check(FirstUseTutorials.Next("upgradedraft.augments", knownVestiges.Contains) == "screen.upgradedraft.augments",
            "A vestige draft cannot acknowledge augment teaching");
        Check(FirstUseTutorials.Next("upgradedraft.ascensions", knownVestiges.Contains) == "screen.upgradedraft.ascensions",
            "A shared native draft root cannot skip ascension teaching");

        var walk = Start(Lesson.Walk);
        Check(walk.Step == Lesson.FindNpc && !walk.Practising, "Opening movement is explanation-only and immediately introduces the scanner");
        var movement = Start(Lesson.CombatMovement);
        Check(movement.CommitLocked && !movement.Observe(new LessonFacts()), "Combat movement waits for its readout, not movement or stopping");
        Check(!movement.Action("ReadWill"), "An unrelated readout cannot complete movement teaching");
        Check(movement.Action("ReadMovement") && movement.Step == Lesson.ReturnAnchor && movement.CommitLocked,
            "Reading movement introduces anchor return and retains the short commit gate");
        Check(!movement.Observe(new LessonFacts { AtAnchor = true }), "Already standing at the anchor does not replace the requested return action");
        movement.Acknowledge(0, 0);
        movement.RequestAnchorReturn();
        Check(!movement.Observe(new LessonFacts()), "Return request alone is not a confirmed return");
        movement = LessonProgress.Load(movement.Save());
        Check(movement.Observe(new LessonFacts { AtAnchor = true }) && movement.Step == Lesson.FindEnemy && !movement.CommitLocked,
            "Confirmed anchor return survives reload and releases committing actions");
        var alreadyThere = Start(Lesson.ReturnAnchor);
        alreadyThere.RequestAnchorReturn();
        Check(alreadyThere.Observe(new LessonFacts { AtAnchor = true }), "Accepted return while already at the anchor counts without forced walking");
        var notAcknowledged = new LessonProgress(); notAcknowledged.Move(Lesson.CombatMovement);
        Check(!notAcknowledged.Action("ReadMovement"), "Movement explanation precedes its required readout");
        Check(!Start(Lesson.CombatMovement).Observe(new LessonFacts { Played = true }), "An unexpected cast cannot bypass the movement lesson");
        Check(LessonProgress.Load("4|Walk|1|0|0|0|0").Step == Lesson.FindNpc, "Old acknowledged opening walk exercises stop requiring displacement");
        Check(!LessonProgress.Load("4|CombatMovement|1|4|0|0|0").Practising, "Old combat movement progress receives the new gate/readout explanation");
        var npc = Start(Lesson.FindNpc);
        Check(!npc.Observe(new LessonFacts { SelectedEnemy = true }), "Wrong entity cannot complete NPC selection");
        Check(npc.Observe(new LessonFacts { SelectedNpc = true }), "Scanner selection completes finding the opening characters");
        npc = Start(Lesson.FindNpc);
        Check(npc.Observe(new LessonFacts { NearNpc = true }) && npc.Step == Lesson.ApproachNpc, "Walking directly to the NPC counts");
        npc = Start(Lesson.ApproachNpc);
        Check(!npc.Observe(new LessonFacts { NearNpc = true }), "Reaching the NPC is not completing the conversation");
        Check(npc.Observe(new LessonFacts { OpeningComplete = true }) && npc.Step == Lesson.FindExit && !npc.Practising,
            "Conversation introduces exits before combat");
        Check(!npc.Reconcile(false, false, false, false, true), "Finished conversation cannot skip exit guidance");
        Check(!npc.AppearanceConfirmed, "Conversation completion does not imply appearance confirmation");
        npc.Acknowledge(0, 0);
        Check(!npc.Practising, "Exits cannot be acknowledged before appearance is confirmed");
        npc = LessonProgress.Load(npc.Save());
        Check(!npc.AppearanceConfirmed, "Reload before confirmation keeps exits pending");
        npc.ConfirmAppearance();
        Check(npc.AppearanceConfirmed && !npc.Practising, "Successful appearance confirmation unlocks the pending explanation");
        npc = LessonProgress.Load(npc.Save());
        Check(npc.AppearanceConfirmed, "Appearance confirmation persists across reload");
        npc.Acknowledge(0, 0);
        npc.ConfirmAppearance();
        Check(npc.Practising, "Repeated confirmation cannot reopen an acknowledged exits explanation");
        Check(!npc.Observe(new LessonFacts()), "Acknowledge exit instructions without pretending combat started");
        Check(npc.Reconcile(true, true, false, false, true) && npc.Step == Lesson.CombatMovement, "Actual combat starts combat teaching");
        Check(npc.AppearanceConfirmed, "Lesson changes retain confirmed appearance");
        var resumed = Start(Lesson.FindNpc);
        Check(resumed.Reconcile(true, true, false, false, false) && resumed.Step == Lesson.CombatMovement, "Resume combat without a departed NPC");
        var enemy = Start(Lesson.FindEnemy);
        Check(enemy.EndTurnLocked && !enemy.CommitLocked, "After anchor return, casting and item actions unlock but End turn remains gated");
        Check(enemy.Observe(new LessonFacts { SelectedEnemy = true }) && enemy.Step == Lesson.Equipment, "Any scanner route to an enemy counts");
        var equipment = Start(Lesson.Equipment);
        Check(equipment.Observe(new LessonFacts { Aiming = true }) && equipment.Step == Lesson.Aim, "Any available binding counts");
        Check(equipment.EndTurnLocked, "Selecting and aiming a binding cannot unlock End turn");
        var aim = Start(Lesson.Aim);
        Check(!aim.Observe(new LessonFacts { Aiming = true }), "Updating or invalid aim does not pass preview teaching");
        Check(aim.Observe(new LessonFacts { Aiming = true, ValidPreview = true }) && aim.Step == Lesson.Cast,
            "Valid affected-enemy preview leads to commitment explanation without compulsory cancellation");
        Check(aim.EndTurnLocked, "A valid preview cannot unlock End turn");
        var cast = Start(Lesson.Cast);
        Check(!cast.Observe(new LessonFacts { ValidPreview = true }), "Confirmation warning without a real cast does not count");
        Check(cast.EndTurnLocked, "A confirmation request or cancelled warning retains the End turn gate");
        Check(cast.Observe(new LessonFacts { Played = true }) && cast.Step == Lesson.EndTurn, "Real local cast advances");
        Check(!cast.EndTurnLocked && !LessonProgress.Load(cast.Save()).EndTurnLocked,
            "A confirmed binding play unlocks End turn and stays unlocked across reload");
        foreach (var step in new[] { Lesson.FindEnemy, Lesson.Equipment, Lesson.Aim })
        {
            var early = new LessonProgress(); early.Move(step);
            Check(early.Observe(new LessonFacts { Played = true }) && early.Step == Lesson.EndTurn, "Credit a cast ahead of the script: " + step);
        }
        var turn = Start(Lesson.EndTurn); turn.Turn = 9;
        Check(!turn.Reconcile(true, true, false, false, false), "Cancelled remaining-Will warning cannot end the lesson turn");
        Check(turn.Reconcile(true, false, false, true, false) && turn.Step == Lesson.EnemyTurn, "Actual end turn waits for enemies");
        Check(!turn.Reconcile(true, true, false, false, false), "Co-op resume is not a new turn");
        var missedPhase = Start(Lesson.EndTurn);
        missedPhase.Turn = 0;
        Check(!missedPhase.Reconcile(true, true, false, false, false, 0),
            "Same-turn co-op resumption cannot trigger the orb explanation");
        missedPhase = LessonProgress.Load(missedPhase.Save());
        Check(missedPhase.Reconcile(true, true, false, false, false, 1) && missedPhase.Step == Lesson.AwaitOrb,
            "A turn-number increase recovers the orb handoff when every enemy phase was missed between ticks");
        Check(missedPhase.Observe(new LessonFacts { OrbAvailable = true }) && missedPhase.Step == Lesson.CollectOrb,
            "Recovered second-turn handoff opens the orb explanation");
        var missedEnemy = Start(Lesson.EnemyTurn); missedEnemy.Turn = 0;
        Check(missedEnemy.Reconcile(true, true, false, false, false, 1) && missedEnemy.Step == Lesson.AwaitOrb,
            "Saved enemy-phase progress also recovers from authoritative turn identity");
        Check(turn.Reconcile(true, true, true, false, false) && turn.Step == Lesson.AwaitOrb,
            "Second player turn proceeds to orb explanation");
        Check(!turn.Observe(new LessonFacts()), "Wait for the orb to exist before its initial introduction");
        Check(turn.Observe(new LessonFacts { OrbAvailable = true }) && turn.Step == Lesson.CollectOrb, "A real orb introduces its explanation");
        Check(!turn.Observe(new LessonFacts()), "Orb explanation waits for acknowledgement, not pickup");
        turn.Acknowledge(0, 0);
        Check(turn.Step == Lesson.FinishCombat && turn.Practising, "Continue ends orb explanation without any pickup requirement");
        Check(!turn.ShouldOfferReview(false, 1), "Orb acknowledgement alone does not trigger buffer teaching");
        Check(turn.ShouldOfferReview(true, 1), "Aiming on the second turn triggers buffer teaching");
        Check(turn.ShouldOfferReview(true, 2), "Aiming on a later turn remains eligible");
        Check(turn.Reconcile(false, false, false, false, false) && turn.Step == Lesson.Rewards && !turn.Practising,
            "Finishing without picking up the orb introduces rewards before travel guidance");
        foreach (var interrupted in new[] { Lesson.EnemyTurn, Lesson.AwaitOrb, Lesson.CollectOrb })
        {
            var fastFinish = Start(interrupted);
            Check(fastFinish.Reconcile(false, false, false, false, false) && fastFinish.Step == Lesson.Rewards,
                "Combat finishing before optional teaching still introduces rewards: " + interrupted);
        }
        turn = LessonProgress.Load(turn.Save());
        Check(turn.Step == Lesson.Rewards && !turn.Practising && !turn.Done,
            "Unacknowledged reward teaching survives reload without skipping to travel");
        Check(!turn.Reconcile(false, false, false, false, false),
            "Remaining outside combat cannot skip the reward explanation");
        turn.Acknowledge(0, 0);
        Check(turn.Step == Lesson.TalkAfterFight && turn.Practising && turn.Waiting,
            "Reward acknowledgement assigns the follow-up conversation without a pickup requirement or another dialog");
        Check(!turn.Observe(new LessonFacts { SelectedNpc = true, OpeningComplete = true }),
            "Selecting Nib and Bin or completing their opening conversation cannot count as the follow-up conversation");
        turn = LessonProgress.Load(turn.Save());
        Check(turn.Step == Lesson.TalkAfterFight && turn.Waiting, "Follow-up conversation objective survives reload");
        Check(turn.Observe(new LessonFacts { FollowupComplete = true }) && turn.Step == Lesson.StartGuardian && turn.Waiting,
            "Native follow-up completion assigns onward travel without a dialog");
        Check(!turn.Reconcile(false, false, false, false, true), "Travelling alone does not count as starting Guardian combat");
        Check(!turn.Reconcile(true, true, false, false, true, 0),
            "An unrelated or first encounter cannot complete the Guardian travel objective");
        turn = LessonProgress.Load(turn.Save());
        Check(turn.Step == Lesson.StartGuardian, "Guardian travel objective survives reload");
        Check(turn.Reconcile(true, true, false, false, true, 0, true) && turn.Step == Lesson.GuardianFight,
            "Actual Guardian combat completes the travel objective");
        var ahead = new LessonProgress(); ahead.Move(Lesson.Rewards);
        Check(ahead.Reconcile(true, true, false, false, true, 0, true) && ahead.Step == Lesson.GuardianFight,
            "Starting Guardian combat ahead of the lessons cannot reopen first-fight reward teaching");
        Check(LessonProgress.Load("5|Complete|0|4|0|0|1").Step == Lesson.TalkAfterFight,
            "Older first-fight completion resumes at the added conversation objective");
        Check(LessonProgress.Load(turn.Save()).Step == Lesson.GuardianFight, "Guardian fight resumes after reload");
        Check(LessonProgress.Load("6|Complete|0|4|0|0|1").Step == Lesson.GuardianFight,
            "Previously completed Guardian handoffs resume the remaining prologue");
        Check(!turn.CommitLocked && !turn.EndTurnLocked && turn.Waiting,
            "The Guardian fight has no binding, movement or End turn exercise gates");
        Check(!turn.Reconcile(false, false, false, false, true),
            "Leaving combat without the native victory record cannot count as defeating the Guardian");
        Check(!turn.Reconcile(true, true, false, false, true, 0, true, true),
            "A victory record cannot interrupt combat before combat has actually ended");
        Check(turn.Reconcile(false, false, false, false, true, -1, false, true)
            && turn.Step == Lesson.TalkAfterGuardian && turn.Waiting,
            "Native Guardian victory assigns the final conversation objective without a dialog");
        Check(!turn.Observe(new LessonFacts { FollowupComplete = true, SelectedNpc = true }),
            "The earlier conversation or selecting Nib and Bin cannot complete their final conversation");
        turn = LessonProgress.Load(turn.Save());
        Check(turn.Step == Lesson.TalkAfterGuardian, "Final conversation objective survives reload");
        Check(turn.Observe(new LessonFacts { FinalConversationComplete = true }) && turn.Step == Lesson.LeavePrologue,
            "The native final conversation leads to the Atheneum portal objective");
        Check(!turn.Reconcile(false, false, false, false, true, -1, false, true),
            "Victory and final conversation do not claim arrival in the hub");
        turn = LessonProgress.Load(turn.Save());
        Check(turn.Step == Lesson.LeavePrologue && turn.Waiting, "Hub travel objective survives reload without a dialog");
        Check(turn.Reconcile(false, false, false, false, true, -1, false, false, true) && turn.Done,
            "Actual hub arrival completes the prologue");
        Check(LessonProgress.Load(turn.Save()).Done, "Finished prologue remains complete after reload");
        Check(!turn.Reconcile(false, false, false, false, true, -1, false, false, true),
            "Remaining in the hub cannot repeat prologue completion");
        var resumedVictory = LessonProgress.Load("6|Complete|0|4|0|0|1");
        Check(resumedVictory.Reconcile(false, false, false, false, false, -1, false, true)
            && resumedVictory.Step == Lesson.TalkAfterGuardian, "Native victory credits old saves after the Guardian is already defeated");
        var resumedHub = LessonProgress.Load("5|Complete|0|4|0|0|1");
        Check(resumedHub.Reconcile(false, false, false, false, false, -1, false, false, true) && resumedHub.Done,
            "Old completed saves already in the hub skip obsolete prologue objectives");
        Check(turn.ShouldOfferReview(true, 0), "Later combat remains eligible if independent buffer explanation is still pending");
        Check(!turn.ShouldOfferReview(false, 0), "Merely entering later combat does not trigger review teaching");
        var firstTurn = Start(Lesson.Equipment);
        Check(!firstTurn.ShouldOfferReview(true, 0), "Aiming on the first player turn does not trigger review teaching");
        Check(firstTurn.ShouldOfferReview(true, 1), "Native second-turn identity works even if earlier action lessons are unfinished");
        var oldTask = LessonProgress.Load("3|CollectOrb|1|0|0|0|9");
        Check(oldTask.Step == Lesson.FinishCombat && oldTask.Practising, "Old acknowledged pickup exercises stop waiting for collection");
        Check(!oldTask.LegacyReviewAcknowledged, "An old pickup task has not already acknowledged review buffers");
        var oldReview = LessonProgress.Load("3|ReviewBuffers|0|0|0|0|9");
        Check(oldReview.Step == Lesson.FinishCombat && !oldReview.LegacyReviewAcknowledged,
            "Old pending sequential buffer lessons migrate to independent aiming-triggered teaching");
        var oldFinished = LessonProgress.Load("3|FinishCombat|1|0|0|0|9");
        Check(oldFinished.LegacyReviewAcknowledged, "Preserve prior versions' acknowledged buffer lesson");
        Check(!LessonProgress.Load(oldTask.Save()).LegacyReviewAcknowledged, "New saves do not mistake optional-orb progression for buffer acknowledgement");
        var oldTurn = LessonProgress.Load("3|NextTurn|0|0|0|0|9");
        Check(oldTurn.Waiting && oldTurn.Observe(new LessonFacts()) && oldTurn.Step == Lesson.AwaitOrb,
            "Old new-turn explanations resume at the revised orb handoff");
        var fight = Start(Lesson.CombatMovement);
        Check(fight.Action("ReadMovement") && fight.Step == Lesson.ReturnAnchor,
            "First-combat sequence: read movement before anchor teaching");
        fight.Acknowledge(0, 0); fight.RequestAnchorReturn();
        Check(fight.Observe(new LessonFacts { AtAnchor = true }) && fight.Step == Lesson.FindEnemy,
            "First-combat sequence: confirmed anchor return unlocks enemy selection and committing actions");
        fight.Acknowledge(0, 0);
        Check(fight.Observe(new LessonFacts { SelectedEnemy = true }) && fight.Step == Lesson.Equipment,
            "First-combat sequence: selected enemy leads to bindings");
        fight.Acknowledge(0, 0);
        Check(fight.Observe(new LessonFacts { Aiming = true }) && fight.Step == Lesson.Aim,
            "First-combat sequence: selecting a binding leads to aim explanation");
        fight.Acknowledge(0, 0);
        Check(fight.Observe(new LessonFacts { Aiming = true, ValidPreview = true }) && fight.Step == Lesson.Cast,
            "First-combat sequence: valid preview leads to casting");
        fight.Acknowledge(0, 0);
        Check(fight.Observe(new LessonFacts { Played = true }) && fight.Step == Lesson.EndTurn,
            "First-combat sequence: confirmed cast leads to threat summary");
        fight.Acknowledge(0, 0);
        Check(fight.Reconcile(true, false, false, true, false) && fight.Step == Lesson.EnemyTurn,
            "First-combat sequence: confirmed end waits for enemies");
        Check(fight.Reconcile(true, true, true, false, false) && fight.Step == Lesson.AwaitOrb,
            "First-combat sequence: second player turn introduces the orb");
        Check(fight.Observe(new LessonFacts { OrbAvailable = true }) && fight.Step == Lesson.CollectOrb,
            "First-combat sequence: available orb opens the explanation");
        fight.Acknowledge(0, 0);
        Check(fight.Step == Lesson.FinishCombat && fight.ShouldOfferReview(true, 1),
            "First-combat sequence: orb is optional and review waits for aiming");
        Check(fight.Reconcile(false, false, false, false, false) && fight.Step == Lesson.Rewards,
            "First-combat sequence: actual encounter completion introduces rewards");
        fight.Acknowledge(0, 0);
        Check(fight.Step == Lesson.TalkAfterFight, "First-combat sequence: reward acknowledgement precedes the follow-up conversation");
        Check(fight.Observe(new LessonFacts { FollowupComplete = true }) && fight.Step == Lesson.StartGuardian,
            "First-combat sequence: follow-up conversation precedes the exit and Begin combat objective");
        Check(LessonProgress.Migrate("5|1|0|0|0|3").Step == Lesson.FindExit, "Old waiting-for-combat progress now receives exit guidance");
        Check(LessonProgress.Migrate("20|1|0|0|0|3").Step == Lesson.Aim, "Old cancel exercise becomes normal aiming");
        Check(LessonProgress.Migrate("26|1|0|0|0|9").Turn == 9, "Migration preserves enemy-turn identity");
        Check(LessonProgress.Migrate("34|0|0|0|0|9").Step == Lesson.TalkAfterFight,
            "Completed prototype tutorials resume with the added follow-up objectives");
        foreach (var bad in new[] { "", "junk", "999|1|0|0|0", "3|Cast|1|-1|0|0|1", "3|Cast|1|0|NaN|0|1", "3|Cast|1|0|Infinity|0|1", "3|999|1|0|0|0|1" })
            Check(LessonProgress.Load(bad).Step == Lesson.Walk, "Malformed progress cannot invent completion");
        Console.WriteLine("PASS: " + checks + " tutorial progression, persistence and locale checks");
    }
}
