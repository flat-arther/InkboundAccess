using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FixedPointy;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;

namespace InkboundAccess.Combat
{
    /// <summary>Shared names and concise native dimensions for targeting, scanner and hazard readouts.</summary>
    internal static class ZoneShapeText
    {
        private static string Number(double value) => value.ToString("0.#", CultureInfo.CurrentCulture);

        internal static string Name(Data.TargetInfo.IReadonly info, bool aura = false)
        {
            if (aura) return Loc.T("zone.name.aura");
            string key;
            switch (info?.GetRangeMode())
            {
                case RangeMode.TeamImmediate: key = "team_wide"; break;
                case RangeMode.Cone: case RangeMode.DynamicCone:
                    key = info.GetWidth().ToFloat() >= 360
                        ? (info.GetRangeRo().GetMinRange() > Fix.Zero ? "ring" : "aura") : "cone"; break;
                case RangeMode.DynamicTorus: key = "ring"; break;
                case RangeMode.TotemRadialDistance: key = "aura"; break;
                case RangeMode.RadialDistance: case RangeMode.EnemyRadialDistance: case RangeMode.DynamicEnemyRadialDistance:
                    key = "circle"; break;
                case RangeMode.ScaledRadialDistance: key = "banded_circle"; break;
                case RangeMode.StraightLine: case RangeMode.StraightLineVariableRange: case RangeMode.DynamicStraightLine:
                case RangeMode.RuhnstoneStraightLineTargetLimit: case RangeMode.SecondaryStraightLine: key = "line"; break;
                case RangeMode.SkillShot: case RangeMode.SecondarySkillshot: key = "projectile"; break;
                default: key = "area"; break;
            }
            return Loc.T("zone.name." + key);
        }

        /// <summary>A hazard's shape from its targeting alone. A DirectUnit hazard such as a blight
        /// pool covers a circle (or ring) around its caster; for bindings DirectUnit is a single target.</summary>
        internal static string HazardName(Data.TargetInfo.IReadonly info)
            => info?.GetRangeMode() == RangeMode.DirectUnit
                ? Loc.T(info.GetRangeRo().GetMinRange() > Fix.Zero ? "zone.name.ring" : "zone.name.circle")
                : Name(info);

        internal static string ResolvedName(HazardShape shape, Data.TargetInfo.IReadonly info, bool aura = false)
        {
            if (shape != null && IsRing(shape, info)) return Loc.T("zone.name.ring");
            if (aura || shape == null) return Name(info, aura);
            if (info?.GetRangeMode() == RangeMode.DirectUnit) return Loc.T("zone.name.circle");
            if (info != null) return Name(info);
            return Loc.T("zone.name." + (shape.Kind == HazardShape.ShapeKind.Rectangle ? "line"
                : shape.Kind == HazardShape.ShapeKind.Sector ? (shape.Width >= 360 ? "aura" : "cone") : "circle"));
        }

        /// <summary>Named resolved geometry, e.g. "Line 8 meters, 2 wide".</summary>
        internal static string Describe(HazardShape shape, Data.TargetInfo.IReadonly info = null, bool aura = false, bool facing = true)
            => Resolved(shape, info, facing, aura, named: true);

        /// <summary>Resolved geometry without the shape name, for scanner entries whose label already names it.</summary>
        internal static string Dimensions(HazardShape shape, Data.TargetInfo.IReadonly info = null, bool facing = true)
            => Resolved(shape, info, facing, aura: false, named: false);

        // A DirectUnit ground footprint uses the ring geometry even when its center is covered.
        private static bool IsRing(HazardShape shape, Data.TargetInfo.IReadonly info)
            => (shape.Kind == HazardShape.ShapeKind.Ring && (shape.Inner > 0 || info?.GetRangeMode() != RangeMode.DirectUnit))
            || (shape.Kind == HazardShape.ShapeKind.Sector && shape.Width >= 360 && shape.Inner > 0);

