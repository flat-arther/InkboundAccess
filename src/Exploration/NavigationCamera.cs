using System;
using Cinemachine;
using HarmonyLib;
using ShinyShoe;
using UnityEngine;

namespace InkboundAccess.Exploration
{
    // Change the gameplay camera's follow target. FMOD's normal camera listener stays untouched,
    // so camera damping, height, offset and cinematic transitions also apply to the listening point.
    [HarmonyPatch]
    internal static class NavigationCamera
    {
        private static GameObject _cursorTarget;
        private static CinemachineVirtualCamera _camera;
        private static Transform _characterTarget;

        [HarmonyPostfix, HarmonyPatch(typeof(CameraSystem), nameof(CameraSystem.Update))]
        private static void AfterUpdate(CameraSystem.Components comps, GameState gameState)
        {
            try
            {
                if (gameState != GameState.World || !NavigationCursor.InitializedForWorld || !NavigationCursor.FollowCursor
                    || comps.cameraState.updateMode != CameraSystem.State.UpdateMode.Gameplay)
                { Restore(); return; }
                var camera = comps.cameraState.unitVirtualCamera;
                if (camera == null) { Restore(); return; }
                if (_camera != camera)
                {
                    Restore();
                    _camera = camera;
                    _characterTarget = camera.Follow;
                }
                // Preserve a new native follow target if the game reassigns it while this mode is on.
                if (_cursorTarget == null || camera.Follow != _cursorTarget.transform)
                    _characterTarget = camera.Follow;
                if (_characterTarget == null) return;
                if (_cursorTarget == null)
                {
                    _cursorTarget = new GameObject("InkboundAccess.CursorCameraTarget") { hideFlags = HideFlags.HideAndDontSave };
                    UnityEngine.Object.DontDestroyOnLoad(_cursorTarget);
                }
                var position = NavigationCursor.Position.FixVec2ToVector3();
                position.y = _characterTarget.position.y;
                _cursorTarget.transform.position = position;
                if (camera.Follow != _cursorTarget.transform) camera.Follow = _cursorTarget.transform;
            }
            catch (Exception e) { Restore(); Plugin.Log.LogError($"[navigation:camera] {e}"); }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(CameraSystem), nameof(CameraSystem.OnEnterState_WorldTransitionOut))]
        private static void BeforeWorldExit()
        {
            try { Restore(); }
            catch (Exception e) { Plugin.Log.LogError($"[navigation:camera reset] {e}"); }
        }

        private static void Restore()
        {
            if (_camera != null && _cursorTarget != null && _camera.Follow == _cursorTarget.transform)
                _camera.Follow = _characterTarget;
            _camera = null;
            _characterTarget = null;
        }

        internal static void Shutdown()
        {
            Restore();
            if (_cursorTarget != null) UnityEngine.Object.Destroy(_cursorTarget);
            _cursorTarget = null;
        }
    }
}
