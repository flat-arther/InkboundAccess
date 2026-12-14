using System;
using System.Collections.Generic;
using System.Linq;
using FixedPointy;
using InkboundAccess.Buffers;
using InkboundAccess.Exploration;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Combat
{
    // One native presentation queue or one completed simulation. Never stored across frames.
    internal sealed class CombatChanges
    {
        private readonly WorldState.IReadonly _world;
        private readonly EntityHandle _local;
        private readonly AssetLibrary _library;
        private readonly bool _preview;
        private readonly HashSet<int> _collected = new HashSet<int>();
        private readonly Stack<ActionState> _actions = new Stack<ActionState>();
        private readonly Dictionary<(int, string, bool), Data.StatusEffectData> _buffs =
            new Dictionary<(int, string, bool), Data.StatusEffectData>();
        private EntityHandle _caster = EntityHandle.InvalidEntity;
        private bool _cleanup;

        internal CombatChanges(WorldState.IReadonly world, EntityHandle local, AssetLibrary library, bool preview)
        {
            _world = world;
            _local = local;
            _library = library;
            _preview = preview;
        }

        private string Position(FixVec2 point)
        {
            var board = _world.GetWorldBoardDBRo();
            return PositionReadout.Describe(point - board.GetEntityPosition(_local));
        }

        private void Track(EntityHandle unit, Data.StatusEffectData status, bool removed)
        {
            if (status?.StatEntries == null) return;
            foreach (var entry in status.StatEntries)
                if (entry.StatData != null) _buffs[(unit.Handle, entry.StatData.Guid, removed)] = status;
        }

        internal static CombatOutcome Stat(Team recipient, Data.StatData data, long amount, Data.StatusEffectData buff, bool removed)
        {
            if (data == null || amount == 0) return null;
            if (data.Guid == StatDataGuids.CurrentMovementAmount || data.Guid == BufferValues.MovementStat)
                return new CombatOutcome { Kind = "movement", Id = data.Guid, Amount = amount };
            // Enemy effects announce their status, not the underlying stat modifiers.
            if (recipient.HasFlag(Team.Enemy)) return null;
            string name = GameText.Key(data.NameKey);
            if (string.IsNullOrWhiteSpace(name)) return null;
            // Native RemoveAllStatusEffect action. Combat cleanup alone does not prove a
            // buff lasts the entire combat if it has other ways of expiring.
            string duration = null;
            if (amount > 0 && buff != null && !removed)
            {
                if (buff.ProcEffects.Any(p => (p.ProcType == ProcType.OnEndEnemyTurnCleanup || p.ProcType == ProcType.OnTurnEnd)
                    && p.GetActionDataList().Any(a => a.Guid == "tYT288Hz"))) duration = "turn";
                else if (buff.RemoveAtEndOfCombat && buff.ProcEffects.Count == 0) duration = "combat";
            }
            return new CombatOutcome { Kind = "stat", Id = data.Guid, Name = name, Amount = amount,
                StatusId = buff?.Guid, StatusRemoved = removed,
                Duration = duration, Percent = data.Guid == StatDataGuids.CriticalHitChance };
        }

        internal CombatOutcome Read(WorldStateChange change, out EntityHandle target)
        {
            target = _local;
            var units = _world.GetUnitCombatDBRo();
            var action = _actions.Count == 0 ? null : _actions.Peek();
            var owner = action?.GetCasterEntHandle() ?? _caster;
            if (!units.GetHasEntity(owner)) owner = _caster;
            bool binding = action?.GetAbilityData() != null || action?.GetTriggeredByAbilityData() != null;
            switch (change)
            {
                case WorldStateChangeActionBegin begin:
                    _actions.Push(begin.ActionState); break;
                case WorldStateChangeActionEnd _:
                    if (_actions.Count > 0) _actions.Pop();
                    break;
                case WorldStateChangeActionStackEnd _:
                    _actions.Clear(); break;
                case WorldStateChangeStageChanged _:
                case WorldStateChangeCombatFinishedStartSequence _:
                    _cleanup = true; break;
                case WorldStateChangeQueuedCommandBegin _:
                    _caster = EntityHandle.InvalidEntity; _actions.Clear(); _buffs.Clear(); break;
                case WorldStateChangeUnitPlayAbility play when !play.WasPlayedFromActionNode:
                    _caster = play.UnitEntityHandle;
                    var destination = play.Team == Team.Friendly ? play.TargetWorldPosition : play.ModifiedTargetWorldPosition;
                    if (play.AbilityData?.MovesToTarget == true && destination != play.FromWorldPosition)
                    {
                        target = _caster;
                        return new CombatOutcome { Kind = "move",
                            Position = PositionReadout.Describe(destination - play.FromWorldPosition) };
                    }
                    break;
                case WorldStateChangeUnitFinishPlayAbility finish when !finish.WasPlayedFromActionNode:
                    _caster = EntityHandle.InvalidEntity; break;
                case WorldStateChangeUnitAddStatusEffectStacks gain:
                    Track(gain.TargetUnitEntityHandle, gain.StatusEffectData, false); break;
                case WorldStateChangeUnitRemoveStatusEffectStacks loss:
                    Track(loss.TargetUnitEntityHandle, loss.StatusEffectData, true); break;
                case WorldStateChangeModifyStat stat when !_cleanup && stat.OldValue != stat.NewValue:
                    target = stat.UnitEntityHandle;
                    if (stat.StatDataGuid == StatDataGuids.CurrentMovementAmount && action == null) break;
                    if (!stat.SendNotification && stat.StatChangeContext != GameplayChangeContext.StatusEffectAdded
                        && stat.StatChangeContext != GameplayChangeContext.StatusEffectRemoved
                        && stat.StatChangeContext != GameplayChangeContext.ActionNode
                        && stat.StatChangeContext != GameplayChangeContext.Movement) break;
                    if (!units.GetHasEntity(target) || units.GetIsDead(target)
                        || !_library.TryGetData<Data.StatData>(stat.StatDataGuid, out var data, false)) break;
                    bool statusRemoved = stat.StatChangeContext == GameplayChangeContext.StatusEffectRemoved;
                    Data.StatusEffectData buff = null;
                    if (statusRemoved || stat.StatChangeContext == GameplayChangeContext.StatusEffectAdded)
                        _buffs.TryGetValue((target.Handle, stat.StatDataGuid, statusRemoved), out buff);
                    var adjustment = Stat(units.GetTeam(target), data, (long)stat.NewValue - stat.OldValue, buff, statusRemoved);
                    if (!_preview && adjustment?.Kind == "stat" && adjustment.Amount > 0 && action != null)
                    {
                        // A generic stat buff is often shared by several vestiges.
                        // Name the action that granted it, not the buff it applied.
                        var source = GameText.Key((action.GetLootableData() as Data.EquipmentData)?.NameKey);
                        if (string.IsNullOrWhiteSpace(source)) source = GameText.Key(action.GetStatusEffectData()?.NameKey);
                        if (string.IsNullOrWhiteSpace(source)) source = GameText.Key(action.GetAbilityData()?.NameKey);
                        if (!string.IsNullOrWhiteSpace(source) && source != adjustment.Name)
                            adjustment.StatSource = source;
                    }
                    return adjustment;
                case WorldStateChangeModifyResource resource when resource.ResourceType == ResourceType.ManaPoints:
                    target = resource.UnitEntityHandle;
                    if (resource.ResourceChangeContext == GameplayChangeContext.ActionNode && resource.NewValue != resource.PreviousValue
                        && (_preview || resource.NewValue < resource.PreviousValue))
                        return new CombatOutcome { Kind = "will", Amount = resource.NewValue - resource.PreviousValue };
                    break;
                case WorldStateChangeModifyAbilityCooldowns cooldown when !_cleanup:
                    target = cooldown.UnitEntityHandle;
                    var snapshot = OutcomeSnapshots.Read(change);
                    if (snapshot == null || snapshot.Before == snapshot.After
                        || !_library.TryGetData<Data.AbilityData>(snapshot.AbilityId, out var ability, false)
                        || ability.CooldownTurnCount <= 0 || !units.GetHasEntity(target) || units.GetTeam(target) != Team.Friendly) break;
                    bool ready = snapshot.After == 0 && snapshot.Before > 0;
                    if (!binding && (!ready || target != _local)) break;
                    return new CombatOutcome { Kind = ready ? "ready" : "cooldown", Name = GameText.Key(ability.NameKey),
                        Id = ability.Guid, Amount = ready ? 0 : snapshot.After - snapshot.Before };
                case WorldStateChangeUnitConsumedCritForAbility spent when !_cleanup && OutcomeSnapshots.Read(change) != null:
                    target = spent.UnitHandle;
                    return new CombatOutcome { Kind = "charge", Name = GameText.Key(spent.AbilityData.NameKey), Amount = -1 };
                case WorldStateChangeTeleportUnit teleport when !_cleanup:
                    target = teleport.UnitHandle;
                    var motion = OutcomeSnapshots.Read(change);
                    if (motion == null || motion.Ignore || !units.GetHasEntity(target)) break;
                    if (motion.Other.IsValid)
                        return new CombatOutcome { Kind = "swap", Name = UnitNames.Get(motion.Other, _world, _library) };
                    if (teleport.MoveToPosition != motion.Origin)
                        return new CombatOutcome { Kind = motion.Motion, Position = PositionReadout.Describe(teleport.MoveToPosition - motion.Origin) };
                    break;
                case WorldStateChangeMoveUnit move when binding && move.IsInCombat:
                    target = move.UnitEntityHandle;
                    var path = move.PathIncludingStartAndEnd;
                    if (path.Count > 1 && path[0] != path[path.Count - 1])
                        return new CombatOutcome { Kind = "move", Position = PositionReadout.Describe(path[path.Count - 1] - path[0]) };
                    break;
                case WorldStateChangePickupActivated pickup:
                    target = pickup.PlayerUnitHandle;
                    _collected.Add(pickup.PickupHandle.Handle);
                    return new CombatOutcome { Kind = "collected", Id = pickup.PickupData.Guid, Name = GameText.Key(pickup.PickupData.NameKey) };
                case WorldStateChangePickupAdded added when !_cleanup:
                    if (!_world.GetPickupDBRo().TryGetCreatorUnitHandle(added.PickupHandle, out target) || !units.GetHasEntity(target))
                        target = units.GetHasEntity(owner) ? owner : _local;
                    return new CombatOutcome { Kind = "created", Id = added.PickupData.Guid,
                        Name = GameText.Key(added.PickupData.NameKey), Position = Position(added.WorldPosition) };
                case WorldStateChangePickupRemoved removed when !_cleanup && !_collected.Contains(removed.PickupHandle.Handle):
                    var pickups = _world.GetPickupDBRo();
                    if (!pickups.TryGetPickupDataGuid(removed.PickupHandle, out string id)
                        || !_library.TryGetData<Data.PickupData>(id, out var item, false)) break;
                    if (!pickups.TryGetCreatorUnitHandle(removed.PickupHandle, out target) || !units.GetHasEntity(target)) target = _local;
                    bool expired = action == null && pickups.TryGetTurnCountUntilRemoved(removed.PickupHandle, out int turns) && turns == 0;
                    return new CombatOutcome { Kind = expired ? "expired" : "destroyed", Id = id, Name = GameText.Key(item.NameKey) };
                case WorldStateChangeTotemAdded totem when !_cleanup:
                    if (!_world.GetTotemDBRo().TryGetCreatorUnitHandle(totem.TotemHandle, out target) || !units.GetHasEntity(target))
                        target = units.GetHasEntity(owner) ? owner : _local;
                    return new CombatOutcome { Kind = "created", Id = totem.TotemData.Guid,
                        Name = WorldObjectNames.Totem(totem.TotemData), Position = Position(totem.WorldPosition) };
                case WorldStateChangeTotemMoved moved when moved.NewWorldPosition != moved.PreviousWorldPosition:
                    return Totem(moved.TotemHandle, out target, PositionReadout.Describe(moved.NewWorldPosition - moved.PreviousWorldPosition));
                case WorldStateChangeTotemRemoved gone when !_cleanup:
                    return Totem(gone.TotemHandle, out target, null);
                case WorldStateChangeUnitAdded unit when !_cleanup && action != null && !unit.IsInitialWave && !unit.IsResumingRun
                    && !unit.IsPreSpawning && !unit.IsDead && unit.UnitData != null && !unit.UnitData.IsGroundGunk:
                    if (!units.GetHasEntity(owner)) break;
                    target = owner;
                    // Simulated spawns must not reserve real encounter numbers.
                    string summon = GameText.Key(unit.UnitData.NameKey);
                    if (!_preview)
                        summon = units.GetHasEntity(unit.UnitHandle) ? UnitNames.Get(unit.UnitHandle, _world, _library)
                            : IdentityNames.Unit(unit.UnitHandle, summon, _world);
                    return new CombatOutcome { Kind = "summoned", Id = unit.UnitData.Guid, Name = summon };
            }
            return null;
        }

        private CombatOutcome Totem(EntityHandle handle, out EntityHandle target, string position)
        {
            var db = _world.GetTotemDBRo();
            if (!db.TryGetCreatorUnitHandle(handle, out target) || !_world.GetUnitCombatDBRo().GetHasEntity(target)) target = _local;
            if (!db.TryGetTotemDataGuid(handle, out string id) || !_library.TryGetData<Data.TotemData>(id, out var data, false)) return null;
            return new CombatOutcome { Kind = position == null ? "destroyed" : "relocate",
                Id = id, Name = WorldObjectNames.Totem(data), Position = position };
        }
    }
}