        // Resolved geometry: the actual drawn length, with its world facing.
        private static string Resolved(HazardShape shape, Data.TargetInfo.IReadonly info, bool facing, bool aura, bool named)
        {
            var parts = new List<Message>();
            var mode = info?.GetRangeMode();
            if (!named) parts.Add(Size(shape, info));
            else if (IsRing(shape, info))
                parts.Add(Text("zone.ring", new { inner = Number(shape.Inner), outer = Number(shape.Outer) }));
            else if (shape.Kind == HazardShape.ShapeKind.Rectangle)
            {
                bool projectile = mode == RangeMode.SkillShot || mode == RangeMode.SecondarySkillshot;
                parts.Add(Text(projectile ? "zone.projectile" : "zone.line", new
                    { length = Number(ZoneBoundary.Length(shape.End - shape.Center)), width = Number(shape.Width) }));
            }
            else if (shape.Kind == HazardShape.ShapeKind.Sector && shape.Width < 360)
                parts.Add(Cone(shape.Width, shape.Inner, shape.Outer));
            else if (mode == RangeMode.TotemRadialDistance)
                parts.Add(Text("zone.aura_totem", new { radius = Number(shape.Outer) }));
            else if (aura || shape.Kind == HazardShape.ShapeKind.Sector)
                parts.Add(Text("zone.aura", new { radius = Number(shape.Outer) }));
            else parts.Add(Text(mode == RangeMode.ScaledRadialDistance ? "zone.banded_circle" : "zone.circle",
                new { radius = Number(shape.Outer) }));
            if (shape.Kind == HazardShape.ShapeKind.Rectangle)
            {
                if (mode == RangeMode.SkillShot) parts.Add(Text("zone.first_unit"));
                else if (mode == RangeMode.SecondarySkillshot) parts.Add(Text("zone.first_unit_past_target"));
                else if (mode == RangeMode.RuhnstoneStraightLineTargetLimit) parts.Add(Text("zone.stops_first_unit"));
            }
            if (facing && (shape.Kind == HazardShape.ShapeKind.Rectangle || (shape.Kind == HazardShape.ShapeKind.Sector && shape.Width < 360)))
            {
                var direction = shape.Kind == HazardShape.ShapeKind.Rectangle ? shape.End - shape.Center : shape.End;
                if (ZoneBoundary.Length(direction) > 1e-10)
                {
                    double degrees = (Math.Atan2(direction.X, direction.Z) * 180 / Math.PI + 360) % 360;
                    parts.Add(Text("zone.facing", new { direction = Spatial.Direction(direction.X, direction.Z), degrees = Number(degrees) }));
                }
                else parts.Add(Text("zone.facing_unavailable"));
            }
            parts.AddRange(Bands(info));
            return Message.Join("\n", parts.ToArray()).Resolve();
        }

        /// <summary>
        /// The casting totem's name when the game casts this shape from a totem
        /// (TotemHelper.TryGetCasterOrTotemEntityHandle); null when it starts at the caster.
        /// </summary>
        internal static string Origin(Data.TargetInfo.IReadonly info)
            => info != null && !info.IsTotemAura && info.GetRangeMode().IsTotemTypeSupported()
                && info.TryGetCastFromTotemType(out var totem) ? WorldObjectNames.Totem(totem) : null;

        internal static string AimOrigin(Data.TargetInfo.IReadonly info, bool own, bool followUp)
            => own && !followUp ? Origin(info) ?? Loc.T("zone.you") : null;

