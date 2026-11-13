using System;
using System.Globalization;

namespace InkboundAccess.Tutorials
{
    internal enum Lesson
    {
        Walk, FindNpc, ApproachNpc, FindExit, CombatMovement, ReturnAnchor, FindEnemy,
        Equipment, Aim, Cast, EndTurn, EnemyTurn, NextTurn, AwaitOrb,
        CollectOrb, ReviewBuffers, FinishCombat, Rewards, TalkAfterFight, StartGuardian,
        GuardianFight, TalkAfterGuardian, LeavePrologue, Complete
    }

    // Dialogs introduce concepts; confirmed world results complete objectives.
    // The short first-combat movement segment requires its readout and native anchor return.
    internal sealed class LessonProgress
    {
        internal Lesson Step;
        internal bool Practising;
        internal int Flags;
        internal int Turn;
        internal double StartX, StartY;
        internal bool LegacyReviewAcknowledged;
        internal bool Done => Step == Lesson.Complete;
        internal bool Waiting => Step == Lesson.EnemyTurn || Step == Lesson.NextTurn
            || Step == Lesson.AwaitOrb || Step == Lesson.ReviewBuffers || Step == Lesson.FinishCombat
            || Step == Lesson.TalkAfterFight || Step == Lesson.StartGuardian || Step == Lesson.GuardianFight
            || Step == Lesson.TalkAfterGuardian || Step == Lesson.LeavePrologue;
        internal bool AppearanceConfirmed => Has(4);
        internal bool CommitLocked => Step <= Lesson.CombatMovement || Step == Lesson.ReturnAnchor;
        internal bool EndTurnLocked => Step < Lesson.EndTurn;
        internal bool ShouldOfferReview(bool aiming, int currentTurn) => aiming
            && (currentTurn > 0 || Step >= Lesson.AwaitOrb);

        internal void ConfirmAppearance()
        {
            if (AppearanceConfirmed) return;
            Mark(4);
            // Earlier versions could acknowledge exits before customization was complete.
            if (Step == Lesson.FindExit) Practising = false;
        }

        internal void Acknowledge(double x, double y)
        {
            if (Practising || Done || (Step == Lesson.FindExit && !AppearanceConfirmed)) return;
            Practising = true;
            StartX = x; StartY = y;
            if (Step == Lesson.Walk) Move(Lesson.FindNpc);
            else if (Step == Lesson.NextTurn) Move(Lesson.AwaitOrb);
            else if (Step == Lesson.CollectOrb || Step == Lesson.ReviewBuffers) Move(Lesson.FinishCombat);
            else if (Step == Lesson.Rewards) Move(Lesson.TalkAfterFight);
        }

        internal void Mark(int flag) { Flags |= flag; }
        internal bool Has(int flags) => (Flags & flags) == flags;
        internal bool Action(string id)
        {
            if (!Practising || Step != Lesson.CombatMovement || id != "ReadMovement") return false;
            Move(Lesson.ReturnAnchor);
            return true;
        }
        internal void RequestAnchorReturn()
        {
            if (Step == Lesson.ReturnAnchor && Practising) Mark(8);
        }
        internal void Move(Lesson step)
        {
            Step = step; Flags &= 6; Practising = Waiting;
        }

