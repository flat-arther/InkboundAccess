using System;
using System.Collections.Generic;
using System.Globalization;

namespace InkboundAccess.Tutorials
{
    internal enum Lesson
    {
        Walk, FindNpc, ApproachNpc, FindExit,
        CombatIntro, Movement, FindEnemy, Equipment, Aim, Will, EndTurn, EnemyTurn, WatchHealth,
        AwaitOrb, CollectOrb, FinishCombat,
        TalkAfterFight, StartGuardian, GuardianFight, TalkAfterGuardian, LeavePrologue, Complete
    }

    // Dialogs introduce concepts; confirmed world results complete objectives.
    internal sealed class LessonProgress
    {
        private const int AppearanceFlag = 4;

        internal Lesson Step;
        internal bool Practising;
        internal int Flags;
        internal int Turn;
        // Tips that the previous script taught inside its lessons. Only set when loading its saves.
        internal readonly List<string> LegacyTips = new List<string>();
        internal bool Done => Step == Lesson.Complete;
        internal bool Waiting => !Done && !HasDialog(Step);
        internal bool AppearanceConfirmed => Has(AppearanceFlag);
        internal bool EndTurnLocked => Step < Lesson.Will;
        internal bool ShouldOfferReview(bool aiming, int currentTurn) => aiming
            && (currentTurn > 0 || Step >= Lesson.AwaitOrb);

        internal static bool HasDialog(Lesson step) => step <= Lesson.FinishCombat
            && step != Lesson.EnemyTurn && step != Lesson.AwaitOrb;

        internal void ConfirmAppearance()
        {
            if (AppearanceConfirmed) return;
            Mark(AppearanceFlag);
            // Earlier versions could acknowledge exits before customization was complete.
            if (Step == Lesson.FindExit) Practising = false;
        }

        internal void Acknowledge()
        {
            if (Practising || Done || (Step == Lesson.FindExit && !AppearanceConfirmed)) return;
            Practising = true;
            if (Step == Lesson.Walk) Move(Lesson.FindNpc);
            else if (Step == Lesson.CombatIntro) Move(Lesson.Movement);
            else if (Step == Lesson.Movement) Move(Lesson.FindEnemy);
            else if (Step == Lesson.WatchHealth) Move(Lesson.AwaitOrb);
        }

        internal void Mark(int flag) { Flags |= flag; }
        internal bool Has(int flags) => (Flags & flags) == flags;
        internal void Move(Lesson step)
        {
            Step = step; Flags &= 6; Practising = Waiting;
        }

        internal bool Observe(LessonFacts f)
        {
            Lesson next = Step;
            // Accept actions taken ahead of the explanation instead of demanding a repeat.
            if (Step >= Lesson.CombatIntro && Step <= Lesson.Aim && f.Played) next = Lesson.Will;
            else if (Step == Lesson.AwaitOrb && f.OrbAvailable) next = Lesson.CollectOrb;
            else if (!Practising) return false;
            else switch (Step)
            {
                case Lesson.FindNpc:
                    if (f.OpeningComplete) next = Lesson.FindExit;
                    else if (f.SelectedNpc || f.NearNpc) next = Lesson.ApproachNpc;
                    break;
                case Lesson.ApproachNpc: if (f.OpeningComplete) next = Lesson.FindExit; break;
                case Lesson.FindEnemy:
                    if (f.Aiming) next = Lesson.Aim;
                    else if (f.SelectedEnemy) next = Lesson.Equipment;
                    break;
                case Lesson.Equipment: if (f.Aiming) next = Lesson.Aim; break;
                case Lesson.Will: if (f.WillSpent) next = Lesson.EndTurn; break;
                // The orb is optional: collecting it or using another binding continues.
                case Lesson.CollectOrb: if (f.Played || !f.OrbAvailable) next = Lesson.FinishCombat; break;
                case Lesson.TalkAfterFight: if (f.FollowupComplete) next = Lesson.StartGuardian; break;
                case Lesson.TalkAfterGuardian: if (f.FinalConversationComplete) next = Lesson.LeavePrologue; break;
            }
            if (next == Step) return false;
            Move(next); return true;
        }

