using System;
using System.Collections.Generic;
using FixedPointy;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using InkboundAccess.UI;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.EcsEventSystem;
using UnityEngine;
using UnityEngine.InputSystem;
using Volatile;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Exploration
{
    internal static class NavigationCursor
    {
        private static Widget _widget;
        private static string _announcement, _stage;
        private static int _player = -1;
        private static bool _initialized;
        private static float _nextHover;
        private static float _nextObjects;
        private static List<ScanItem> _objects;
        private static readonly HashSet<int> Nearby = new HashSet<int>();
        private static readonly HashSet<int> CursorInside = new HashSet<int>();
        private static readonly CursorMotion Motion = new CursorMotion();
        private static readonly bool[] CursorHeld = new bool[4];
        private static readonly Key[] CursorKeys = new Key[4];
        private static readonly bool[] Walking = new bool[4];
        private static readonly Key[] WalkKeys = new Key[4];
        public static FixVec2 Position { get; private set; }
        public static bool FollowCursor { get; private set; }
        public static bool Active => WorldModel.Available && GameViewScreen.View.HasFocus
            && WorldModel.Application.Input.AppHasFocus && !WorldModel.Application.Input.IsInSkippableCutscene;
        public static bool Aiming => WorldModel.Available && WorldModel.Application.Targeting.GetIsTargeting();
        public static bool InCombat => WorldModel.Available && World.GetUnitCombatDBRo().GetCombatZoneEntityHandle(Player).IsValid;
        internal static WorldState.IReadonly World => WorldModel.Application.GetWorldClientRo().GetPredictedWorldStateRo();
        internal static EntityHandle Player => WorldModel.Application.GetNetworkRo().LocalEntityHandleInWorld;
        internal static FixVec2 PlayerPosition => World.GetWorldBoardDBRo().GetEntityPosition(Player);

        public static void Initialize()
        {
            _widget = GameViewScreen.View.AddChild(new Widget("navigation")
            {
                Role = "silent", Label = new Dynamic<string>(() => _announcement ?? Loc.T("nav.ready")),
                Hidden = new Dynamic<bool>(() => !WorldModel.Available),
            });
            var cursorKeys = new[] { Key.UpArrow, Key.DownArrow, Key.LeftArrow, Key.RightArrow };
            var cursorIds = new[] { "CursorNorth", "CursorSouth", "CursorWest", "CursorEast" };
            for (int i = 0; i < cursorKeys.Length; i++)
            {
                int direction = i;
                ModInput.RegisterGameAction(new InputBinding
                {
                    Id = cursorIds[i], Key = cursorKeys[i], Phase = InputPhase.Change,
                    Description = "nav.action." + cursorIds[i], When = e => WorldModel.Available,
                    Action = e =>
                    {
                        e.Prevent();
                        if (e.IsRepeat) return;
                        if (!InCombat)
                        {
                            if (e.Phase == InputPhase.Press) Announce(Loc.T("nav.cursor_combat_only"));
                            return;
                        }
                        Ensure();
                        CursorHeld[direction] = e.Phase == InputPhase.Press;
                        CursorKeys[direction] = e.Key;
                        if (CursorHeld[direction])
                        {
                            ScannerMovement.Clear();
                            WorldModel.Application.Input.CurrentInputDeviceMode = InputDeviceType.MouseKeyboard;
                        }
                    },
                });
            }
            Bind("CursorMove", Key.Backspace, () => Travel(), combatOnly: true);
            Bind("WorldConfirm", Key.Enter, Confirm, release: true);
            Bind("InteractHere", Key.F, ScannerMovement.InteractHere);
            Bind("WorldCancel", Key.Escape, Cancel);
            Bind("CursorReset", Key.C, () => { Ensure(); Place(PlayerPosition); Announce(Loc.T("nav.at_player")); });
            Bind("ListenerToggle", Key.V, () =>
            {
                Ensure(); FollowCursor = !FollowCursor;
                Announce(Loc.T(FollowCursor ? "nav.camera_cursor" : "nav.camera_player"));
            }, shift: true);
            Bind("CursorReadPosition", Key.K, ReadPosition);
            var keys = new[] { Key.W, Key.S, Key.A, Key.D };
            var ids = new[] { "MoveNorth", "MoveSouth", "MoveWest", "MoveEast" };
            for (int i = 0; i < keys.Length; i++)
            {
                int direction = i;
                ModInput.RegisterGameAction(new InputBinding
                {
                    Id = ids[i], Key = keys[i], Phase = InputPhase.Change, Description = "nav.action." + ids[i],
                    When = e => WorldModel.Available,
                    Action = e =>
                    {
                        e.Prevent();
                        if (e.IsRepeat) return;
                        Walking[direction] = e.Phase == InputPhase.Press;
                        WalkKeys[direction] = e.Key;
                        if (Walking[direction]) ScannerMovement.Clear();
                    },
                });
            }
            for (int i = 0; i < 5; i++)
            {
                int slot = i;
                Bind("AimAbility" + (i + 1), (Key)((int)Key.Digit1 + i), () => SelectAbility(slot));
            }
            Bind("WorldEndTurn", Key.T, () =>
            {
                ScannerMovement.Clear();
                if (InCombat && WorldModel.Application.Movement.IsPlayerTurn)
                    WorldModel.Application.EventSystemState.AddEvent(EventEndCombatTurn.Create());
            });
            ModInput.Reset.Subscribe(e => ClearMotion());
            UIManager.Instance.OnFocusChanged.Subscribe(e => { if (!GameViewScreen.View.HasFocus) ClearMotion(); });
            if (Plugin.Audio != null) Plugin.Audio.Listener = ModListenerPosition;
        }

        private static void Bind(string id, Key key, Action action, bool shift = false, bool ctrl = false, bool repeats = false, bool release = false, bool combatOnly = false)
        {
            ModInput.RegisterGameAction(new InputBinding
            {
                Id = id, Key = key, Shift = shift, Ctrl = ctrl, Phase = release ? InputPhase.Release : InputPhase.Press,
                Description = "nav.action." + id,
                When = e => WorldModel.Available,
                Action = e =>
                {
                    e.Prevent();
                    if (!repeats && e.IsRepeat) return;
                    if (combatOnly && !InCombat)
                    {
                        if (!e.IsRepeat) Announce(Loc.T("nav.cursor_combat_only"));
                        return;
                    }
                    try { Ensure(); action(); }
                    catch (Exception error) { ClearMotion(); Plugin.Log.LogError($"[navigation:{id}] {error}"); Announce(Loc.T("nav.error")); }
                },
            });
        }

        internal static void Announce(string text, bool interrupt = true)
        {
            _announcement = text;
            if (!Active) return;
            _widget.Focus(announce: false);
            _widget.Announce(interrupt: interrupt);
        }

        private static void ClearMotion()
        {
            Array.Clear(Walking, 0, Walking.Length);
            Array.Clear(CursorHeld, 0, CursorHeld.Length);
            Motion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
            ScannerMovement.Clear();
            CursorTargeting.CancelPending();
        }

        private static void Ensure()
        {
            string stage = World.GetWorldGenerationDBRo().GetStageGuid();
            if (_initialized && _stage == stage && _player == Player.Handle) return;
            ClearMotion();
            _stage = stage; _player = Player.Handle; _initialized = true;
            Position = PlayerPosition; FollowCursor = false;
            Motion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
            CursorInside.Clear();
            _objects = null;
            Nearby.Clear();
        }

        public static void Tick()
        {
            if (!WorldModel.Available)
            {
                if (_initialized) ClearMotion();
                _initialized = false; FollowCursor = false;
                Nearby.Clear();
                return;
            }
            Ensure();
            if (!InCombat)
            {
                Position = PlayerPosition; CursorInside.Clear();
                Array.Clear(CursorHeld, 0, CursorHeld.Length);
                Motion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
            }
            for (int i = 0; i < Walking.Length; i++)
                if (Walking[i] && !ModInput.IsPressed(WalkKeys[i])) Walking[i] = false;
            if (!Active) { ClearMotion(); return; }
            for (int i = 0; i < CursorHeld.Length; i++)
                if (CursorHeld[i] && !ModInput.IsPressed(CursorKeys[i])) CursorHeld[i] = false;
            if (InCombat)
            {
                var before = Position;
                Motion.Advance((CursorHeld[3] ? 1 : 0) - (CursorHeld[2] ? 1 : 0),
                    (CursorHeld[0] ? 1 : 0) - (CursorHeld[1] ? 1 : 0), Math.Min(Time.unscaledDeltaTime, .1f));
                Position = new FixVec2(((float)Motion.X).ToFix(), ((float)Motion.Z).ToFix());
                if (Position != before) DetectCursor(before, Position);
            }
            if (Time.unscaledTime >= _nextHover)
            {
                _nextHover = Time.unscaledTime + .15f;
                if (InCombat) DetectCursor(Position, Position);
                UpdateNearby();
            }
        }

        internal static Vector2 WalkDirection => Active
            ? new Vector2((Walking[3] ? 1 : 0) - (Walking[2] ? 1 : 0), (Walking[0] ? 1 : 0) - (Walking[1] ? 1 : 0)).normalized
            : Vector2.zero;

        internal static void Place(FixVec2 position)
        {
            Ensure(); ScannerMovement.Clear(); Position = InCombat ? position : PlayerPosition;
            Array.Clear(CursorHeld, 0, CursorHeld.Length);
            Motion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
            if (InCombat) DetectCursor(Position, Position);
            WorldModel.Application.Input.CurrentInputDeviceMode = InputDeviceType.MouseKeyboard;
        }

        public static void ScannerTarget(ScanItem target)
        {
            var destination = new FixVec2(target.Position.x.ToFix(), target.Position.z.ToFix());
            if (!InCombat) ScannerMovement.Request(destination, target);
            else { Place(destination); ReadPosition(); }
        }

        private static List<ScanItem> Objects()
        {
            if (_objects == null || Time.unscaledTime >= _nextObjects)
            {
                _objects = WorldModel.Collect(out var unused);
                _nextObjects = Time.unscaledTime + .15f;
            }
            return _objects;
        }

        private static void UpdateNearby()
        {
            var current = new HashSet<int>();
            var entered = new List<string>();
            foreach (var item in Objects())
            {
                if (!ScannerMovement.IsAvailableInRange(new EntityHandle(item.Id))) continue;
                current.Add(item.Id);
                if (!Nearby.Contains(item.Id)) entered.Add(item.Name);
            }
            Nearby.Clear();
            Nearby.UnionWith(current);
            if (entered.Count > 0)
                Announce(Loc.T("nav.in_range", new { name = string.Join(", ", entered) }), interrupt: false);
        }

        private static ScanItem Hit()
        {
            var objects = Objects();
            var contacts = new List<EntityHandle>();
            World.GetPhysicsRo().OverlapPointCollision2D(Position, contacts);
            ScanItem best = null;
            float distance = float.MaxValue;
            foreach (var item in objects)
            {
                var handle = new EntityHandle(item.Id);
                if (!World.GetEntityDBRo().GetHasEntity(handle)) continue;
                var type = World.GetEntityDBRo().GetEntityType(handle);
                // Zones and ground hazards are deliberately left for the zone navigation work.
                if (type == EntityType.CombatZone || item.In("combat.ground") || item.In("combat.blight")) continue;
                var point = new Vector2(item.Position.x, item.Position.z);
                float d = (point - Position.ToVector2()).sqrMagnitude;
                float radius = type == EntityType.Unit ? World.GetUnitCombatDBRo().GetTargetingRadius(handle).ToFloat() : .35f;
                if (!contacts.Contains(handle) && d > radius * radius) continue;
                if (d < distance) { best = item; distance = d; }
            }
            return best;
        }

        private static void DetectCursor(FixVec2 from, FixVec2 to)
        {
            var physics = (WorldStatePhysics)World.GetPhysicsRo();
            var contacts = new List<EntityHandle>();
            physics.OverlapPointCollision2D(to, contacts);
            var inside = new HashSet<int>();
            var entries = new List<Tuple<double, ScanItem>>();
            double length = (to - from).GetMagnitude().ToFloat();
            foreach (var item in Objects())
            {
                var entity = new EntityHandle(item.Id);
                if (!World.GetEntityDBRo().GetHasEntity(entity) || item.In("combat.ground")
                    || item.In("combat.blight")) continue;
                var type = World.GetEntityDBRo().GetEntityType(entity);
                if (type == EntityType.CombatZone) continue;
                var centre = World.GetWorldBoardDBRo().GetEntityPosition(entity);
                double radius = type == EntityType.Unit ? World.GetUnitCombatDBRo().GetTargetingRadius(entity).ToFloat() : .35;
                bool endInside = contacts.Contains(entity) || CursorMotion.CircleEntry(to.X.ToFloat(), to.Y.ToFloat(),
                    to.X.ToFloat(), to.Y.ToFloat(), centre.X.ToFloat(), centre.Y.ToFloat(), radius, out var unused);
                if (endInside) inside.Add(item.Id);
                if (CursorInside.Contains(item.Id)) continue;
                bool crossed = CursorMotion.CircleEntry(from.X.ToFloat(), from.Y.ToFloat(), to.X.ToFloat(), to.Y.ToFloat(),
                    centre.X.ToFloat(), centre.Y.ToFloat(), radius, out double fraction);
                if (length > 0 && physics.physicsSystemImpl.TryGetCollisionBodyForEntity(entity, out var body) && body != null)
                {
                    var ray = new VoltRayCast(from, to);
                    var result = new ShinyShoe.Ares.RaycastResult();
                    if (body.RayCast(ref ray, ref result, 0))
                    {
                        double bodyFraction = Math.Max(0, Math.Min(1, result.Distance.ToFloat() / length));
                        fraction = crossed ? Math.Min(fraction, bodyFraction) : bodyFraction;
                        crossed = true;
                    }
                }
                if (crossed || endInside) entries.Add(Tuple.Create(fraction, item));
            }
            CursorInside.Clear(); CursorInside.UnionWith(inside);
            if (entries.Count == 0) return;
            entries.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            var names = new List<string>();
            foreach (var entry in entries) names.Add(entry.Item2.Name);
            Announce(Loc.T("nav.object", new { name = string.Join(", ", names) }), interrupt: false);
        }

        private static void Travel()
        {
            if (!InCombat) return;
            if (Aiming) { Announce(Loc.T("nav.finish_aiming")); return; }
            ScannerMovement.Request(Position, Hit());
        }

        private static void Confirm()
        {
            if (Aiming) { CursorTargeting.Confirm(); return; }
            ScannerMovement.InteractHere();
        }

        private static void SelectAbility(int slot)
        {
            ScannerMovement.Clear();
            var app = WorldModel.Application;
            app.Input.CurrentInputDeviceMode = InputDeviceType.MouseKeyboard;
            var ability = World.GetAbilityDBRo().GetAbilityInUseAtLocationIndex(Player, slot);
            if (!ability.IsValid) { Announce(Loc.T("nav.no_ability")); return; }
            if (!CanPlay(ability)) { Announce(Loc.T("nav.ability_unavailable")); return; }
            app.EventSystemState.AddEvent(EventAbilityDeactivate.Create(simForcedDeactivation: false));
            app.EventSystemState.AddEvent(EventAbilityActivate.Create(ability));
            AbilityDBHelper.TryGetAbilityInUse(Player, ability, World.GetAbilityDBRo(), app.AssetLibrary, out var data);
            GameText.Localization = app.GetLocalizationRo();
            Announce(Loc.T("nav.aiming", new { name = GameText.Key(data.NameKey) }));
        }

        internal static bool CanPlay(Handle<AbilityInUse> ability)
        {
            var app = WorldModel.Application;
            var units = World.GetUnitCombatDBRo();
            return Active && InCombat && WorldEngineHelper.GetTurnPhase(World, Player) == TurnPhase.PlayerTurn
                && !units.GetHasEndedTurnState(Player) && !units.GetIsDead(Player)
                && !app.Targeting.IsTargetingBeginLocked && !app.Targeting.IsTargetingFinalizeLocked
                && !app.Targeting.CinematicIsPlaying && !app.GamepadUIContextSystem.Mode.BlocksWorldInputs()
                && AbilityDBHelper.TryGetAbilityInUse(Player, ability, World.GetAbilityDBRo(), app.AssetLibrary, out var data)
                && UnitResourceDBHelper.CanPlayAbility(data, ability, World.GetAbilityDBRo(), World.GetUnitResourceDBRo(), units, Player, out var costs);
        }

        private static void Cancel()
        {
            ClearMotion();
            if (Aiming) WorldModel.Application.EventSystemState.AddEvent(EventAbilityDeactivate.Create(simForcedDeactivation: false));
            Announce(Loc.T("nav.cancelled"));
        }

        private static void ReadPosition()
        {
            if (!InCombat) Position = PlayerPosition;
            var delta = Position - PlayerPosition;
            var hit = Hit();
            Announce(Loc.T(hit == null ? "nav.position" : "nav.object_position", new
            {
                name = hit?.Name, distance = Spatial.Meters(delta.GetMagnitude().ToFloat()),
                direction = Spatial.Direction(delta.X.ToFloat(), delta.Y.ToFloat()),
            }));
        }

        internal static FixVec2 AudioCenter => FollowCursor && InCombat ? Position : PlayerPosition;

        private static Vector3? ModListenerPosition()
        {
            if (!WorldModel.Available || !_initialized) return null;
            return AudioCenter.FixVec2ToVector3();
        }

    }
}
