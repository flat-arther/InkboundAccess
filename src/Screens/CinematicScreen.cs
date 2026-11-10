using System;
using HarmonyLib;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine.InputSystem;
using GameInputSystem = ShinyShoe.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    /// <summary>The game's skippable world cinematics, including the prologue intro.</summary>
    [HarmonyPatch]
    internal static class CinematicScreen
    {
        private static WorldScreenVisual _visual;
        private static Panel _root;
        private static IDataViewerCinematicDecoration _cinematic;
        private static VisualEffectsSystem.State.IFxRequest _effects;
        private static AppViewersDB _viewers;
        private static GameInputSystem.State _input;
        private static bool _skipRequested;

        private static bool CanSkip()
        {
            return _visual != null && _visual.IsVisible() && _input != null && _input.IsInSkippableCutscene
                && _effects != null && _viewers != null
                && _effects.TryGetCinematicPlaying(_viewers, out var playing)
                && ReferenceEquals(playing, _cinematic)
                && (playing.CinematicType == FxCinematicType.LevelStart || playing.CinematicType == FxCinematicType.Villain);
        }

        private static void Sync(GameInputSystem.Components comps)
        {
            _input = comps.input;
            _effects = comps.vfxRequest;
            _viewers = comps.viewers;
            if (_visual == null || !_visual.IsVisible() || !_input.IsInSkippableCutscene
                || !_effects.TryGetCinematicPlaying(_viewers, out var playing)
                || (playing.CinematicType != FxCinematicType.LevelStart && playing.CinematicType != FxCinematicType.Villain))
            {
                Close();
                return;
            }
            if (_root != null && !_root.Destroyed && ReferenceEquals(playing, _cinematic)) return;
            if (_root != null && !_root.Destroyed)
            {
                _cinematic = playing;
                _skipRequested = false;
                _root.Refresh();
                return;
            }
            Close();
            if (UIManager.Instance == null) return;
            _cinematic = playing;
            _root = new Panel("cinematic")
            {
                Label = new Dynamic<string>(() => Loc.T("cinematic.title")),
                Layer = 90,
                TrapInput = true,
                Hidden = new Dynamic<bool>(() => !CanSkip()),
            };
            _root.Add(new StaticText("cinematic:hint")
            {
                Label = new Dynamic<string>(() => Loc.T("cinematic.skip_hint")),
            });
            BindSkip(Key.Enter);
            BindSkip(Key.Escape);
            UIManager.Instance.Add(_root);
        }

        private static void BindSkip(Key key) => _root.Bind(new InputBinding
        {
            Id = "SkipCinematic:" + key,
            Key = key,
            Phase = InputPhase.Press, AllowRepeat = false,
            Description = "cinematic.skip",
            Action = e =>
            {
                e.Prevent();
                Guard("Skip", () =>
                {
                    if (_skipRequested || !CanSkip() || _visual.OnCinematicSkipped == null) return;
                    // The native skip callback schedules the game's normal cinematic cleanup.
                    _skipRequested = true;
                    _visual.ResetCinematicValue();
                    _visual.OnCinematicSkipped.Invoke();
                });
            },
        });

        private static void Close()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
            _cinematic = null;
            _skipRequested = false;
        }

        private static void Guard(string operation, Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[CinematicScreen] {operation}: {e}"); }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ShinyShoe.WorldScreen), "OnRegisterVisual")]
        private static void RegisterPostfix(WorldScreenVisual visual) => Guard("Register", () =>
        {
            Close();
            _visual = visual;
        });

        // This declared method computes the game's skip eligibility before the panel observes it.
        [HarmonyPostfix]
        [HarmonyPatch(typeof(GameInputSystem), nameof(GameInputSystem.Update))]
        private static void UpdatePostfix(GameInputSystem.Components comps) => Guard("Update", () => Sync(comps));

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void DestroyPostfix(BaseScreenVisual __instance) => Guard("Destroy", () =>
        {
            if (!ReferenceEquals(__instance, _visual)) return;
            Close();
            _visual = null;
            _input = null;
            _effects = null;
            _viewers = null;
        });
    }
}