        internal bool Reconcile(bool combat, bool playerTurn, bool enemyPhase, bool ended, bool openingComplete, int currentTurn = -1,
            bool guardianCombat = false, bool guardianDefeated = false, bool inHub = false)
        {
            Lesson next = Step;
            if (inHub && Step >= Lesson.TalkAfterFight && !Done) next = Lesson.Complete;
            else if (!combat && guardianDefeated && Step >= Lesson.TalkAfterFight && Step <= Lesson.GuardianFight)
                next = Lesson.TalkAfterGuardian;
            else if (guardianCombat && Step < Lesson.GuardianFight) next = Lesson.GuardianFight;
            // Completion takes precedence over an explanation that has not appeared yet.
            else if (!combat && Step >= Lesson.CombatIntro && Step <= Lesson.FinishCombat) next = Lesson.TalkAfterFight;
            else if (combat && Step <= Lesson.FindExit) next = Lesson.CombatIntro;
            else if (Step < Lesson.FindExit && openingComplete) next = Lesson.FindExit;
            // The simulation can finish the entire enemy phase between presentation ticks.
            // A real turn-number increase still proves that a new player turn has begun.
            else if (combat && playerTurn && Step >= Lesson.Will && Step <= Lesson.EnemyTurn && currentTurn > Turn)
                next = Lesson.WatchHealth;
            else if (combat && Step >= Lesson.CombatIntro && Step <= Lesson.EndTurn && (ended || enemyPhase)) next = Lesson.EnemyTurn;
            else if (Step == Lesson.EnemyTurn && enemyPhase && playerTurn) next = Lesson.WatchHealth;
            else if (combat && playerTurn && Step == Lesson.CollectOrb && Practising && currentTurn > Turn)
                next = Lesson.FinishCombat;
            if (next == Step) return false;
            Move(next); return true;
        }

        internal string Save() => string.Join("|", new[] { "8", Step.ToString(), Practising ? "1" : "0",
            Flags.ToString(CultureInfo.InvariantCulture), Turn.ToString(CultureInfo.InvariantCulture) });

        internal static LessonProgress Load(string text)
        {
            var parts = (text ?? "").Split('|');
            if (parts.Length == 7) return LoadLegacy(parts);
            var p = new LessonProgress();
            if (parts.Length != 5 || parts[0] != "8" || !Enum.TryParse(parts[1], out Lesson step)
                || !Enum.IsDefined(typeof(Lesson), step) || step.ToString() != parts[1]
                || (parts[2] != "0" && parts[2] != "1") || !Number(parts[3], out int flags)
                || !Number(parts[4], out int turn)) return p;
            p.Step = step; p.Practising = parts[2] == "1" || p.Waiting; p.Flags = flags; p.Turn = turn;
            return p;
        }

        private static bool Number(string text, out int value) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

        private static bool Coordinate(string text) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            && !double.IsNaN(value) && !double.IsInfinity(value);

        // Step names stored by save versions 3 to 7, in their script order.
        private static readonly string[] LegacySteps =
        {
            "Walk", "FindNpc", "ApproachNpc", "FindExit", "CombatMovement", "ReturnAnchor", "FindEnemy",
            "Equipment", "Aim", "Cast", "EndTurn", "EnemyTurn", "NextTurn", "AwaitOrb",
            "CollectOrb", "ReviewBuffers", "FinishCombat", "Rewards", "TalkAfterFight", "StartGuardian",
            "GuardianFight", "TalkAfterGuardian", "LeavePrologue", "Complete"
        };

