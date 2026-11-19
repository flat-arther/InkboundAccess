using FixedPointy;
using ShinyShoe;
using ShinyShoe.Ares;

namespace InkboundAccess.Exploration
{
    internal readonly struct CombatArea
    {
        internal readonly EntityHandle Zone;
        private readonly FixVec2 _center;
        private readonly Fix _radius;

        private CombatArea(EntityHandle zone, FixVec2 center, Fix radius)
        {
            Zone = zone;
            _center = center;
            _radius = radius;
        }

        internal static CombatArea ForPlayer(WorldState.IReadonly world, EntityHandle player)
        {
            var zone = world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(player);
            var board = world.GetWorldBoardDBRo();
            var zones = world.GetCombatZoneDBRo();
            if (!zone.IsValid || !board.GetHasEntity(zone) || !zones.GetHasEntity(zone)) return default;
            return new CombatArea(zone, board.GetEntityPosition(zone), zones.GetFenceRadius(zone));
        }

        internal bool Active => _radius > Fix.Zero;

        internal bool Allows(FixVec2 position) => !Active || (position - _center).GetMagnitude() <= _radius;
    }
}
