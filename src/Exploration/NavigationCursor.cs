using InkboundAccess.Audio;
using InkboundAccess.Combat;
using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using FixedPointy;
using HarmonyLib;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using ShinyShoe.Ares.Navigation;
using ShinyShoe.EcsEventSystem;
using UnityEngine;
using UnityEngine.InputSystem;
using InputBinding = NodeUI.InputBinding;

namespace InkboundAccess.Exploration
{
    internal static class NavigationCursor
    {
        private static Widget _widget;
        private static string _announcement, _stage;
        private static int _hoveredId = -1;
        private static int _soundObjectId = -1;
        private static string _hoveredText, _hoveredHealth, _hoveredIntent;
        private static int _player = -1;
        private static bool _initialized;
        private static float _nextHover;
        private static float _nextObjects;
        private static List<ScanItem> _objects;
        private static int _interactionTargetId = -1;
        private static int? _travelZoneId;
        private static bool _pickupJump;
        private static FixVec2 _travelZonePosition;
        private static string _interactionTargetText;
        private static readonly CursorFeedback Feedback = new CursorFeedback();
        private sealed class MovementSettings
        {
            internal readonly ConfigEntry<bool> Continuous;
            internal readonly ConfigEntry<float> Step, Rate;
            private readonly ConfigEntry<float> _explorationSpeed, _combatSpeed;
            internal float Speed => (InCombat ? _combatSpeed : _explorationSpeed).Value;

            internal MovementSettings(ConfigFile config, string prefix, bool primary)
            {
                Continuous = config.Bind("Navigation", prefix + "Continuous", primary, "Glide while held instead of stepping.");
                _explorationSpeed = Number("ExplorationSpeed", primary ? 6 : 1, 20, "Meters per second outside combat.");
                _combatSpeed = Number("CombatSpeed", primary ? 4 : 1, 20, "Meters per second in combat.");
                if (!primary)
                {
                    // Carry the previous shared speed over once, keeping both reset defaults at 1 m/s.
                    var legacy = config.Bind("Navigation", prefix + "Speed", -1f);
                    config.Remove(legacy.Definition);
                    if (legacy.Value > 0) _explorationSpeed.Value = _combatSpeed.Value = legacy.Value;
                }
                Step = Number("Step", primary ? .5f : .1f, 5, "Meters per step.");
                Rate = Number("Rate", 8, 20, "Steps per second while held.");

                ConfigEntry<float> Number(string suffix, float value, float max, string description) =>
                    config.Bind("Navigation", prefix + suffix, value,
                        new ConfigDescription(description, new AcceptableValueRange<float>(.1f, max)));
            }
        }

        private static MovementSettings _primary, _secondary;
        private static ConfigEntry<bool> _bindingRangeLock;
        private static ConfigEntry<bool> _cameraFollow;
        private static ConfigEntry<bool> _useCastingOriginForCursorDistance;
        private static ConfigEntry<bool> _useCursorOriginForScannerDistance;
        private static ConfigEntry<bool> _followScanner;
        internal static bool FollowScanner => _followScanner.Value;
        private static readonly CursorAnchor Anchor = new CursorAnchor();
        private static bool _wasAiming;
        private static bool _wasInCombat;
        private static bool _teleported;
        private static readonly bool[] Fine = new bool[6];
        private static readonly bool[] PendingGlide = new bool[4];
        private static readonly bool[] CursorHeld = new bool[6];
        private static readonly Key[] CursorKeys = new Key[6];
        private static readonly float[] NextCursorStep = new float[6];
        private static readonly bool[] Walking = new bool[4];
        private static readonly Key[] WalkKeys = new Key[4];
        private const float WalkTap = .1f;
        private static readonly float[] WalkTapEnd = new float[4];
        public static FixVec2 Position { get; private set; }
        public static bool FollowCursor => _cameraFollow?.Value ?? false;
        // Use accepted, rebound actions. A tap's simulated walking tail is not a held key.
        internal static bool AllowsLoop(AudioLoopMode mode) => mode == AudioLoopMode.Always
            || mode == AudioLoopMode.WhileMoving && AudioMovementHeld;

