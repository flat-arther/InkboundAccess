using InkboundAccess.Combat;
using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using FixedPointy;
using HarmonyLib;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using InkboundAccess.UI;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.Ares.Navigation;
using ShinyShoe.EcsEventSystem;
using UnityEngine;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Exploration
{
    internal static class NavigationCursor
    {
        private static Widget _widget;
        private static string _announcement, _stage;
        private static int _hoveredId = -1;
        private static int _soundObjectId = -1;
        private static string _hoveredText, _hoveredHealth, _hoveredPreview;
        private static int _player = -1;
        private static bool _initialized;
        private static float _nextHover;
        private static float _nextObjects;
        private static List<ScanItem> _objects;
        private static int _interactionTargetId = -1;
        private static int? _travelZoneId;
        private static FixVec2 _travelZonePosition;
        private static string _interactionTargetText;
        private static readonly CursorFeedback Feedback = new CursorFeedback();
        private static readonly CursorMotion Motion = new CursorMotion();
        private static readonly PolarCursorMotion PolarMotion = new PolarCursorMotion();
        private static ConfigEntry<bool> _polar;
        private static ConfigEntry<bool> _aimRelativeWalking;
        private static ConfigEntry<bool> _followCursorWhileAiming;
        private static ConfigEntry<bool> _useCastingOriginForCursorDistance;
        private static ConfigEntry<bool> _useCursorOriginForScannerDistance;
        private static ConfigEntry<bool> _followReviewCursor;
        internal static bool FollowReviewCursor => _followReviewCursor.Value;
        private static bool _followCursor;
        private static bool? _aimFollowOverride;
        private static readonly CursorAnchor Anchor = new CursorAnchor();
        private static bool _wasAiming;
        private static bool _wasInCombat;
        private static bool _teleported;
        private static int _polarReadout = 3; // distance=1, angle=2; track input rather than quantization noise.
        private static FixVec2? _polarOrigin;
        internal static bool PolarMode => _polar.Value && Aiming;
        internal static int PolarReadout => _polarReadout;
        internal static double PolarHeading => PolarMotion.Heading;
        internal static void ConsumePolarReadout() { _polarReadout = 0; }
        private static readonly bool[] CursorFine = new bool[4];
        private static readonly bool[] CursorHeld = new bool[4];
        private static readonly Key[] CursorKeys = new Key[4];
        private static readonly float[] NextPolarStep = new float[4];
        private static readonly bool[] Walking = new bool[4];
        private static readonly Key[] WalkKeys = new Key[4];
        public static FixVec2 Position { get; private set; }
        public static bool FollowCursor => Aiming && _followCursorWhileAiming.Value
            ? _aimFollowOverride ?? true : _followCursor;
        internal static int CursorRevision => Feedback.Revision;
        internal static bool Inspecting => Aiming || !Anchor.FollowsPlayer;
        internal static bool CursorSettled => Feedback.IsSettled(Array.Exists(CursorHeld, held => held));
        internal static bool InitializedForWorld => WorldModel.Available && _initialized && _player == Player.Handle
            && _stage == World.GetWorldGenerationDBRo().GetStageGuid();
        public static bool Active => WorldModel.Available && GameViewScreen.View.HasFocus && GameViewScreen.View.IsEnabled()
            && WorldModel.Application.Input.AppHasFocus && !WorldModel.Application.Input.IsInSkippableCutscene;
        public static bool Aiming => WorldModel.Available && WorldModel.Application.Targeting.GetIsTargeting();
        public static bool InCombat => WorldModel.Available && World.GetUnitCombatDBRo().GetCombatZoneEntityHandle(Player).IsValid;
        internal static WorldState.IReadonly World => WorldModel.Application.GetWorldClientRo().GetPredictedWorldStateRo();
        internal static EntityHandle Player => WorldModel.Application.GetNetworkRo().LocalEntityHandleInWorld;
        internal static FixVec2 PlayerPosition => World.GetWorldBoardDBRo().GetEntityPosition(Player);
        internal static FixVec2 CastingOrigin
        {
            get
            {
                if (Aiming && TotemHelper.TryGetCasterOrTotemEntityHandle(WorldModel.Application.Targeting.GetTargetInfo(),
                    Player, World.GetTotemDBRo(), out var caster) && World.GetWorldBoardDBRo().GetHasEntity(caster))
                    return World.GetWorldBoardDBRo().GetEntityPosition(caster);
                return PlayerPosition;
            }
        }
        internal static FixVec2 DistanceOrigin => _useCastingOriginForCursorDistance.Value ? CastingOrigin : PlayerPosition;

        internal static Vector3 ScannerOrigin()
        {
            if (!_useCursorOriginForScannerDistance.Value) return PlayerPosition.FixVec2ToVector3();
            Ensure();
            return Position.FixVec2ToVector3();
        }

        public static void Initialize(ConfigFile config)
        {
            _aimRelativeWalking = config.Bind("Navigation", "AimRelativeWalking", false,
                "Use forward/backward/strafe movement along the aim bearing while polar aiming. Default walking uses world compass directions.");
            _polar = config.Bind("Navigation", "PolarCursor", true,
                "Use polar combat cursor movement: left/right rotate, up/down change distance. Toggle with Shift+P.");
            _followCursorWhileAiming = config.Bind("Navigation", "FollowCursorWhileAiming", false,
                "Automatically follow the cursor while aiming, then restore the previous camera follow mode. Shift+C overrides this for the current aim.");
            _useCastingOriginForCursorDistance = config.Bind("Navigation", "UseCastingOriginForCursorDistance", true,
                "Measure cursor distance and direction from the current casting point while aiming, including a casting totem. When off, measure from the character.");
            _useCursorOriginForScannerDistance = config.Bind("Navigation", "UseCursorOriginForScannerDistance", false,
                "Measure scanner distance, direction, nearest-first ordering and zone coverage from the navigation cursor. When off, use the character.");
            _followReviewCursor = config.Bind("Navigation", "FollowReviewCursor", false,
                "Place the navigation cursor on each scanner selection, as with Home. While aiming, attach aim to selected units.");
            PositionReadout.Initialize(config);
            _widget = GameViewScreen.View.AddChild(new Widget("navigation")
            {
                Role = "silent", Label = new Dynamic<string>(() => _announcement ?? Loc.T("nav.ready")),
                Hidden = new Dynamic<bool>(() => !WorldModel.Available),
            });
            var cursorKeys = new[] { Key.UpArrow, Key.DownArrow, Key.LeftArrow, Key.RightArrow };
            var cursorIds = new[] { "CursorNorth", "CursorSouth", "CursorWest", "CursorEast" };
            for (int i = 0; i < cursorKeys.Length * 2; i++)
            {
                int direction = i % cursorKeys.Length;
                bool fine = i >= cursorKeys.Length;
                ModInput.RegisterGameAction(new InputBinding
                {
                    Id = cursorIds[direction] + (fine ? "Fine" : ""), Key = cursorKeys[direction], Shift = fine, Phase = InputPhase.Change,
                    Description = "nav.action." + cursorIds[direction] + (fine ? "Fine" : ""), When = e => WorldModel.Available,
                    Action = e =>
                    {
                        e.Prevent();
                        if (e.IsRepeat && !PolarMode) return;
                        Ensure();
                        CursorHeld[direction] = e.Phase == InputPhase.Press;
                        CursorKeys[direction] = e.Key;
                        CursorFine[direction] = fine;
                        if (CursorHeld[direction])
                        {
                            _travelZoneId = null;
                            Anchor.Place();
                            ScannerMovement.Clear();
                            WorldModel.Application.Input.CurrentInputDeviceMode = InputDeviceType.MouseKeyboard;
                            if (PolarMode && Active && (!e.IsRepeat || Time.unscaledTime >= NextPolarStep[direction]))
                            {
                                StepPolar(direction, fine);
                                NextPolarStep[direction] = Time.unscaledTime + .2f;
                            }
                        }
                    },
                });
            }
            Bind("CursorModeToggle", Key.P, () =>
            {
                ClearMotion();
                _polar.Value = !_polar.Value;
                _polarReadout = 3;
                string text = Loc.T(_polar.Value ? "nav.cursor_polar" : "nav.cursor_grid");
                if (_polar.Value && Aiming)
                {
                    var info = WorldModel.Application.Targeting.GetTargetInfo();
                    if (info.TryGetCastFromTotemType(out var totem))
                        text += " " + Loc.T("binding.from", new { name = WorldObjectNames.Totem(totem) });
                }
                Announce(text);
            }, shift: true, combatOnly: true);
            Bind("CursorMove", Key.Backspace, () => Travel());
            Bind("WorldConfirm", Key.Enter, Confirm);
            ModInput.RegisterGameAction(new InputBinding
            {
                Id = "WorldCancel", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "nav.action.WorldCancel",
                When = e => WorldModel.Available && Aiming,
                Action = e =>
                {
                    e.Prevent();
                    try { Cancel(); }
                    catch (Exception error) { ClearMotion(); Plugin.Log.LogError($"[navigation:WorldCancel] {error}"); }
                },
            });
            Bind("CursorReset", Key.C, () =>
            {
                Place(PlayerPosition);
                Anchor.Reset();
            });
            Bind("ListenerToggle", Key.C, () =>
            {
                Ensure();
                if (Aiming && _followCursorWhileAiming.Value) _aimFollowOverride = !FollowCursor;
                else _followCursor = !FollowCursor;
                Announce(Loc.T(FollowCursor ? "nav.camera_cursor" : "nav.camera_player"));
            }, shift: true);
            Bind("CursorReadPosition", Key.K, ReadPosition);
            Bind("CursorReadZones", Key.X, () => Announce(CursorZones.Read(true) ?? Loc.T("cursor.no_zones")));
            Bind("BindingReadPreview", Key.Space, () =>
            {
                if (Aiming) BindingPreview.RequestPreview();
                else Announce(ZoneDetails.Read());
            });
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
            Bind("IncomingSummary", Key.I, () => IncomingThreats.Request(false));
            Bind("IncomingDetails", Key.I, () => IncomingThreats.Request(true), alt: true);
            Bind("ReadTurn", Key.T, TurnStatus.Read);
            PlayerReadouts.Initialize();
            Bind("ReadMovementAnchor", Key.R, MovementAnchor.Read, shift: true);
            Bind("ReturnMovementAnchor", Key.R, MovementAnchor.Return, alt: true);
            Bind("WorldEndTurn", Key.Space, () =>
            {
                ScannerMovement.Clear();
                HudMenu.ToggleTurn();
            }, ctrl: true);
            ModInput.Reset.Subscribe(e => ClearMotion());
            UIManager.Instance.OnFocusChanged.Subscribe(e => { if (!GameViewScreen.View.HasFocus) ClearMotion(); });
            if (Plugin.Audio != null) Plugin.Audio.Listener = ModListenerPosition;
        }

        private static void Bind(string id, Key key, Action action, bool shift = false, bool ctrl = false, bool repeats = false, bool combatOnly = false, bool alt = false)
        {
            ModInput.RegisterGameAction(new InputBinding
            {
                Id = id, Key = key, Shift = shift, Ctrl = ctrl, Alt = alt, Phase = InputPhase.Press, AllowRepeat = repeats,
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

        internal static void Announce(string text)
        {
            _announcement = text;
            if (!Active || string.IsNullOrWhiteSpace(text)) return;
            _widget.Focus(announce: false);
            _widget.Announce();
        }

        private static void ClearMotion()
        {
            Array.Clear(Walking, 0, Walking.Length);
            Array.Clear(CursorHeld, 0, CursorHeld.Length);
            Motion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
            PolarMotion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
            ScannerMovement.Clear();
            CursorTargeting.CancelPending();
        }

        private static void Ensure()
        {
            string stage = World.GetWorldGenerationDBRo().GetStageGuid();
            if (_initialized && _stage == stage && _player == Player.Handle) return;
            ClearMotion();
            _stage = stage; _player = Player.Handle; _initialized = true;
            ResetHoveredObject(); _soundObjectId = -1;
            Position = PlayerPosition; _followCursor = false; _aimFollowOverride = null;
            _travelZoneId = null;
            Anchor.Reset(); _wasAiming = false;
            _wasInCombat = InCombat;
            _polarReadout = 3; _polarOrigin = null;
            Motion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
            PolarMotion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
            Feedback.MoveTo(Position, force: true);
            _teleported = false;
            BindingPreview.SilenceCursorRelocation(reset: true);
            _objects = null;
            ResetInteractionTarget();
        }

        public static void Tick()
        {
            if (!WorldModel.Available)
            {
                if (_initialized) ClearMotion();
                _initialized = false; _followCursor = false; _aimFollowOverride = null;
                ResetInteractionTarget();
                return;
            }
            Ensure();
            if (Aiming && !_wasAiming) Anchor.Hold();
            if (!Aiming && _wasAiming) Anchor.EndAim();
            if (!Aiming) _aimFollowOverride = null;
            _wasAiming = Aiming;
            bool inCombat = InCombat;
            if (inCombat != _wasInCombat)
            {
                _wasInCombat = inCombat;
                ClearMotion();
                _travelZoneId = null;
                Anchor.Reset();
                ResetHoveredObject();
                _objects = null;
                // FollowPlayer applies the current character position without placement speech.
                BindingPreview.SilenceCursorRelocation();
            }
            FollowPlayer();
            for (int i = 0; i < Walking.Length; i++)
                if (Walking[i] && !ModInput.IsPressed(WalkKeys[i])) Walking[i] = false;
            if (!Active) { ClearMotion(); Plugin.Audio?.ClearQueued("ObjectEnter"); return; }
            for (int i = 0; i < CursorHeld.Length; i++)
                if (CursorHeld[i] && !ModInput.IsPressed(CursorKeys[i])) CursorHeld[i] = false;
            // Exploration uses the same independent grid cursor as combat without a selected binding.
            {
                var previousPosition = Position;
                int horizontal = (CursorHeld[3] ? 1 : 0) - (CursorHeld[2] ? 1 : 0);
                int vertical = (CursorHeld[0] ? 1 : 0) - (CursorHeld[1] ? 1 : 0);
                bool fine = ModInput.IsPressed(Key.LeftShift) || ModInput.IsPressed(Key.RightShift);
                for (int i = 0; i < CursorHeld.Length; i++) fine |= CursorHeld[i] && CursorFine[i];
                float seconds = Math.Min(Time.unscaledDeltaTime, .1f);
                if (PolarMode)
                {
                    var origin = CastingOrigin;
                    if (!_polarOrigin.HasValue || _polarOrigin.Value != origin) _polarReadout = 3;
                    _polarOrigin = origin;
                    if (horizontal != 0) _polarReadout |= 2;
                    if (vertical != 0) _polarReadout |= 1;
                    // Only explicit arrow adjustments constrain placement. Walking or switching
                    // bindings must preserve the intended world point, even outside cast range.
                    PolarMotion.Constrain(origin.X.ToFloat(), origin.Y.ToFloat());
                    Position = new FixVec2(((float)PolarMotion.X).ToFix(), ((float)PolarMotion.Z).ToFix());
                    Motion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
                }
                else
                {
                    Motion.Advance(horizontal, vertical, seconds, fine ? PolarCursorMotion.FineScale : 1);
                    Position = new FixVec2(((float)Motion.X).ToFix(), ((float)Motion.Z).ToFix());
                    PolarMotion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
                }
                if (horizontal != 0 || vertical != 0) ConstrainAim();
                StopAtWall(previousPosition);
                Feedback.MoveTo(Position);
            }
            if (Time.unscaledTime >= _nextHover)
            {
                _nextHover = Time.unscaledTime + .15f;
                if (Inspecting) UpdateObjectSounds();
                if (!Aiming) UpdateInteractionTarget();
                else ResetInteractionTarget();
            }
        }

        private static void FollowPlayer()
        {
            if (_teleported) { Anchor.Reset(); _travelZoneId = null; }
            _teleported = false;
            var next = Position;
            if (Anchor.TargetId.HasValue && Aiming)
            {
                var handle = new EntityHandle(Anchor.TargetId.Value);
                var units = World.GetUnitCombatDBRo();
                if (World.GetEntityDBRo().GetHasEntity(handle) && units.GetUnits().Contains(handle)
                    && !units.GetIsDead(handle) && !units.GetIsDespawned(handle) && !units.IsPreSpawned(handle)
                    && !units.GetIsUnitSuspended(handle) && UnitCombatDBHelper.GetUnitIsVisible(handle, units)
                    && WorldModel.Application.GetAppViewersDBRo().TryGetViewer<IDataViewerEntityGeneral>(handle, out var visual)
                    && WorldModel.IsVisible(visual))
                    next = World.GetWorldBoardDBRo().GetEntityPosition(handle);
                else
                {
                    Anchor.Place();
                    Announce(Loc.T("nav.aim_target_lost"));
                }
            }
            else if (Anchor.FollowsPlayer && !ScannerMovement.Travelling) next = PlayerPosition;
            if (next == Position) return;
            // Do not call Place: automatic tracking must not cancel an aim or announce coordinates.
            Position = next;
            Motion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
            PolarMotion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
            _polarOrigin = null; _polarReadout = 3;
            CursorTargeting.CancelPending();
            Feedback.MoveTo(Position, force: true);
            BindingPreview.SilenceCursorRelocation();
        }

        [HarmonyPatch(typeof(UnitAnimationSystem), "HandleEventOnUnitTeleported")]
        private static class TeleportPatch
        {
            [HarmonyPostfix]
            private static void After(EventOnUnitTeleported ev, UnitAnimationSystem.Components comps)
            {
                try
                {
                    if (ev.WorldStateChange.UnitHandle == comps.network.LocalEntityHandleInWorld) _teleported = true;
                }
                catch (Exception error) { Plugin.Log.LogError("[navigation:teleport] " + error); }
            }
        }

        private static void StepPolar(int direction, bool fine)
        {
            var previousPosition = Position;
            var origin = CastingOrigin;
            AimRange(out double min, out double max);
            int turn = direction == 3 ? 1 : direction == 2 ? -1 : 0;
            int outward = direction == 0 ? 1 : direction == 1 ? -1 : 0;
            if (!PolarMotion.Step(turn, outward, origin.X.ToFloat(), origin.Y.ToFloat(), fine, min, max)) return;
            _polarReadout |= turn != 0 ? 2 : 1;
            Position = new FixVec2(((float)PolarMotion.X).ToFix(), ((float)PolarMotion.Z).ToFix());
            StopAtWall(previousPosition);
            Motion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
            Feedback.MoveTo(Position, force: true);
        }

        private static void AimRange(out double min, out double max)
        {
            var info = WorldModel.Application.Targeting.GetTargetInfo();
            var mode = info.GetRangeMode();
            min = 0; max = double.PositiveInfinity;
            // Native ignoreRange applies to SelectUnit, not to every targeting shape.
            if (mode == RangeMode.DirectUnitIgnoreRange || (mode == RangeMode.SelectUnit && info.GetDoesIgnoreRange())) return;
            max = info.GetRangeRo().GetMaxRange().ToFloat();
            if (mode == RangeMode.DynamicTorus || mode == RangeMode.DynamicCone
                || mode == RangeMode.DynamicStraightLine || mode == RangeMode.DynamicEnemyRadialDistance)
            {
                var values = info.GetTargetingParamsFixVec2();
                int index = World.GetUnitCombatDBRo().GetDynamicTargetingIndex(Player);
                if (index >= 0 && index < values.Count) max = values[index].Y.ToFloat();
            }
            // Keep converted fixed-point coordinates inside the native validity boundary.
            max = Math.Max(0, max - .001);
            if (mode == RangeMode.RadialDistance || mode == RangeMode.SelectUnit || mode == RangeMode.StraightLineVariableRange)
            {
                double minimum = info.GetRangeRo().GetMinRange().ToFloat();
                min = minimum > 0 ? Math.Min(max, minimum + .001) : 0;
            }
        }

        private static void ConstrainAim()
        {
            if (!Aiming) return;
            var origin = CastingOrigin;
            AimRange(out double min, out double max);
            double x = Position.X.ToFloat(), z = Position.Y.ToFloat();
            if (!CursorMotion.ClampRadius(ref x, ref z, origin.X.ToFloat(), origin.Y.ToFloat(), min, max, PolarMotion.Heading)) return;
            Position = new FixVec2(((float)x).ToFix(), ((float)z).ToFix());
            Motion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
            PolarMotion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
        }

        internal static Vector2 WalkDirection
        {
            get
            {
                if (!Active) return Vector2.zero;
                double x = (Walking[3] ? 1 : 0) - (Walking[2] ? 1 : 0);
                double z = (Walking[0] ? 1 : 0) - (Walking[1] ? 1 : 0);
                if (_aimRelativeWalking.Value && PolarMode) PolarMotion.RelativeDirection(x, z, out x, out z);
                return new Vector2((float)x, (float)z).normalized;
            }
        }

        internal static void Place(FixVec2 position)
        {
            Ensure(); ScannerMovement.Clear(); Position = position;
            _travelZoneId = null;
            Anchor.Place();
            _polarReadout = 3;
            Array.Clear(CursorHeld, 0, CursorHeld.Length);
            Motion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
            PolarMotion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
            Feedback.MoveTo(Position, force: true);
            WorldModel.Application.Input.CurrentInputDeviceMode = InputDeviceType.MouseKeyboard;
            if (Active) UpdateObjectSounds();
        }

        public static void ScannerTarget(ScanItem target)
        {
            var destination = new FixVec2(target.Position.x.ToFix(), target.Position.z.ToFix());
            // A deliberate scanner jump inspects the destination even when it has not changed.
            Place(destination);
            if (target.IsZone && (target.In("environment.rooms") || target.In("travel.passages")))
            { _travelZoneId = target.Id; _travelZonePosition = destination; }
            var handle = new EntityHandle(target.Id);
            if (Aiming && World.GetEntityDBRo().GetHasEntity(handle)
                && World.GetEntityDBRo().GetEntityType(handle) == EntityType.Unit)
            {
                Anchor.Place(target.Id);
            }
            BindingPreview.RequestRead();
        }

        private static FixVec2 ClipToMap(FixVec2 start, FixVec2 end)
        {
            if (start == end) return end;
            using (var navigation = new TravelNavigation(World, Player, WorldModel.Application.GetWorldClientRo().GetNavigationRo()))
                return CursorNavigation.Clip(navigation, start, end);
        }

        private static void StopAtWall(FixVec2 previous)
        {
            var clipped = ClipToMap(previous, Position);
            if (clipped == Position) return;
            Position = clipped;
            // Discard motion beyond the boundary so reversing responds immediately.
            Motion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
            PolarMotion.Reset(Position.X.ToFloat(), Position.Y.ToFloat());
        }

        [HarmonyPatch(typeof(WorldStateNavigation), nameof(WorldStateNavigation.UnloadNavMeshAssetAll))]
        private static class MapResetPatch
        {
            [HarmonyPostfix]
            private static void After(WorldStateNavigation __instance)
            {
                try
                {
                    if (WorldModel.Application != null && ReferenceEquals(__instance,
                        WorldModel.Application.GetWorldClientRo().GetNavigationRo())) _initialized = false;
                }
                catch (Exception error) { Plugin.Log.LogError("[navigation:map-reset] " + error); }
            }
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

        internal static void ResetInteractionTarget()
        {
            _interactionTargetId = -1;
            _interactionTargetText = null;
        }

        private static void UpdateInteractionTarget()
        {
            var target = InteractionTarget.Resolve();
            if (target == null) { ResetInteractionTarget(); return; }
            string text = target.SpokenName;
            bool changed = target.Id != _interactionTargetId || text != _interactionTargetText;
            _interactionTargetId = target.Id;
            _interactionTargetText = text;
            if (changed) Announce(Loc.T("nav.interaction_target", new { name = text }));
        }

        internal static ScanItem Hit()
        {
            return HitAt(Position, Objects());
        }

        internal static ScanItem HitAt(FixVec2 position, IEnumerable<ScanItem> objects)
        {
            var contacts = new List<EntityHandle>();
            World.GetPhysicsRo().OverlapPointCollision2D(position, contacts);
            ScanItem best = null;
            float distance = float.MaxValue;
            foreach (var item in objects)
            {
                if (item.IsZone) continue;
                var handle = new EntityHandle(item.Id);
                if (!World.GetEntityDBRo().GetHasEntity(handle)) continue;
                var type = World.GetEntityDBRo().GetEntityType(handle);
                // Zones and ground hazards are deliberately left for the zone navigation work.
                if (type == EntityType.CombatZone || item.In("combat.ground") || item.In("combat.blight")) continue;
                var point = new Vector2(item.Position.x, item.Position.z);
                float d = (point - position.ToVector2()).sqrMagnitude;
                float radius = type == EntityType.Unit ? World.GetUnitCombatDBRo().GetTargetingRadius(handle).ToFloat() : .35f;
                if (!contacts.Contains(handle) && d > radius * radius) continue;
                if (d < distance) { best = item; distance = d; }
            }
            return best;
        }

        internal static void ResetHoveredObject() { _hoveredId = -1; _hoveredText = _hoveredHealth = _hoveredPreview = null; }

        private static void UpdateObjectSounds()
        {
            int id = Hit()?.Id ?? -1;
            if (id == _soundObjectId) return;
            var audio = Plugin.Audio;
            audio?.ClearQueued("ObjectEnter");
            if (_soundObjectId != -1) audio?.Play("ObjectExit");
            if (id != -1)
            {
                if (_soundObjectId != -1) audio?.Queue("ObjectEnter", 60);
                else audio?.Play("ObjectEnter");
            }
            _soundObjectId = id;
        }

        internal static void ReadHoveredObject(bool repeat = false) => Announce(HoveredObjectText(repeat));

        internal static string HoveredObjectText(bool repeat = false, bool groupedPreview = false)
        {
            var item = Hit();
            if (item == null)
            {
                bool left = _hoveredId != -1;
                ResetHoveredObject();
                return left || repeat ? Loc.T("preview.empty") : null;
            }
            // Refresh health and marker state independently of the movement revision.
            var fresh = WorldModel.Collect(out var unused).Find(current => current.Id == item.Id);
            if (fresh == null) { ResetHoveredObject(); return null; }
            bool newObject = _hoveredId != fresh.Id || _hoveredText != fresh.SpokenName;
            string health = Aiming ? null : BindingPreview.HoverHealth(fresh.Id, false);
            string preview = groupedPreview ? null : BindingPreview.HoverPreview(fresh.Id, false);
            bool ready = !Aiming || BindingPreview.Ready;
            bool healthChanged = newObject || _hoveredHealth != health;
            bool previewChanged = ready && (newObject || _hoveredPreview != preview);
            _hoveredId = fresh.Id; _hoveredText = fresh.SpokenName; _hoveredHealth = health;
            if (newObject || ready) _hoveredPreview = preview;
            if (repeat) return BindingPreview.AppendHovered(fresh.SpokenName, fresh.Id, detailed: true, includeOutcome: !groupedPreview);
            if (!newObject && !healthChanged && !previewChanged) return null;
            if (!newObject && !healthChanged && string.IsNullOrEmpty(preview)) return null;
            return Message.Join("\n", Message.Raw(fresh.SpokenName),
                Message.Raw(healthChanged ? health : null), Message.Raw(previewChanged ? preview : null)).Resolve();
        }

        private static void Travel()
        {
            if (Aiming) { Announce(Loc.T("nav.finish_aiming")); return; }
            var target = Hit();
            if (_travelZoneId.HasValue && Position == _travelZonePosition)
            {
                target = WorldModel.Collect(out var unused).Find(i => i.Id == _travelZoneId.Value && i.IsZone);
                if (target == null) { Announce(Loc.T("nav.target_gone")); return; }
            }
            ScannerMovement.Request(Position, target);
        }

        private static void Confirm()
        {
            if (Aiming) { CursorTargeting.Confirm(); return; }
            ScannerMovement.InteractHere();
        }

        internal static void PrepareEquipmentActivation()
        {
            Ensure();
            ScannerMovement.Clear();
            var app = WorldModel.Application;
            app.Input.CurrentInputDeviceMode = InputDeviceType.MouseKeyboard;
        }

        private static void Cancel()
        {
            CursorTargeting.CancelPending();
            ClearMotion();
            // A selected-binding click deselects its own button before emitting a voluntary
            // event. Escape has no button click: use native cancellation, whose forced event
            // also makes AbilityHandScreen deselect the active binding.
            if (Aiming) WorldModel.Application.EventSystemState.AddEvent(EventAbilityDeactivate.Create(simForcedDeactivation: true));
            Announce(Loc.T("nav.cancelled"));
        }

        private static void ReadPosition()
        {
            _objects = null;
            var item = Hit();
            Announce(Message.Join("\n", Message.Raw(BindingPreview.PositionText()),
                Message.Raw(item == null ? Loc.T("preview.empty") : item.SpokenName),
                Message.Raw(item == null ? null : BindingPreview.HoverHealth(item.Id, true))).Resolve());
        }

        internal static FixVec2 AudioCenter => FollowCursor ? Position : PlayerPosition;

        private static Vector3? ModListenerPosition()
        {
            if (!WorldModel.Available || !_initialized) return null;
            return AudioCenter.FixVec2ToVector3();
        }

    }
}