        // Binding/scanner descriptions have an intended maximum reach but no fixed world facing.
        // Resolved zones use TelegraphBoundary.TryShape and Describe with the actual native geometry.
        // Own shapes are described relative to the player ("around you", "of you", "past cursor") and
        // name a casting totem in the shape line. Fixed lengths read as plain sizes; lengths that follow
        // the cursor read "up to" or "from … to". A follow-up shape is positioned by its first shape, so
        // it has no origin or placement range of its own.
        internal static string Targeting(Data.TargetInfo.IReadonly info, int index, bool includePlacement = true,
            WorldState.IReadonly world = null, EntityHandle owner = default, FixVec2 target = default, bool own = false,
            bool followUp = false)
        {
            double min = info.GetRangeRo().GetMinRange().ToFloat(), max = info.GetRangeRo().GetMaxRange().ToFloat();
            double width = info.GetWidth().ToFloat();
            var mode = info.GetRangeMode();
            if (mode == RangeMode.TeamImmediate) return own ? Loc.T("binding.shape.team") : Name(info);
            if (mode == RangeMode.DynamicCone || mode == RangeMode.DynamicStraightLine || mode == RangeMode.DynamicEnemyRadialDistance)
            {
                // Arc parameters are an arena angle and percentage, not meters.
                if (world != null && owner.IsValid && TelegraphBoundary.TryShape(world, owner, info, target, out var resolved))
                    return Describe(resolved, info, facing: false);
                return Message.Join("\n", Message.Raw(Name(info)), Text("zone.dimensions_unavailable")).Resolve();
            }
            var parts = new List<Message>();
            string w = Number(width);
            string origin = AimOrigin(info, own, followUp);
            bool place = includePlacement && !followUp;
            switch (mode)
            {
                case RangeMode.RadialDistance:
                    parts.Add(Text(origin != null ? "zone.circle_cursor" : "zone.circle", new { radius = Number(width / 2) }));
                    if (place) parts.Add(Within(min, max, own));
                    break;
                case RangeMode.TotemRadialDistance:
                {
                    string totem = info.TryGetCastFromTotemType(out var data) ? WorldObjectNames.Totem(data) : null;
                    parts.Add(totem != null ? Text("zone.aura_around", new { origin = totem, radius = Number(width / 2) })
                        : Text("zone.aura_totem", new { radius = Number(width / 2) }));
                    break;
                }
                case RangeMode.EnemyRadialDistance:
                    parts.Add(Text("zone.circle", new { radius = Number(width) })); break;
                case RangeMode.ScaledRadialDistance:
                    // Without a casting distance the circle is centered on its caster.
                    parts.Add(Text(origin == null ? "zone.banded_circle" : max <= 0 ? "zone.banded_circle_you" : "zone.banded_circle_cursor",
                        new { radius = Number(width) }));
                    if (place && max > 0) parts.Add(Within(min, max, own));
                    break;
                case RangeMode.DynamicTorus:
                {
                    var values = info.GetTargetingParamsFixVec2();
                    if (index < 0 || index >= values.Count) return Loc.T("zone.unknown");
                    parts.Add(Text(own ? "zone.ring_you" : "zone.ring",
                        new { inner = Number(values[index].X.ToFloat()), outer = Number(values[index].Y.ToFloat()) }));
                    break;
                }
                case RangeMode.Cone:
                    if (width < 360)
                    {
                        parts.Add(origin == null ? Cone(width, 0, max)
                            : Text("zone.cone_cursor", new { angle = w, reach = Number(max) }));
                        AddGap(parts, min, origin);
                    }
                    else if (min > 0) parts.Add(Text(own ? "zone.ring_you" : "zone.ring", new { inner = Number(min), outer = Number(max) }));
                    else parts.Add(Text(own ? "zone.aura_you" : "zone.aura", new { radius = Number(max) }));
                    break;
                case RangeMode.StraightLine:
                    parts.Add(Fixed("zone.line", origin, max - min, w));
                    AddGap(parts, min, origin);
                    break;
                case RangeMode.StraightLineVariableRange:
                    // The line ends at the cursor, clamped between the minimum and maximum range.
                    parts.Add(min > 0
                        ? Text(origin != null ? "zone.line_range_from" : "zone.line_range", new { origin, min = Number(min), max = Number(max), width = w })
                        : Text(origin != null ? "zone.line_up_to_from" : "zone.line_up_to", new { origin, max = Number(max), width = w }));
                    break;
                case RangeMode.RuhnstoneStraightLineTargetLimit:
                    parts.Add(Text(origin == null ? "zone.line_up_to" : "zone.charge", new { max = Number(max - min), width = w }));
                    AddGap(parts, min, origin);
                    parts.Add(Text("zone.stops_first_unit"));
                    break;
                case RangeMode.SkillShot:
                    parts.Add(Fixed("zone.projectile", origin, max - min, w));
                    AddGap(parts, min, origin);
                    parts.Add(Text("zone.first_unit"));
                    break;
                case RangeMode.SecondaryStraightLine:
                case RangeMode.SecondarySkillshot:
                {
                    // Continues from the target point, away from the caster (TargetSelector.FindTargetPosition).
                    // As a follow-up, the "Past …" prefix names that point.
                    bool projectile = mode == RangeMode.SecondarySkillshot;
                    string anchor = own ? "cursor" : "target";
                    string key = (projectile ? "zone.projectile" : "zone.line") + (followUp ? "" : "_past_" + anchor);
                    parts.Add(Text(key, new { length = Number(max - min), width = w }));
                    if (min > 0 && origin != null) parts.Add(Text("zone.starts_past_cursor", new { min = Number(min) }));
                    else AddGap(parts, min);
                    if (projectile) parts.Add(Text(followUp ? "zone.first_unit" : "zone.first_unit_past_" + anchor));
                    break;
                }
                default: return null;
            }
            parts.AddRange(Bands(info));
            return Message.Join("\n", parts.ToArray()).Resolve();
        }