        private static LessonProgress LoadLegacy(string[] parts)
        {
            var p = new LessonProgress();
            int old = Array.IndexOf(LegacySteps, parts[1]);
            if (!Number(parts[0], out int version) || version < 3 || version > 7 || old < 0
                || (parts[2] != "0" && parts[2] != "1") || !Number(parts[3], out int flags)
                || !Coordinate(parts[4]) || !Coordinate(parts[5]) || !Number(parts[6], out int turn)) return p;
            bool practising = parts[2] == "1";
            switch (parts[1])
            {
                case "Walk": if (practising) p.Move(Lesson.FindNpc); break;
                // The movement exercises are gone. Versions 3 and 4 taught something else in this step.
                case "CombatMovement": p.Move(practising && version >= 5 ? Lesson.FindEnemy : Lesson.CombatIntro); break;
                case "ReturnAnchor": p.Move(Lesson.FindEnemy); break;
                // Aiming and casting are now one lesson, which this player has already read.
                case "Cast": p.Move(Lesson.Aim); p.Practising = true; break;
                case "NextTurn": p.Move(Lesson.AwaitOrb); break;
                case "CollectOrb":
                    p.Move(practising ? Lesson.FinishCombat : Lesson.CollectOrb);
                    p.Practising = practising;
                    break;
                // These had no dialog left to read, so do not add one.
                case "ReviewBuffers":
                case "FinishCombat": p.Move(Lesson.FinishCombat); p.Practising = true; break;
                case "Rewards": p.Move(Lesson.TalkAfterFight); break;
                // Earlier Complete records stopped at the first-fight or Guardian handoff.
                case "Complete":
                    p.Move(version == 7 ? Lesson.Complete : version == 6 ? Lesson.GuardianFight : Lesson.TalkAfterFight);
                    break;
                default:
                    p.Move((Lesson)Enum.Parse(typeof(Lesson), parts[1]));
                    p.Practising = practising || p.Waiting;
                    break;
            }
            // Keep the opening conversation and appearance; drop the removed anchor request.
            p.Flags = flags & 7;
            p.Turn = turn;
            if (old > Array.IndexOf(LegacySteps, "Walk")) p.LegacyTips.Add("panels");
            if (old > Array.IndexOf(LegacySteps, "Aim")) p.LegacyTips.Add("aimingmodes");
            if (version == 3 && (parts[1] == "FinishCombat" || parts[1] == "Complete")) p.LegacyTips.Add("reviewbuffers");
            return p;
        }

        /// <summary>Rewrite a numbered Prologue2 prototype record as a version 7 save, so Load migrates both.</summary>
        internal static string MigratePrototype(string text)
        {
            var parts = (text ?? "").Split('|');
            if ((parts.Length != 5 && parts.Length != 6) || !Number(parts[0], out int old) || old > 34) return "";
            string step = old <= 1 ? "Walk" : old == 2 ? "FindNpc" : old <= 4 ? "ApproachNpc"
                : old == 5 ? "FindExit" : old <= 10 ? "CombatMovement" : old <= 15 ? "FindEnemy"
                : old <= 17 ? "Equipment" : old <= 21 ? "Aim" : old == 22 ? "Cast"
                : old <= 25 ? "EndTurn" : old == 26 ? "EnemyTurn" : old == 27 ? "NextTurn"
                : old <= 32 ? "AwaitOrb" : old == 33 ? "FinishCombat" : "TalkAfterFight";
            int turn = 0, flags = 0;
            if (parts.Length == 6) Number(parts[5], out turn);
            if (old == 4 && Number(parts[2], out flags)) flags &= 1;
            return string.Join("|", new[] { "7", step, "0", flags.ToString(CultureInfo.InvariantCulture), "0", "0",
                turn.ToString(CultureInfo.InvariantCulture) });
        }
    }

    internal sealed class LessonFacts
    {
        internal bool SelectedNpc, NearNpc, OpeningComplete, FollowupComplete, FinalConversationComplete;
        internal bool SelectedEnemy, Aiming, Played, WillSpent, OrbAvailable;
    }
}
