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

    }

    internal sealed class LessonFacts
    {
        internal bool SelectedNpc, NearNpc, OpeningComplete, FollowupComplete, FinalConversationComplete;
        internal bool SelectedEnemy, Aiming, Played, WillSpent, OrbAvailable;
    }
}
