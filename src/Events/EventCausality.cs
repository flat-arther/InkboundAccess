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
        private readonly Dictionary<string, int> _ticks = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _origins = new Dictionary<string, int>();
        private long _sequence;
        private string _cast;
        internal string Current { get; private set; }
        private static string Key(int unit, string effect) => unit + ":" + effect;
        internal void Reset()
        {
            _damage.Clear();
            _procs.Clear();
            _actions.Clear();
            _ticks.Clear();
            _origins.Clear();
            Current = _cast = null;
        }

        internal void Observe(WorldStateChange change)
        {
            if (change is WorldStateChangeQueuedCommandBegin || change is WorldStateChangeQueuedCommandEnd
                || change is WorldStateChangeAdvanceTurnPhase || change is WorldStateChangeStageChanged
                || change is WorldStateChangeCombatFinishedStartSequence)
                Reset();
            if (change is WorldStateChangeUnitPlayAbility play && !play.WasPlayedFromActionNode)
            {
                _damage.Clear();
                _cast = "cast:" + ++_sequence;
                _origins[_cast] = play.UnitEntityHandle.Handle;
            }
            else if (change is WorldStateChangeUnitFinishPlayAbility castEnd && !castEnd.WasPlayedFromActionNode)
                _cast = null;
            else if (change is WorldStateChangeDamageUnit damage)
            {
                string cause = Current;
                int source = damage.SourceEntityHandle.Handle;
                if (cause == null && damage.StatusEffectData == null)
                {
                    string effect = damage.AbilityData?.Guid ?? damage.LootableData?.Guid ?? damage.ActionData?.Guid;
                    if (_cast != null && _origins[_cast] == source) cause = _cast;
                    else if (!string.IsNullOrEmpty(effect)) cause = "hit:" + source + ":" + effect;
                }
                // Turn procs are issued separately on each attached unit. Match the
                // same occurrence across units, retaining the actual contributing owner.
                if (cause != null && cause.StartsWith("tick:") && !cause.Contains("/"))
                    cause += ":" + source;
                // Reflected damage starts a new branch attributed to the retaliating
                // effect. Repeated hits of that reaction keep the same identity.
                if (cause != null && cause.Contains("/") && damage.StatusEffectData != null
                    && damage.UnitEntityHandle.Handle != source && _origins.TryGetValue(Root(cause), out int attacker)
                    && damage.UnitEntityHandle.Handle == attacker)
                    cause = "reaction:" + Root(cause) + ":" + source + ":" + damage.StatusEffectData.Guid;
                if (cause != null && !cause.Contains("/")) _origins[cause] = source;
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
                    case ProcType.OnPlayAbilityStart:
                    case ProcType.OnPlayAbilityEnd:
                    case ProcType.OnAbilityHitAnyEnemy:
                    case ProcType.OnAbilityHitAnyAlly:
                    case ProcType.OnAbilityPlayPerTargetEnemy:
                    case ProcType.OnAbilityPlayPerTargetAlly:
                        parent = Current ?? _cast;
                        break;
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
                string path;
                if (proc.ProcType == ProcType.OnTurnStart || proc.ProcType == ProcType.OnTurnEnd
                    || proc.ProcType == ProcType.OnEndEnemyTurnCleanup || proc.ProcType == ProcType.OnFirstTurnInCombat)
                {
                    string tick = proc.ProcType + ":" + proc.StatusEffectData.Guid;
                    string counter = proc.UnitEntityHandle.Handle + ":" + tick;
                    _ticks.TryGetValue(counter, out int occurrence);
                    _ticks[counter] = occurrence + 1;
                    path = "tick:" + tick + ":" + occurrence;
                }
                else path = parent == null ? "proc:" + ++_sequence : parent + "/" + proc.StatusEffectData.Guid;
                queue.Enqueue(path);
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

        private static string Root(string path)
        {
            int separator = path.IndexOf('/');
            return separator < 0 ? path : path.Substring(0, separator);
        }

        internal void DescribeDamage(LogFact hit, WorldStateChangeDamageUnit damage, string effectName)
        {
            hit.Cause = Damage(damage);
            hit.Resolution = hit.Cause == null ? null : Root(hit.Cause);
            // LinkHealth's native damage event names the boss as both source and
            // recipient. Other self-damage and reflected hits are not transfers.
            hit.Transfer = damage.StatusEffectData?.Guid == "1gB9yUTj";
            hit.Effect = effectName;
            if (damage.StatusEffectData != null && damage.LootableData == null && !string.IsNullOrWhiteSpace(effectName))
                hit.Source = effectName;
        }

        internal string Damage(WorldStateChangeDamageUnit damage)
            => _damage.TryGetValue(damage.UnitEntityHandle.Handle, out var cause) ? cause : null;
    }
}