        internal bool Observe(LessonFacts f)
        {
            Lesson next = Step;
            // Accept actions taken ahead of the explanation instead of demanding a repeat.
            if (Step >= Lesson.FindEnemy && Step <= Lesson.Cast && f.Played) next = Lesson.EndTurn;
            else if (Step == Lesson.NextTurn) next = Lesson.AwaitOrb;
            else if (Step == Lesson.AwaitOrb && f.OrbAvailable) next = Lesson.CollectOrb;
            else if (!Practising) return false;
            else switch (Step)
            {
                case Lesson.FindNpc:
                    if (f.OpeningComplete) next = Lesson.FindExit;
                    else if (f.SelectedNpc || f.NearNpc) next = Lesson.ApproachNpc;
                    break;
                case Lesson.ApproachNpc: if (f.OpeningComplete) next = Lesson.FindExit; break;
                case Lesson.ReturnAnchor: if (Has(8) && f.AtAnchor) next = Lesson.FindEnemy; break;
                case Lesson.FindEnemy: if (f.SelectedEnemy) next = Lesson.Equipment; break;
                case Lesson.Equipment: if (f.Aiming) next = Lesson.Aim; break;
                case Lesson.Aim: if (f.ValidPreview) next = Lesson.Cast; break;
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
            if (inHub && Step >= Lesson.Rewards && !Done) next = Lesson.Complete;
            else if (!combat && guardianDefeated && Step >= Lesson.Rewards && Step <= Lesson.GuardianFight) next = Lesson.TalkAfterGuardian;
            else if (guardianCombat && Step >= Lesson.Rewards && Step < Lesson.GuardianFight) next = Lesson.GuardianFight;
            // Completion takes precedence over an optional explanation that has not appeared yet.
            else if (!combat && Step >= Lesson.CombatMovement && Step <= Lesson.FinishCombat) next = Lesson.Rewards;
            else if (combat && Step <= Lesson.FindExit) next = Lesson.CombatMovement;
            else if (Step < Lesson.FindExit && openingComplete) next = Lesson.FindExit;
            // The simulation can finish the entire enemy phase between presentation ticks.
            // A real turn-number increase still proves that a new player turn has begun.
            else if (combat && playerTurn && (Step == Lesson.EndTurn || Step == Lesson.EnemyTurn)
                && currentTurn > Turn) next = Lesson.AwaitOrb;
            else if (combat && Step >= Lesson.FindEnemy && Step <= Lesson.EndTurn && (ended || enemyPhase)) next = Lesson.EnemyTurn;
            else if (Step == Lesson.EnemyTurn && enemyPhase && playerTurn) next = Lesson.AwaitOrb;
            else if (Step == Lesson.CollectOrb && Practising) next = Lesson.FinishCombat;
            if (next == Step) return false;
            Move(next); return true;
        }

        internal string Save() => string.Join("|", new[] { "7", Step.ToString(), Practising ? "1" : "0",
            Flags.ToString(CultureInfo.InvariantCulture), StartX.ToString("R", CultureInfo.InvariantCulture),
            StartY.ToString("R", CultureInfo.InvariantCulture), Turn.ToString(CultureInfo.InvariantCulture) });

        internal static LessonProgress Load(string text)
        {
            var p = new LessonProgress();
            var parts = (text ?? "").Split('|');
            if (parts.Length != 7 || (parts[0] != "3" && parts[0] != "4" && parts[0] != "5" && parts[0] != "6" && parts[0] != "7") || !Enum.TryParse(parts[1], out Lesson step)
                || !Enum.IsDefined(typeof(Lesson), step) || step.ToString() != parts[1]
                || (parts[2] != "0" && parts[2] != "1") || !int.TryParse(parts[3], out int flags) || flags < 0
                || !double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
                || !double.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
                || double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y)
                || !int.TryParse(parts[6], out int turn) || turn < 0) return p;
            p.Step = step; p.Practising = parts[2] == "1" || p.Waiting; p.Flags = flags;
            p.StartX = x; p.StartY = y; p.Turn = turn;
            p.LegacyReviewAcknowledged = parts[0] == "3" && (step == Lesson.FinishCombat || step == Lesson.Complete);
            // These old saves waited for a pickup or presented buffers as a sequential task.
            // Orb acknowledgement now finishes the explanation; buffers have independent progress.
            if ((p.Step == Lesson.CollectOrb && p.Practising) || p.Step == Lesson.ReviewBuffers)
                p.Move(Lesson.FinishCombat);
            if (p.Step == Lesson.Walk && p.Practising) p.Move(Lesson.FindNpc);
            if ((parts[0] == "3" || parts[0] == "4") && p.Step == Lesson.CombatMovement) p.Practising = false;
            // Earlier Complete records stopped at the first-fight or Guardian handoff.
            if (parts[0] != "7" && p.Step == Lesson.Complete)
                p.Move(parts[0] == "6" ? Lesson.GuardianFight : Lesson.TalkAfterFight);
            return p;
        }

        // Preserve the previous prototype's position without interpreting its enum as the new one.
        internal static LessonProgress Migrate(string text)
        {
            var parts = (text ?? "").Split('|');
            var p = new LessonProgress();
            if ((parts.Length != 5 && parts.Length != 6) || !int.TryParse(parts[0], out int old) || old < 0 || old > 34)
                return p;
            p.Move(old <= 1 ? Lesson.Walk : old == 2 ? Lesson.FindNpc : old <= 4 ? Lesson.ApproachNpc
                : old == 5 ? Lesson.FindExit : old <= 10 ? Lesson.CombatMovement : old <= 15 ? Lesson.FindEnemy
                : old <= 17 ? Lesson.Equipment : old <= 21 ? Lesson.Aim : old == 22 ? Lesson.Cast
                : old <= 25 ? Lesson.EndTurn : old == 26 ? Lesson.EnemyTurn : old == 27 ? Lesson.NextTurn
                : old <= 32 ? Lesson.AwaitOrb : old == 33 ? Lesson.FinishCombat : Lesson.TalkAfterFight);
            if (parts.Length == 6 && int.TryParse(parts[5], out int turn) && turn >= 0) p.Turn = turn;
            if (old == 4 && int.TryParse(parts[2], out int flags)) p.Flags = flags & 1;
            return p;
        }
    }

    internal sealed class LessonFacts
    {
        internal bool SelectedNpc, NearNpc, OpeningComplete, AtAnchor, FollowupComplete, FinalConversationComplete;
        internal bool SelectedEnemy, Aiming, ValidPreview, Played, OrbAvailable;
    }
}
