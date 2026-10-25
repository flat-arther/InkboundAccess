using System;
using System.Collections.Generic;
using FixedPointy;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine;
using Volatile;

namespace InkboundAccess.Exploration
{
    // Trace hypothetical held-key movement using the same body, collision solver,
    // navmesh projection, speed and timestep as the game. No movement is committed.
    internal static class MovementPrediction
    {
        // Grimdark's walk envelope: allow nearby corner detours, then widen with
        // forward distance. Judge displacement from the original key axis, not
        // individual collision steps, so shallow sliding can remain walkable.
        private const float HalfWidth = 1.5f;
        private static readonly float Widening = Mathf.Tan(20 * Mathf.Deg2Rad);

        internal static float Measure(FixVec2 origin, FixVec2 direction, float range)
        {
            var app = WorldModel.Application;
            var world = app.GetWorldClientRo().GetPredictedWorldStateRo();
            var player = NavigationCursor.Player;
            var board = world.GetWorldBoardDBRo();
            var navigation = app.GetWorldClientRo().GetNavigationRo();
            if (!navigation.TryGetNavMeshInstanceWithPointInBounds(origin, out var unusedMesh)) return range;
            var physics = ((WorldStatePhysics)world.GetPhysicsRo()).physicsSystemImpl;
            if (!physics.TryGetCollisionBodyForEntity(player, out var body) || body == null) return 0;
            var data = app.AssetLibrary.GetOrLoadGlobalGameData();
            bool combat = world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(player).IsValid;
            var stride = (combat ? data.GetPlayerCombatSpeed() : data.GetPlayerNonCombatSpeed()) * SimUpdateRate.UpdateRateFixed;
            if (stride <= Fix.Zero || range <= 0) return 0;

            // TestMoveEntityPosition restores the body's position but its collision
            // solver resets velocity/forces/dynamics on contact bodies and updates its
            // broadphase proxy. Preserve those too, including history and world timing.
            var saved = new List<BodyState>();
            foreach (var item in physics.Bodies) saved.Add(new BodyState(item));
            var oldTime = physics.DeltaTime;
            var oldElasticity = physics.Elasticity;
            var oldHistory = body.history;
            try
            {
                body.history = null;
                var position = origin;
                float progress = 0, bestProgress = 0;
                int stalled = 0;
                int stallLimit = (int)Math.Ceiling(2 / stride.ToFloat()) + 4;
                int limit = (int)Math.Ceiling(range / stride.ToFloat() * 6) + 20;
                for (int i = 0; i < limit; i++)
                {
                    bool ok = WorldEngineHelper.TestMoveEntityPosition(player, position, position + direction * stride,
                        SimUpdateRate.UpdateRateFixed, navigation, board, out var actual);
                    if (!ok) break;
                    var delta = actual - position;
                    // Match keyboard movement's rejection of backwards projection.
                    if (delta == FixVec2.Zero || delta.Dot(direction) < Fix.Zero) break;
                    position = actual;
                    var offset = position - origin;
                    var forward = offset.Dot(direction);
                    progress = forward.ToFloat();
                    float sideways = (offset - direction * forward).GetMagnitude().ToFloat();
                    if (sideways > HalfWidth + Mathf.Max(progress, 0) * Widening) break;
                    if (progress >= range) return range;
                    // A short sideways detour is fine; endless sideways motion or
                    // rounding noise must not keep a blocked prediction running.
                    if (progress > bestProgress + .05f) { bestProgress = progress; stalled = 0; }
                    else if (++stalled > stallLimit) break;
                }
                return Mathf.Clamp(progress, 0, range);
            }
            finally
            {
                foreach (var state in saved) state.Restore();
                body.history = oldHistory;
                physics.DeltaTime = oldTime;
                physics.Elasticity = oldElasticity;
                physics.dynamicBroadphase.UpdateBody(body);
            }
        }

        private readonly struct BodyState
        {
            private readonly VoltBody _body;
            private readonly FixVec2 _position, _velocity, _force, _bias;
            private readonly Fix _angle, _angularVelocity, _torque, _biasRotation, _mass, _inertia, _invMass, _invInertia;

            internal BodyState(VoltBody body)
            {
                _body = body; _position = body.Position; _angle = body.Angle;
                _velocity = body.LinearVelocity; _angularVelocity = body.AngularVelocity;
                _force = body.Force; _torque = body.Torque; _bias = body.BiasVelocity; _biasRotation = body.BiasRotation;
                _mass = body.Mass; _inertia = body.Inertia; _invMass = body.InvMass; _invInertia = body.InvInertia;
            }

            internal void Restore()
            {
                if (_body.Position != _position) _body.SetPosition(_position);
                if (_body.Angle != _angle) _body.SetRotation(_angle);
                _body.LinearVelocity = _velocity; _body.AngularVelocity = _angularVelocity;
                _body.Force = _force; _body.Torque = _torque;
                _body.BiasVelocity = _bias; _body.BiasRotation = _biasRotation;
                _body.Mass = _mass; _body.Inertia = _inertia; _body.InvMass = _invMass; _body.InvInertia = _invInertia;
            }
        }
    }
}