        private static bool AudioMovementHeld
        {
            get
            {
                for (int i = 0; i < Walking.Length; i++)
                    if (Walking[i] && ModInput.IsPressed(WalkKeys[i])) return true;
                return Array.Exists(CursorHeld, held => held) && FollowCursor;
            }
        }

        internal static int? AimTargetId => Anchor.TargetId;
        internal static int CursorRevision => Feedback.Revision;
        internal static bool CursorPositionReadRequired => Feedback.PositionReadRequired;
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

        internal static Vector3 ScannerOrigin(bool alternate = false)
        {
            if (_useCursorOriginForScannerDistance.Value == alternate) return PlayerPosition.FixVec2ToVector3();
            Ensure();
            return Position.FixVec2ToVector3();
        }

        private static ConfigEntry<float> _stepVolume, _hazardVolume;

        private static void InitializeCameraFollow(ConfigFile config)
        {
            bool save = config.SaveOnConfigSet;
            config.SaveOnConfigSet = false;
            try
            {
                var previous = config.Bind("Navigation", "CameraFollow", "", "");
                config.Remove(previous.Definition);
                config.Remove(config.Bind("Navigation", "FollowCursorWhileAiming", false, "").Definition);
                _cameraFollow = config.Bind("Navigation", "FollowCursor", false,
                    "Follow the navigation cursor with the camera and positional audio. Shift+C toggles this setting.");
                if (previous.Value == "Always") _cameraFollow.Value = true;
            }
            finally { config.SaveOnConfigSet = save; if (save) config.Save(); }
        }

        private static void ToggleCameraFollow()
        {
            _cameraFollow.Value = !FollowCursor;
        }

