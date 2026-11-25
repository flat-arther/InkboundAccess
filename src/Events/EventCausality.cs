using System.Collections.Generic;
using ShinyShoe.Ares;

namespace InkboundAccess.Events
{
    // Proc announcements precede their queued actions; a finish retires that proc.
    // Keep copied IDs/paths only, never native actions or mutable status states.
    internal sealed class EventCausality
    {
        private readonly Dictionary<int, string> _damage = new Dictionary<int, string>();
        private readonly Dictionary<string, Queue<string>> _procs = new Dictionary<string, Queue<string>>();
        private readonly Stack<string> _actions = new Stack<string>();
        internal string Current { get; private set; }
        private static string Key(int unit, string effect) => unit + ":" + effect;
        internal void Reset() { _damage.Clear(); _procs.Clear(); _actions.Clear(); Current = null; }

        internal void Observe(WorldStateChange change)
        {
            if (change is WorldStateChangeUnitPlayAbility play && !play.WasPlayedFromActionNode && play.Team == Team.Friendly
                || change is WorldStateChangeQueuedCommandBegin || change is WorldStateChangeQueuedCommandEnd
                || change is WorldStateChangeAdvanceTurnPhase || change is WorldStateChangeStageChanged
                || change is WorldStateChangeCombatFinishedStartSequence)
                Reset();
            if (change is WorldStateChangeDamageUnit damage)
            {
                string cause = Current;
                if (cause == null && damage.StatusEffectData == null && damage.LootableData == null)
                {
                    string effect = damage.AbilityData?.Guid ?? damage.ActionData?.Guid;
                    if (!string.IsNullOrEmpty(effect)) cause = "hit:" + damage.SourceEntityHandle.Handle + ":" + effect
                        + ":" + damage.IsCriticalHit;
                }
                _damage[damage.UnitEntityHandle.Handle] = cause;
            }
            else if (change is WorldStateChangeHealUnit healed)
                _damage.Remove(healed.UnitEntityHandle.Handle);
            else if (change is WorldStateChangeModifyStat stat)
                _damage.Remove(stat.UnitEntityHandle.Handle);
            else if (change is WorldStateChangeUnitStatusEffectAction proc)
            {
                string parent = Current;
                int target = proc.UnitEntityHandle.Handle;
                switch (proc.ProcType)
                {
                    case ProcType.OnDamageDoneByUnit:
                    case ProcType.OnHitting:
                    case ProcType.OnCrit:
                    case ProcType.OnKill:
                    case ProcType.OnAllyDied:
                    case ProcType.OnEnemyDied:
                    case ProcType.OnStatusEffectOwnerDied:
                        target = proc.ContextTargetUnitEntityHandle.Handle;
                        goto case ProcType.OnDamageDoneToUnit;
                    case ProcType.OnDamageDoneToUnit:
                    case ProcType.OnBeingHit:
                    case ProcType.OnBeingCrit:
                    case ProcType.OnHealthAmountChanged:
                    case ProcType.OnEnergyShieldDepleted:
                    case ProcType.OnDeath:
                        _damage.TryGetValue(target, out parent);
                        break;
                }
                string key = Key(proc.UnitEntityHandle.Handle, proc.StatusEffectData.Guid);
                if (!_procs.TryGetValue(key, out var queue)) _procs[key] = queue = new Queue<string>();
                queue.Enqueue(parent == null ? null : parent + "/" + proc.StatusEffectData.Guid);
            }
            else if (change is WorldStateChangeActionBegin begin)
            {
                _actions.Push(Current);
                var status = begin.ActionState.GetStatusEffectData();
                string key = status == null ? null : Key(begin.ActionState.GetTargetUnitHandle().Handle, status.Guid);
                Current = key != null && _procs.TryGetValue(key, out var queue) && queue.Count > 0 ? queue.Peek() : null;
            }
            else if (change is WorldStateChangeUnitFinishStatusEffectAction finish && finish.StatusEffectData != null)
            {
                string key = Key(finish.AttachedUnitHandle.Handle, finish.StatusEffectData.Guid);
                if (_procs.TryGetValue(key, out var queue) && queue.Count > 0)
                {
                    queue.Dequeue();
                    if (queue.Count == 0) _procs.Remove(key);
                }
            }
            else if (change is WorldStateChangeUnitFinishStatusEffectAction)
                _procs.Clear(); // Missing native identity: abandon provenance rather than reuse an old proc.
            else if (change is WorldStateChangeActionEnd)
                Current = _actions.Count > 0 ? _actions.Pop() : null;
        }

        internal string Damage(WorldStateChangeDamageUnit damage)
            => _damage.TryGetValue(damage.UnitEntityHandle.Handle, out var cause) ? cause : null;
    }
}
