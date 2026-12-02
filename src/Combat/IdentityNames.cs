using System;
using System.Collections.Generic;
using InkboundAccess.Localization;
using ShinyShoe;
using ShinyShoe.Ares;

namespace InkboundAccess.Combat
{
    // The first holder of a name reads plain; later ones read "Name 2", "Name 3".
    // Units count up within an encounter and reset at combat end (see UnitNames).
    // Other objects free their number once they are gone. Stage changes reset both.
    internal static class IdentityNames
    {
        private static readonly IdentityNumbers Units = new IdentityNumbers();
        private static readonly ReusableIdentityNumbers Objects = new ReusableIdentityNumbers();
        private static readonly Dictionary<int, EntityHandle> ObjectHandles = new Dictionary<int, EntityHandle>();
        private static string _stage;

        internal static string Unit(EntityHandle entity, string name, WorldState.IReadonly world)
        {
            if (string.IsNullOrWhiteSpace(name)) return name;
            CheckStage(world);
            return Format(name, Units.Get(entity.Handle, TextUtil.StripRichText(name)));
        }

        internal static string Object(EntityHandle entity, string name, WorldState.IReadonly world,
            Func<EntityHandle, bool> present)
        {
            if (string.IsNullOrWhiteSpace(name)) return name;
            CheckStage(world);
            ObjectHandles[entity.Handle] = entity;
            int number = Objects.Get(entity.Handle, TextUtil.StripRichText(name), id =>
            {
                if (ObjectHandles.TryGetValue(id, out var handle) && present(handle)) return true;
                ObjectHandles.Remove(id);
                return false;
            });
            return Format(name, number);
        }

        internal static void ResetUnits() => Units.Clear();

        private static void CheckStage(WorldState.IReadonly world)
        {
            string stage = world.GetWorldGenerationDBRo().GetStageGuid();
            if (_stage == stage) return;
            _stage = stage;
            Units.Clear();
            Objects.Clear();
            ObjectHandles.Clear();
        }

        private static string Format(string name, int number)
            => number <= 1 ? name : Loc.T("object.identity", new { name, id = number });
    }
}