        private static Message Fixed(string key, string origin, double length, string width)
            => Text(origin != null ? key + "_from" : key, new { origin, length = Number(length), width });

        /// <summary>A fixed shape whose area begins past a minimum range.</summary>
        internal static void AddGap(List<Message> parts, double min, string origin = null)
        {
            if (min > 0) parts.Add(Text(origin == null ? "zone.starts_out" : "zone.starts_from", new { origin, min = Number(min) }));
        }

        private static Message Size(HazardShape shape, Data.TargetInfo.IReadonly info)
        {
            if (IsRing(shape, info))
                return Text("zone.size.ring", new { inner = Number(shape.Inner), outer = Number(shape.Outer) });
            if (shape.Kind == HazardShape.ShapeKind.Rectangle)
                return Text("zone.size.line", new { length = Number(ZoneBoundary.Length(shape.End - shape.Center)), width = Number(shape.Width) });
            if (shape.Kind == HazardShape.ShapeKind.Sector && shape.Width < 360)
                return shape.Inner > 0
                    ? Text("zone.size.cone_span", new { angle = Number(shape.Width), min = Number(shape.Inner), reach = Number(shape.Outer) })
                    : Text("zone.size.cone", new { angle = Number(shape.Width), reach = Number(shape.Outer) });
            return Text("zone.size.radius", new { radius = Number(shape.Outer) });
        }

        private static Message Text(string key, object args = null) => Message.Raw(Loc.T(key, args));

        private static Message Cone(double angle, double min, double reach) => min > 0
            ? Text("zone.cone_span", new { angle = Number(angle), min = Number(min), reach = Number(reach) })
            : Text("zone.cone", new { angle = Number(angle), reach = Number(reach) });

        // Placement range is measured from the caster: the player for own bindings.
        private static Message Within(double min, double max, bool own)
        {
            string anchor = own ? "_you" : "_caster";
            return min > 0
                ? Text("zone.within_span" + anchor, new { min = Number(min), range = Number(max) })
                : Text("zone.within" + anchor, new { range = Number(max) });
        }

        // Matches DamageHelper.GetAppliedScaledDistanceSegments: bands are measured from the caster
        // in fractions of the targeting width; the multiplier falls with distance unless reversed.
        private static IEnumerable<Message> Bands(Data.TargetInfo.IReadonly info)
        {
            if (info == null || !info.UseDistanceDamageScaling || info.NumSegments <= 1) yield break;
            double width = info.GetWidth().ToFloat();
            var boundaries = (info.UseCustomSegments ? info.CustomSegments.Select(p => width * p / 100.0)
                : Enumerable.Range(1, info.NumSegments - 1).Select(i => width * i / info.NumSegments))
                .Select(p => Message.Raw(Number(p))).ToArray();
            if (boundaries.Length == 0) yield break;
            var list = boundaries.Length < 2 ? boundaries[0] : Message.Localized(Loc.Table,
                boundaries.Length == 2 ? "log.list_pair" : "log.list_last", new
                { head = Message.Join(", ", boundaries.Take(boundaries.Length - 1).ToArray()), tail = boundaries.Last() });
            yield return Message.Localized(Loc.Table, "zone.bands", new Dictionary<string, Message> { ["boundaries"] = list });
            var low = info.ScaledMinMultiplier;
            var high = info.ScaledMaxMultiplier;
            if (low != high) yield return Text(high > low ? "zone.stronger_close" : "zone.stronger_far");
        }
    }
}
