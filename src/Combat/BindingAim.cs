using System;
using FixedPointy;
using ShinyShoe;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Combat
{
    /// <summary>Identity of the binding, turn, caster and coordinates behind a preview or read request.</summary>
    internal sealed class BindingAim
    {
        private readonly int _ability, _player, _index;
        private readonly string _id, _stage;
        private readonly int _turn;
        private readonly EntityHandle _zone;
        private readonly EntityHandle _caster;
        private readonly FixVec2 _pointer, _origin;
        private readonly Data.TargetInfo.IReadonly _info;

        internal BindingAim(TargetingSystem.State.IReadonly targeting, WorldState.IReadonly world)
        {
            var player = targeting.GetEntityHandle();
            _ability = targeting.AbilityHandle.RawInt;
            _player = player.Handle;
            _id = targeting.AbilityId;
            _stage = world.GetWorldGenerationDBRo().GetStageGuid();
            _zone = world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(player);
            _turn = world.GetCombatZoneDBRo().TryGetCombatStateRo(_zone, out var combat)
                ? combat.GetTurnPhaseStateMachineRo().GetCurrentTurn() : -1;
            _info = targeting.GetTargetInfo();
            TotemHelper.TryGetCasterOrTotemEntityHandle(_info, player, world.GetTotemDBRo(), out _caster);
            _pointer = targeting.GetPointerPos();
            _origin = _caster.IsValid ? world.GetWorldBoardDBRo().GetEntityPosition(_caster) : FixVec2.Zero;
            _index = world.GetUnitCombatDBRo().GetDynamicTargetingIndex(player);
        }

        internal bool Matches(TargetingSystem.State.IReadonly targeting, WorldState.IReadonly world, bool checkPointer = true, bool moving = false)
        {
            if (_ability != targeting.AbilityHandle.RawInt || _id != targeting.AbilityId
                || _player != targeting.GetEntityHandle().Handle || (checkPointer && _pointer != targeting.GetPointerPos())
                || !ReferenceEquals(_info, targeting.GetTargetInfo())
                || _stage != world.GetWorldGenerationDBRo().GetStageGuid()) return false;
            if (_zone != world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(targeting.GetEntityHandle())
                || !world.GetCombatZoneDBRo().TryGetCombatStateRo(_zone, out var combat)
                || combat.GetTurnPhaseStateMachineRo().GetCurrentTurn() != _turn) return false;
            TotemHelper.TryGetCasterOrTotemEntityHandle(_info, targeting.GetEntityHandle(), world.GetTotemDBRo(), out var caster);
            return caster == _caster && (moving || caster.IsInvalid || _origin == world.GetWorldBoardDBRo().GetEntityPosition(caster))
                && _index == world.GetUnitCombatDBRo().GetDynamicTargetingIndex(targeting.GetEntityHandle());
        }
    }
}