        public static void Initialize(ConfigFile config)
        {
            _stepVolume = config.Bind("Cursor audio", "CursorStepVolume", 1f,
                new ConfigDescription("Cursor step volume.", new AcceptableValueRange<float>(0, 1)));
            _hazardVolume = config.Bind("Cursor audio", "CursorHazardVolume", 1f,
                new ConfigDescription("Cursor hazard volume.", new AcceptableValueRange<float>(0, 1)));
            _primary = new MovementSettings(config, "Cursor", true);
            _secondary = new MovementSettings(config, "CursorFine", false);
            _bindingRangeLock = config.Bind("Navigation", "BindingRangeLock", false,
                "Keep arrow adjustments within the active binding's range while aiming.");
            InitializeCameraFollow(config);
            _useCastingOriginForCursorDistance = config.Bind("Navigation", "UseCastingOriginForCursorDistance", true,
                "Measure cursor distance and direction from the current casting point while aiming, including a casting totem. When off, measure from the character.");
            _useCursorOriginForScannerDistance = config.Bind("Navigation", "UseCursorOriginForScannerDistance", true,
                "Measure scanner distance, direction, nearest-first ordering and zone coverage from the navigation cursor. When off, use the character.");
            _followScanner = config.Bind("Navigation", "FollowScanner", false,
                "Move the cursor to scanner selections. While aiming, attach aim to selected units.");
            PositionReadout.Initialize(config);
            _widget = GameViewScreen.View.AddChild(new Widget("navigation")
            {
                Role = "silent", Label = new Dynamic<string>(() => _announcement ?? Loc.T("nav.ready")),
                Hidden = new Dynamic<bool>(() => !WorldModel.Available),
            });
            var cursorKeys = new[] { Key.UpArrow, Key.DownArrow, Key.LeftArrow, Key.RightArrow, Key.LeftArrow, Key.RightArrow };
            var cursorIds = new[] { "CursorNorth", "CursorSouth", "CursorWest", "CursorEast", "CursorRotateLeft", "CursorRotateRight" };
            for (int i = 0; i < cursorKeys.Length; i++)
            {
                RegisterCursor(i, cursorKeys[i], cursorIds[i], false);
                RegisterCursor(i, cursorKeys[i], cursorIds[i] + "Fine", true);
            }
            Bind("CursorToggle", Key.P, () => ToggleMovement(_primary));
            Bind("CursorToggleFine", Key.P, () => ToggleMovement(_secondary), shift: true);
            Bind("CursorMove", Key.Backspace, Travel);
            Bind("WorldConfirm", Key.Enter, Confirm);
            Bind("CastFromHere", Key.Enter, () => CursorTargeting.Confirm(true), shift: true, available: () => Aiming);
            ModInput.RegisterGameAction(new InputBinding
            {
                Id = "WorldCancel", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "nav.action.WorldCancel",
                When = e => WorldModel.Available && (Aiming || EquipmentHud.ConsumablePending),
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
                FocusForReview();
            });
            Bind("ListenerToggle", Key.C, () =>
            {
                Ensure();
                ToggleCameraFollow();
                Announce(Loc.T(FollowCursor ? "nav.camera_cursor" : "nav.camera_player"));
            }, shift: true);
            Bind("CursorReadPosition", Key.K, ReadPosition);
            Bind("CursorReadZones", Key.Z, () => Announce(HazardReadout.Read(detailed: false, cursor: true)));
            Bind("CursorReadZonesDetailed", Key.Z, () => Announce(HazardReadout.Read(detailed: true, cursor: true)), shift: true);
            Bind("BindingReadPreview", Key.Space, () =>
            {
                if (Aiming) BindingPreview.RequestPreview();
                else Announce(HazardReadout.Read(detailed: false, cursor: false));
            });
            Bind("BindingReadDetailedPreview", Key.Space, () =>
            {
                if (Aiming) BindingPreview.RequestPreview(detailed: true);
                else Announce(HazardReadout.Read(detailed: true, cursor: false));
            }, shift: true);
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
                        // Tick ends a tap run from the input binding list.
                        if (e.IsRepeat || (e.IsTap && e.Phase == InputPhase.Release)) return;
                        WalkTapEnd[direction] = e.IsTap ? Time.unscaledTime + WalkTap : 0;
                        Walking[direction] = e.Phase == InputPhase.Press;
                        WalkKeys[direction] = e.Key;
                        if (Walking[direction]) { ScannerMovement.Clear(); CursorTargeting.CancelPending(); }
                    },
                });
            }
            Bind("IncomingSummary", Key.I, () => IncomingThreats.Request(false), available: () => InCombat);
            Bind("IncomingDetails", Key.I, () => IncomingThreats.Request(true), shift: true, available: () => InCombat);
            Bind("ReadTurn", Key.T, TurnStatus.Read);
            Bind("ReadZoneDescription", Key.X, () =>
            {
                Ensure();
                Announce(WorldDescriptions.At(AudioCenter) ?? Loc.T("world_description.none"));
            }, shift: true);
            PlayerReadouts.Initialize();
            Bind("ReadMovementAnchor", Key.R, MovementAnchor.Read, shift: true, available: () => MovementAnchor.CanRead);
            Bind("ReturnMovementAnchor", Key.R, MovementAnchor.Return, alt: true, available: () => MovementAnchor.CanReturn);
            Bind("WorldEndTurn", Key.Space, () =>
            {
                ScannerMovement.Clear();
                HudMenu.ToggleTurn();
            }, ctrl: true, available: () => HudMenu.CanToggleTurn);
            ModInput.Reset.Subscribe(e => ClearMotion());
            UIManager.Instance.OnFocusChanged.Subscribe(e => { if (!GameViewScreen.View.HasFocus) ClearMotion(); });
            if (Plugin.Audio != null) Plugin.Audio.Listener = ModListenerPosition;
        }

        private static void Bind(string id, Key key, Action action, bool shift = false, bool ctrl = false, bool repeats = false, bool alt = false,
            Func<bool> available = null)
        {
            ModInput.RegisterGameAction(new InputBinding
            {
                Id = id, Key = key, Shift = shift, Ctrl = ctrl, Alt = alt, Phase = InputPhase.Press, AllowRepeat = repeats,
                Description = "nav.action." + id,
                When = e => WorldModel.Available,
                Available = () => available == null || available(),
                Action = e =>
                {
                    e.Prevent();
                    if (!repeats && e.IsRepeat) return;
                    try { Ensure(); action(); }
                    catch (Exception error) { ClearMotion(); Plugin.Log.LogError($"[navigation:{id}] {error}"); Announce(Loc.T("nav.error")); }
                },
            });
        }

        internal static void Announce(string text)
        {
            _announcement = text;
            if (!Active || string.IsNullOrWhiteSpace(text)) return;
            _widget.Announce();
        }

        internal static void FocusForReview()
        {
            if (!Active) return;
            bool focused = _widget.IsFocused;
            _widget.Focus(announce: false);
            // A focus change already selects the subject through the manager's focus event.
            if (focused) (UIManager.Instance.Attachment as InkboundAccess.Buffers.ReviewBuffers)?.SelectNavigation();
        }

        private static void ClearMotion()
        {
            Array.Clear(Walking, 0, Walking.Length);
            Array.Clear(CursorHeld, 0, CursorHeld.Length);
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
            Position = PlayerPosition;
            _travelZoneId = null;
            Anchor.Reset(); _wasAiming = false;
            _wasInCombat = InCombat;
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
                _initialized = false;
                ResetInteractionTarget();
                return;
            }
            Ensure();
            if (Aiming && !_wasAiming) Anchor.Hold();
            if (!Aiming && _wasAiming) Anchor.EndAim();
            _wasAiming = Aiming;
            bool inCombat = InCombat;
            if (inCombat != _wasInCombat)
            {
                _wasInCombat = inCombat;
                ClearMotion();
                BindingPreview.ResetWalkReadout();
                _travelZoneId = null;
                Anchor.Reset();
                ResetHoveredObject();
                _objects = null;
                // FollowPlayer applies the current character position without placement speech.
                BindingPreview.SilenceCursorRelocation();
            }
            FollowPlayer();
            for (int i = 0; i < Walking.Length; i++)
                if (Walking[i] && !ModInput.IsPressed(WalkKeys[i]) && Time.unscaledTime >= WalkTapEnd[i]) Walking[i] = false;
            if (!Active) { ClearMotion(); Plugin.Audio?.ClearQueued("ObjectEnter"); return; }
            for (int i = 0; i < CursorHeld.Length; i++)
                if (CursorHeld[i] && !ModInput.IsPressed(CursorKeys[i])) CursorHeld[i] = false;
            TickCursor();
            if (Time.unscaledTime >= _nextHover)
            {
                _nextHover = Time.unscaledTime + .15f;
                if (Inspecting) UpdateObjectSounds();
                BindingEdge.UpdateSound();
                if (!Aiming) UpdateInteractionTarget();
                else ResetInteractionTarget();
            }
        }

        private static void FollowPlayer()
        {
            if (_teleported)
            {
                Anchor.Reset();
                _travelZoneId = null;
                BindingPreview.ResetWalkReadout();
            }
            _teleported = false;
            var next = Position;
            if (Anchor.TargetId.HasValue && Aiming)
            {
                var handle = new EntityHandle(Anchor.TargetId.Value);
                var world = World;
                var units = world.GetUnitCombatDBRo();
                var board = world.GetWorldBoardDBRo();
                if (world.GetEntityDBRo().GetHasEntity(handle) && board.GetHasEntity(handle) && units.GetUnits().Contains(handle)
                    && !units.GetIsDead(handle) && !units.GetIsDespawned(handle) && !units.IsPreSpawned(handle)
                    && !units.GetIsUnitSuspended(handle) && UnitCombatDBHelper.GetUnitIsVisible(handle, units)
                    && CombatArea.ForPlayer(world, Player).Allows(board.GetEntityPosition(handle))
                    && WorldModel.Application.GetAppViewersDBRo().TryGetViewer<IDataViewerEntityGeneral>(handle, out var visual)
                    && WorldModel.IsVisible(visual))
                    next = board.GetEntityPosition(handle);
                else
                {
                    Anchor.Place();
                    CursorTargeting.CancelPending();
                    Announce(Loc.T("nav.aim_target_lost"));
                }
            }
            else if (Anchor.FollowsPlayer && !ScannerMovement.Travelling) next = PlayerPosition;
            if (next == Position) return;
            // Do not call Place: automatic tracking must not cancel an aim or announce coordinates.
            Position = next;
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

        private static void ToggleMovement(MovementSettings settings)
        {
            Array.Clear(CursorHeld, 0, CursorHeld.Length);
            settings.Continuous.Value = !settings.Continuous.Value;
            Announce(Loc.T((settings == _primary ? "nav.normal_" : "nav.fine_")
                + (settings.Continuous.Value ? "continuous" : "stepped")));
        }

        private static void RegisterCursor(int direction, Key key, string id, bool fine)
        {
            ModInput.RegisterGameAction(new InputBinding
            {
                Id = id, Key = key, Shift = fine, Ctrl = direction >= 4, Phase = InputPhase.Change,
                Description = "nav.action." + id, When = e => WorldModel.Available,
                Action = e =>
                {
                    e.Prevent();
                    if (e.Phase == InputPhase.Release)
                    {
                        if (!CursorHeld[direction] || CursorKeys[direction] != e.Key) return;
                        CursorHeld[direction] = false;
                        // A quick tap can start and finish before the next Update.
                        if (direction < 4 && PendingGlide[direction] && Active)
                        {
                            var tap = Fine[direction] ? _secondary : _primary;
                            MoveCompass(direction, tap.Speed / 60);
                        }
                        return;
                    }
                    if (e.IsRepeat || !Active) return;
                    Ensure();
                    if (direction >= 4 && Position == CastingOrigin) return;
                    CursorHeld[direction] = true;
                    CursorKeys[direction] = e.Key;
                    Fine[direction] = fine;
                    _travelZoneId = null;
                    Anchor.Place();
                    CursorTargeting.CancelPending();
                    ScannerMovement.Clear();
                    WorldModel.Application.Input.CurrentInputDeviceMode = InputDeviceType.MouseKeyboard;
                    var settings = fine ? _secondary : _primary;
                    if (direction < 4) PendingGlide[direction] = settings.Continuous.Value;
                    if (direction >= 4 || !settings.Continuous.Value)
                    {
                        StepCursor(direction, settings);
                        NextCursorStep[direction] = Time.unscaledTime + .5f;
                    }
                    FocusForReview();
                },
            });
        }

        private static void TickCursor()
        {
            float dx = 0, dz = 0;
            for (int i = 0; i < CursorHeld.Length; i++)
            {
                if (!CursorHeld[i]) continue;
                var settings = Fine[i] ? _secondary : _primary;
                if (i < 4 && settings.Continuous.Value)
                {
                    PendingGlide[i] = false;
                    CursorMotion.GridOffset(i, settings.Speed, out float x, out float z);
                    dx += x; dz += z;
                    continue;
                }
                if (Time.unscaledTime < NextCursorStep[i]) continue;
                StepCursor(i, settings);
                float interval = i >= 4 ? .2f : 1 / settings.Rate.Value;
                NextCursorStep[i] = Math.Max(NextCursorStep[i] + interval, Time.unscaledTime);
            }
            if (dx == 0 && dz == 0) return;
            CursorMotion.Glide(ref dx, ref dz, Time.unscaledDeltaTime);
            MoveCursor(Position + new FixVec2(dx.ToFix(), dz.ToFix()));
        }

        private static void MoveCompass(int direction, float distance)
        {
            CursorMotion.GridOffset(direction, distance, out float x, out float z);
            MoveCursor(Position + new FixVec2(x.ToFix(), z.ToFix()));
        }

        private static void StepCursor(int direction, MovementSettings settings)
        {
            if (direction < 4)
            {
                MoveCompass(direction, settings.Step.Value);
                return;
            }

            var origin = CastingOrigin;
            var delta = Position - origin;
            int degrees = Fine[direction] ? 5 : 30;
            // Trace the arc in small chords so a turn cannot jump a wall.
            using (var navigation = CursorNavigationScope())
            {
                for (int i = 5; i <= degrees; i += 5)
                {
                    CursorMotion.Rotate(delta.X.ToFloat(), delta.Y.ToFloat(), direction == 4 ? -i : i,
                        out float x, out float z);
                    if (!MoveCursor(origin + new FixVec2(x.ToFix(), z.ToFix()), navigation)) break;
                }
            }
        }

        private static TravelNavigation CursorNavigationScope() =>
            new TravelNavigation(World, Player, WorldModel.Application.GetWorldClientRo().GetNavigationRo());

        private static void MoveCursor(FixVec2 target)
        {
            using (var navigation = CursorNavigationScope()) MoveCursor(target, navigation);
        }

        private static bool MoveCursor(FixVec2 target, TravelNavigation navigation)
        {
            var previous = Position;
            Position = target;
            ConstrainAim();
            var intended = Position;
            Position = CursorNavigation.Clip(navigation, previous, intended);
            if (Position != previous) Feedback.MoveTo(Position, positionReadRequired: true);
            return Position == intended;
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
            if (!Aiming || !_bindingRangeLock.Value) return;
            var origin = CastingOrigin;
            AimRange(out double min, out double max);
            double x = Position.X.ToFloat(), z = Position.Y.ToFloat();
            if (!CursorMotion.ClampRadius(ref x, ref z, origin.X.ToFloat(), origin.Y.ToFloat(), min, max, 0)) return;
            Position = new FixVec2(((float)x).ToFix(), ((float)z).ToFix());
        }

        internal static Vector2 WalkDirection
        {
            get
            {
                if (!Active) return Vector2.zero;
                double x = (Walking[3] ? 1 : 0) - (Walking[2] ? 1 : 0);
                double z = (Walking[0] ? 1 : 0) - (Walking[1] ? 1 : 0);
                return new Vector2((float)x, (float)z).normalized;
            }
        }

        internal static void Place(FixVec2 position, int? travelZoneId = null, bool pickupJump = false)
        {
            Ensure(); CursorTargeting.CancelPending(); ScannerMovement.Clear(); Position = position;
            _travelZoneId = travelZoneId;
            _pickupJump = pickupJump;
            _travelZonePosition = position;
            Anchor.Place();
            Array.Clear(CursorHeld, 0, CursorHeld.Length);
            Feedback.MoveTo(Position, force: true);
            WorldModel.Application.Input.CurrentInputDeviceMode = InputDeviceType.MouseKeyboard;
            if (Active) UpdateObjectSounds();
        }

        public static void ScannerTarget(ScanItem target, string scannerReadout = null, string scannerIndex = null)
        {
            var destination = new FixVec2(target.Position.x.ToFix(), target.Position.z.ToFix());
            // A deliberate scanner jump inspects the destination even when it has not changed.
            bool travelZone = target.IsZone && (target.IsPickup || target.In("environment.rooms") || target.In("travel.passages"));
            Place(destination, travelZone ? target.Id : (int?)null, target.IsPickup);
            var handle = new EntityHandle(target.Id);
            if (Aiming && World.GetEntityDBRo().GetHasEntity(handle)
                && World.GetEntityDBRo().GetEntityType(handle) == EntityType.Unit)
            {
                Anchor.Place(target.Id);
            }
            FocusForReview();
            BindingPreview.RequestRead(scannerReadout, scannerIndex, scannerReadout == null ? (int?)null : target.Id);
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
                        WorldModel.Application.GetWorldClientRo().GetNavigationRo()))
                    {
                        _initialized = false;
                        TravelMesh.Shutdown();
                    }
                }
                catch (Exception error) { Plugin.Log.LogError("[navigation:map-reset] " + error); }
            }
        }

        private static EntityHandle _objectCursorRoom;

        private static List<ScanItem> Objects()
        {
            var room = RoomPassages.FollowedRoom(World);
            if (_objects == null || room != _objectCursorRoom || Time.unscaledTime >= _nextObjects)
            {
                _objects = WorldModel.Collect(out var unused);
                _objectCursorRoom = room;
                _nextObjects = Time.unscaledTime + .15f;
            }
            return _objects;
        }

        internal static void ResetInteractionTarget()
        {
            _interactionTargetId = -1;
            _interactionTargetText = null;
        }

        internal static void RefreshInteractionOnNextTick() => _nextHover = 0;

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
            return HitAt(Position, Objects(), CombatArea.ForPlayer(World, Player),
                _pickupJump && Position == _travelZonePosition ? _travelZoneId : null);
        }

        internal static ScanItem HitAt(FixVec2 position, IEnumerable<ScanItem> objects, CombatArea area = default,
            int? preferredPickup = null)
        {
            var world = World;
            var board = world.GetWorldBoardDBRo();
            var contacts = new List<EntityHandle>();
            world.GetPhysicsRo().OverlapPointCollision2D(position, contacts);
            ScanItem best = null;
            float distance = float.MaxValue;
            foreach (var item in objects)
            {
                if (item.IsZone) continue;
                var handle = new EntityHandle(item.Id);
                if (!world.GetEntityDBRo().GetHasEntity(handle)) continue;
                // Cached candidates can cross the fence before the next object refresh.
                if (area.Active && (!board.GetHasEntity(handle) || !area.Allows(board.GetEntityPosition(handle)))) continue;
                var type = world.GetEntityDBRo().GetEntityType(handle);
                // Zones and ground hazards are deliberately left for the zone navigation work.
                if (type == EntityType.CombatZone || item.In("combat.ground") || item.In("combat.blight")) continue;
                if (item.IsPickup)
                {
                    if (!board.GetHasEntity(handle) || (position - board.GetEntityPosition(handle)).GetMagnitude() > item.PickupRadius.Value)
                        continue;
                    if (item.Id == preferredPickup) return item;
                }
                else if (!contacts.Contains(handle) && !item.Contains(position.FixVec2ToVector3())) continue;
                // Overlapping objects resolve to the one whose centre is closest.
                var point = new Vector2(item.Position.x, item.Position.z);
                float d = (point - position.ToVector2()).sqrMagnitude;
                if (d < distance) { best = item; distance = d; }
            }
            return best;
        }

        internal static void ResetHoveredObject() { _hoveredId = -1; _hoveredText = _hoveredHealth = _hoveredIntent = null; }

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

        internal static string HoveredObjectText(bool repeat = false, ICollection<int> named = null)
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
            string health = BindingPreview.HoverHealth(fresh.Id, true);
            string intent = Aiming ? null : IncomingThreats.Compact(fresh.Id);
            bool healthChanged = newObject || _hoveredHealth != health;
            bool intentChanged = newObject || _hoveredIntent != intent;
            _hoveredId = fresh.Id; _hoveredText = fresh.SpokenName; _hoveredHealth = health;
            _hoveredIntent = intent;
            // Skip only an object the accompanying binding results just named. Those usually read
            // changes only, so entering an unchanged target still needs its name. The baseline is
            // already updated, so a later idle tick cannot append the same name and current health.
            if (named != null && named.Contains(fresh.Id)) return null;
            if (!repeat && !newObject && !healthChanged && !intentChanged) return null;
            if (!repeat && !newObject && !healthChanged && string.IsNullOrEmpty(intent)) return null;
            return Message.Join("\n", Message.Raw(fresh.SpokenName),
                Message.Raw((repeat || healthChanged) ? health : null),
                Message.Raw((repeat || intentChanged) ? intent : null)).Resolve();
        }

        private static void Travel()
        {
            ScanItem target = null;
            if (!_travelZoneId.HasValue || Position != _travelZonePosition)
                target = Hit()?.TravelTarget;
            else if (!_pickupJump)
            {
                target = WorldModel.Collect(out var unused).Find(i => i.Id == _travelZoneId.Value && i.IsZone);
                if (target == null) { Announce(Loc.T("nav.target_gone")); return; }
            }
            ScannerMovement.Request(Position, target);
        }

        private static void Confirm()
        {
            if (EquipmentHud.ConfirmPendingConsumable()) return;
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
            EquipmentHud.ClearPendingConsumable();
            ClearMotion();
            // A selected-binding click deselects its own button before emitting a voluntary
            // event. Escape has no button click: use native cancellation, whose forced event
            // also makes AbilityHandScreen deselect the active binding.
            if (Aiming) WorldModel.Application.EventSystemState.AddEvent(EventAbilityDeactivate.Create(simForcedDeactivation: true));
            Announce(Loc.T("nav.cancelled"));
        }

        private static readonly HazardField CursorField = new HazardField();
        private static readonly HashSet<string> CursorCoverage = new HashSet<string>();

        internal static void PlayCursorStep()
        {
            var audio = Plugin.Audio;
            if (audio == null || !Active) return;
            try
            {
                var point = Position.FixVec2ToVector3();
                var mix = new PlaybackOptions { Sonar = SonarMix.FocusOrTracking, Combat = InCombat };
                if (_stepVolume.Value == 0 && _hazardVolume.Value == 0) return;
                bool onGroundHazard = mix.Combat
                    && HazardAudioSystem.CollectField(World, Player, Position, CursorField, CursorCoverage);
                if (_stepVolume.Value > 0)
                {
                    string step = onGroundHazard ? "CursorBlight" : "CursorStep";
                    audio.SetVolume(step, _stepVolume.Value);
                    audio.PlayAt(step, point, mix);
                }
                if (_hazardVolume.Value > 0 && CursorCoverage.Count > 0)
                {
                    mix.Pitch = HazardTransitions.CursorPitch(CursorCoverage.Count);
                    audio.SetVolume("CursorHazard", _hazardVolume.Value);
                    audio.QueueAt("CursorHazard", point, 90, mix);
                }
            }
            catch (Exception error) { Plugin.Log.LogError($"[cursor-audio] {error}"); }
            finally { CursorField.Clear(); CursorCoverage.Clear(); }
        }

        private static void ReadPosition()
        {
            _objects = null;
            FocusForReview();
            var item = Hit();
            PlayCursorStep();
            Announce(Message.Join("\n", Message.Raw(BindingPreview.PositionText()),
                Message.Raw(item == null ? Loc.T("preview.empty") : item.SpokenName),
                Message.Raw(item == null ? null : BindingPreview.HoverHealth(item.Id, true)),
                Message.Raw(item == null || Aiming ? null : IncomingThreats.Compact(item.Id))).Resolve());
        }

        internal static FixVec2 AudioCenter => FollowCursor ? Position : PlayerPosition;

        private static Vector3? ModListenerPosition()
        {
            if (!WorldModel.Available || !_initialized) return null;
            return AudioCenter.FixVec2ToVector3();
        }

    }
}
