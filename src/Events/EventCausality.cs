using System.Collections.Generic;
using ShinyShoe.Ares;

namespace InkboundAccess.Events
{
    // Proc announcements precede their queued actions; a finish retires that proc.
    // Keep copied IDs/paths only, never native actions or mutable status states.
    internal sealed class EventCausality
    {
        private readonly Dictionary<int, (string Path, long Hit)> _damage = new Dictionary<int, (string, long)>();
        private readonly Dictionary<string, Queue<(string Path, long Hit)>> _procs = new Dictionary<string, Queue<(string, long)>>();
        private readonly Stack<(string Path, long Hit)> _actions = new Stack<(string, long)>();
        private (string Path, long Hit) _current;
        private readonly Dictionary<string, int> _ticks = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _origins = new Dictionary<string, int>();
        private long _sequence;
        private string _cast;
        private string _pickup;
        internal string Pickup => _pickup;
        private string _turnStart, _stack;
        // A turn-start sequence can run a separate action stack per effect.
        // Keep the individual proc paths for hit attribution.
        internal string StatResolution => _pickup ?? _cast ?? _turnStart ?? _stack ?? StatusResolution;
        private int _collector;
        // An orb awards Will directly and Movement through OnHealthOrbPickedUp.
        // Both belong to the collector's activation, even after the item disappears.
        internal string ResourceResolution(EntityHandle recipient)
            => _pickup != null && recipient.Handle == _collector ? _pickup
                : Current == null ? _cast : EventOrder.Root(Current);
        internal string DirectCast => Current == null ? _cast : null;
        // A triggered status can have a standalone proc path even during a cast.
        // Keep that path for damage attribution and group its stacks by cast.
        internal string StatusResolution => Current == null || Current.StartsWith("proc:") ? _cast : EventOrder.Root(Current);
        internal string Current => _current.Path;
        private static string Key(int unit, string effect) => unit + ":" + effect;
        internal void Reset()
        {
            _damage.Clear();
            _procs.Clear();
            _actions.Clear();
            _ticks.Clear();
            _origins.Clear();
            _current = default;
            _cast = _pickup = _turnStart = _stack = null;
        }

        internal void Observe(WorldStateChange change)
        {
            if (change is WorldStateChangeQueuedCommandBegin || change is WorldStateChangeQueuedCommandEnd
                || change is WorldStateChangeAdvanceTurnPhase || change is WorldStateChangeStageChanged
                || change is WorldStateChangeCombatFinishedStartSequence)
                Reset();
            if (change is WorldStateChangeAdvanceTurnPhase phase && phase.NewTurnPhase == TurnPhase.StartPlayerTurn)
                _turnStart = "turn-start:" + ++_sequence;
            else if (change is WorldStateChangeActionStackBegin)
                _stack = "stack:" + ++_sequence;
            else if (change is WorldStateChangePickupActivated pickup)
            {
                _collector = pickup.PlayerUnitHandle.Handle;
                _pickup = "pickup:" + ++_sequence;
            }
            else if (change is WorldStateChangeActionStackEnd)
                _pickup = _stack = null;
            else if (change is WorldStateChangeUnitPlayAbility play && !play.WasPlayedFromActionNode)
            {
                _pickup = null;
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
                    && damage.UnitEntityHandle.Handle != source && _origins.TryGetValue(EventOrder.Root(cause), out int attacker)
                    && damage.UnitEntityHandle.Handle == attacker)
                    cause = "reaction:" + EventOrder.Root(cause) + ":" + source + ":" + damage.StatusEffectData.Guid;
                if (cause != null && !cause.Contains("/")) _origins[cause] = source;
                _damage[damage.UnitEntityHandle.Handle] = (cause, ++_sequence);
            }
            else if (change is WorldStateChangeHealUnit healed)
                _damage.Remove(healed.UnitEntityHandle.Handle);
            else if (change is WorldStateChangeModifyStat stat)
                _damage.Remove(stat.UnitEntityHandle.Handle);
            else if (change is WorldStateChangeUnitStatusEffectAction proc)
            {
                string parent = Current;
                long parentHit = 0;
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
                        _damage.TryGetValue(target, out var trigger);
                        (parent, parentHit) = trigger;
                        break;
                }
                string key = Key(proc.UnitEntityHandle.Handle, proc.StatusEffectData.Guid);
                if (!_procs.TryGetValue(key, out var queue)) _procs[key] = queue = new Queue<(string, long)>();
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
                queue.Enqueue((path, parentHit));
            }
            else if (change is WorldStateChangeActionBegin begin)
            {
                _actions.Push(_current);
                var status = begin.ActionState.GetStatusEffectData();
                string key = status == null ? null : Key(begin.ActionState.GetTargetUnitHandle().Handle, status.Guid);
                _current = key != null && _procs.TryGetValue(key, out var queue) && queue.Count > 0 ? queue.Peek() : default;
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
                _current = _actions.Count > 0 ? _actions.Pop() : default;
        }


        internal void DescribeDamage(LogFact hit, WorldStateChangeDamageUnit damage, string effectName)
        {
            hit.Cause = Damage(damage);
            hit.Resolution = hit.Cause == null ? null : EventOrder.Root(hit.Cause);
            // LinkHealth's native damage event names the boss as both source and
            // recipient. Other self-damage and reflected hits are not transfers.
            hit.Transfer = damage.StatusEffectData?.Guid == "1gB9yUTj";
            if (_damage.TryGetValue(damage.UnitEntityHandle.Handle, out var observed)) hit.HitId = observed.Hit;
            if (hit.Transfer) hit.TransferFrom = _current.Hit;
            hit.Effect = effectName;
            if (damage.StatusEffectData != null && damage.LootableData == null && !string.IsNullOrWhiteSpace(effectName))
                hit.Source = effectName;
        }

        internal string Damage(WorldStateChangeDamageUnit damage)
            => _damage.TryGetValue(damage.UnitEntityHandle.Handle, out var cause) ? cause.Path : null;
    }
}
