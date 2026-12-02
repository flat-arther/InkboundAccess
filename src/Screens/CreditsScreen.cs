using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Video;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    /// <summary>
    /// The credits video, from the main menu or after the first final-act victory. The panel offers its title
    /// and a one-press skip in place of the native hold. The credits are baked into the video, so their text
    /// comes from <c>assets/credits.json</c>, spoken as each line reaches the screen centre.
    /// </summary>
    [HarmonyPatch]
    internal static class CreditsScreen
    {
        private struct Cue { internal double Time; internal string Text; }

        private static CreditsScreenVisual _visual;
        private static Panel _root;
        private static bool _ended;
        private static List<Cue> _cues;
        private static VideoPlayer _player;
        private static double _startedAt = -1;
        private static int _nextCue;

        private static bool CanSkip() => _visual != null && _visual.IsVisible() && !_ended && _visual.OnPlaybackEnded != null;

        private static void Build(CreditsScreenVisual visual)
        {
            Close();
            _visual = visual;
            _ended = false;
            // Native playback end and every skip path share this callback; finish the screen once.
            var native = visual.OnPlaybackEnded;
            visual.OnPlaybackEnded = () =>
            {
                if (_ended && ReferenceEquals(_visual, visual)) return;
                if (ReferenceEquals(_visual, visual))
                {
                    _ended = true;
                    if (_startedAt >= 0)
                        Plugin.Log.LogInfo($"[CreditsScreen] Playback ended at {Time.realtimeSinceStartupAsDouble - _startedAt:F2}s, cue {_nextCue}");
                }
                native?.Invoke();
            };
            if (UIManager.Instance == null) return;
            _root = new Panel("credits")
            {
                Label = new Dynamic<string>(() =>
                {
                    string label = GameText.UI("UI_MainMenu_Credits");
                    return label.Length > 0 ? label : Loc.T("main_menu.credits");
                }),
                Layer = 90,
                TrapInput = true,
                Hidden = new Dynamic<bool>(() => _visual == null || !_visual.IsVisible()),
            };
            _root.Add(new StaticText("credits:hint")
            {
                Label = new Dynamic<string>(() => Loc.T("cinematic.skip_hint")),
            });
            BindSkip(Key.Enter);
            BindSkip(Key.Escape);
            ScreenLifecycle.Track(visual, _root);
            UIManager.Instance.Add(_root);
            // PlayVideo has just been called. The game's video module has no playback-time getter, so time the
            // cues from here and re-anchor when the player reports that playback actually started.
            _player = visual.videoPlayer;
            _startedAt = Time.realtimeSinceStartupAsDouble;
            _nextCue = 0;
        }

        /// <summary>Speaks the credits lines whose time has come. The video plays in real time, dropping frames
        /// rather than slowing, so elapsed real time is its playback position.</summary>
        internal static void Tick()
        {
            if (_startedAt < 0 || _ended || _visual == null || !_visual.IsVisible()) return;
            var cues = Cues();
            double elapsed = Time.realtimeSinceStartupAsDouble - _startedAt;
            while (_nextCue < cues.Count && cues[_nextCue].Time <= elapsed)
                ScreenReader.Say(cues[_nextCue++].Text);
        }

        private static List<Cue> Cues()
        {
            if (_cues != null) return _cues;
            _cues = new List<Cue>();
            try
            {
                string path = Path.Combine(Plugin.PluginDir, "assets", "credits.json");
                if (File.Exists(path) && Json.Parse(File.ReadAllText(path)) is Dictionary<string, object> doc
                    && doc.TryGetValue("cues", out var list) && list is List<object> items)
                    foreach (var item in items)
                        if (item is Dictionary<string, object> cue && cue.TryGetValue("time", out var time) && time is double seconds
                            && cue.TryGetValue("text", out var text) && text is string line)
                            _cues.Add(new Cue { Time = seconds, Text = line });
                _cues.Sort((a, b) => a.Time.CompareTo(b.Time));
            }
            catch (Exception e) { Plugin.Log.LogError($"[CreditsScreen] Load credits: {e}"); }
            return _cues;
        }

        private static void BindSkip(Key key) => _root.Bind(new InputBinding
        {
            Id = "SkipCredits:" + key,
            Key = key,
            Phase = InputPhase.Press, AllowRepeat = false,
            Description = "credits.skip", Unusual = true, Available = CanSkip,
            Action = e =>
            {
                e.Prevent();
                Guard("Skip", () =>
                {
                    if (!CanSkip()) return;
                    // Same as the native hold or Escape skip: the callback returns to the main menu.
                    _visual.pressedInspectDuration = 0.0;
                    _visual.OnPlaybackEnded.Invoke();
                });
            },
        });

        private static void Close()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
        }

        private static void Guard(string operation, Action action)
        {
            try { action(); }
            catch (Exception e) { Plugin.Log.LogError($"[CreditsScreen] {operation}: {e}"); }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ShinyShoe.CreditsScreen), "OnRegisterVisual")]
        private static void RegisterPostfix(CreditsScreenVisual visual) => Guard("Register", () => Build(visual));

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void DestroyPostfix(BaseScreenVisual __instance) => Guard("Destroy", () =>
        {
            if (!ReferenceEquals(__instance, _visual)) return;
            Close();
            _visual = null;
            _ended = false;
            _player = null;
            _startedAt = -1;
        });

        [HarmonyPostfix]
        [HarmonyPatch(typeof(VideoPlayer), "InvokeStartedCallback_Internal")]
        private static void VideoStarted(VideoPlayer source) => Guard("Started", () =>
        {
            if (source == null || !ReferenceEquals(source, _player) || _nextCue > 0) return;
            _startedAt = Time.realtimeSinceStartupAsDouble;
            Plugin.Log.LogInfo("[CreditsScreen] Video playback started");
        });
    }
}
