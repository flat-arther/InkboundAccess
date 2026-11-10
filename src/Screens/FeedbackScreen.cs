using System;
using System.Collections.Generic;
using HarmonyLib;
using InkboundAccess.Exploration;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;
using ShinyShoe.EcsEventSystem;
using UnityEngine.InputSystem;
using Button = InkboundAccess.UI.Widgets.Button;
using InputBinding = InkboundAccess.Input.InputBinding;
using NativeScreen = ShinyShoe.FeedbackScreen;

namespace InkboundAccess.Screens
{
    /// <summary>Native feedback composition and submission, including desync reporting.</summary>
    [HarmonyPatch]
    internal static class FeedbackScreen
    {
        private static NativeScreen _screen;
        private static FeedbackScreenVisual _visual;
        private static Dialog _root;
        private static EditBox _input;
        private static bool _pending, _opening, _syncingText;
        private static readonly Dictionary<Widget, (bool Hidden, bool Enabled, string Label, string Value)> States =
            new Dictionary<Widget, (bool, bool, string, string)>();
        private static bool Usable => _screen != null && _screen.IsOpen() && _visual != null
            && _visual.IsVisible() && _visual.IsInteractable();
        private static bool OnlinePage => _visual != null && _visual.onlineContainer.activeSelf;
        private static bool RequiredReplay => _screen != null && _screen.isDesyncFeedback;

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception error) { Plugin.Log.LogError($"[FeedbackScreen] {error}"); }
        }

        private static bool CanToggle()
        {
            var app = WorldModel.Application;
            if (_visual == null || _screen == null || app == null || app.GetOfflineModeRo().IsOfflineMode()
                || _opening || _pending) return false;
            if (_root != null) return Usable && UIManager.Instance?.GetTop() == _root;
            return !_screen.IsOpen() && !app.Screens.LoadingQueue.HasAnyTask() && app.Screens.LoadingWaits.IsEmpty();
        }

        private static void Toggle()
        {
            if (!CanToggle()) return;
            if (_root != null) { Cancel(); return; }
            var screen = _screen;
            var visual = _visual;
            _opening = true;
            screen.AddCallback(comps => Guard(() =>
            {
                if (screen != _screen || visual != _visual) return;
                if (comps.offline.IsOfflineMode()) { _opening = false; return; }
                // Same event sequence as the native F8 handler. OpenInternal captures the screenshot.
                comps.events.AddEvent(EventScreenOpen.Create(ScreenName.Feedback));
                comps.events.AddEvent(EventOpenFeedbackScreen.Create());
                comps.events.AddEvent(EventGamepadUILayerAdded.Create(ScreenName.Feedback));
            }));
        }

        private static void Cancel()
        {
            if (!Usable || _pending) return;
            _pending = true;
            // Native Escape works even when the offline container hides the Cancel button.
            _visual.KillCoroutine();
            _visual.OnCancelCallback?.Invoke();
        }

        private static void SyncText()
        {
            if (_syncingText || _input == null || _visual == null || !OnlinePage || _pending) return;
            _syncingText = true;
            try
            {
                _visual.inputFieldContainer.Text = _input.Buffer;
                var accepted = _visual.inputFieldContainer.Text;
                if (accepted != _input.Buffer) _input.SetText(accepted);
            }
            finally { _syncingText = false; }
        }

        private static bool HasText => _input != null && !string.IsNullOrWhiteSpace(_input.Buffer.Replace('\v', '\n'));
        private static bool CanSubmit => Usable && !_pending && OnlinePage && HasText
            && _visual.submitButton.CanBeActivated() && WorldModel.Application?.Network.AlwaysLiveHttpRequest != null;

        private static void Submit()
        {
            if (!CanSubmit) return;
            SyncText();
            if (!HasText) return;
            if (RequiredReplay) _visual.replayCheckbox.Set(true);
            _visual.KillCoroutine();
            _pending = true;
            if (!GameButtons.Click(_visual.submitButton)) _pending = false;
        }

        private static void Build()
        {
            var visual = _visual;
            var field = visual.inputFieldContainer;
            var nativeInput = field.inputField.InputField;
            _pending = _opening = false;
            if (RequiredReplay) visual.replayCheckbox.Set(true);
            _input = new EditBox("feedback:text")
            {
                Label = new Dynamic<string>(() =>
                {
                    var label = GameText.Of(field.titleLocEvent);
                    return string.IsNullOrWhiteSpace(label) ? Loc.T("feedback.text") : label;
                }),
                Description = new Dynamic<string>(() => Loc.T("feedback.attachments")),
                AlwaysEdit = true, Multiline = true, EnterToCommit = false,
                MaxCharacters = nativeInput.characterLimit > 0 ? (int?)nativeInput.characterLimit : null,
                Hidden = new Dynamic<bool>(() => !OnlinePage),
                Enabled = new Dynamic<bool>(() => !_pending && field.enabled && nativeInput.interactable),
            };
            _input.SetText(field.Text);
            BindNewline(_input);
            _input.OnTextChange.Subscribe(e => { if (e.When == EventWhen.After) Guard(SyncText); });
            _input.SetFocusSound(() => { if (Usable) field.Button.PlayHoverAudio(); });
            var replay = new Checkbox("feedback:replay")
            {
                Label = new Dynamic<string>(() => GameText.Label(visual.replayCheckbox.Button)),
                Description = new Dynamic<string>(() => RequiredReplay ? Loc.T("feedback.replay_required") : ""),
                ValueGetter = () => RequiredReplay || visual.replayCheckbox.IsChecked,
                ValueSetter = value => Guard(() =>
                {
                    if (Usable && !_pending && !RequiredReplay && value != visual.replayCheckbox.IsChecked)
                        GameButtons.Click(visual.replayCheckbox.Button);
                }),
            }.Mirror(visual.replayCheckbox.Button);
            replay.Enabled = new Dynamic<bool>(() => !_pending && !RequiredReplay && visual.replayCheckbox.Button.CanBeActivated());
            var offline = new StaticText("feedback:offline")
            {
                Label = new Dynamic<string>(() => SettingsControls.TextUnder(visual.offlineContainer.transform)),
                Hidden = new Dynamic<bool>(() => !visual.offlineContainer.activeSelf),
            };
            var submit = new Button("feedback:submit", () => Guard(Submit))
            {
                Label = new Dynamic<string>(() => GameText.Label(visual.submitButton)),
            }.Mirror(visual.submitButton);
            submit.Enabled = new Dynamic<bool>(() => CanSubmit);
            var cancel = new Button("feedback:cancel", () => Guard(Cancel))
            {
                Label = new Dynamic<string>(() =>
                {
                    var label = GameText.Label(visual.cancelButton);
                    return string.IsNullOrWhiteSpace(label) ? GameText.DialogOption("Cancel") : label;
                }),
                Enabled = new Dynamic<bool>(() => !_pending),
            };
            cancel.SetFocusSound(() => { if (Usable) visual.cancelButton.PlayHoverAudio(); });
            _root = Dialog.Make("feedback", new Dynamic<string>(() => GameText.UI("UI_FeedbackScreen_Title")),
                new Widget[] { _input, replay, offline }, new[] { submit, cancel });
            _root.Layer = 90;
            _root.Hidden = new Dynamic<bool>(() => !Usable);
            // Enter elsewhere must never submit an unfinished report by default.
            _root.SetDefaultActionWidget(cancel);
            _root.OnCancel.Subscribe(e =>
            {
                if (e.When != EventWhen.Before) return;
                e.Prevent();
                Guard(Cancel);
            });
            Sync();
            UIManager.Instance.Add(_root, focusTarget: OnlinePage ? (Widget)_input : offline);
        }

        private static void Sync()
        {
            var manager = UIManager.Instance;
            if (manager == null || _root == null) return;
            var focus = manager.CaptureFocus(_root);
            manager.Batch(() =>
            {
                bool changed = false;
                foreach (var widget in _root.Walk())
                {
                    var state = (widget.IsHidden(), widget.IsEnabled(), widget.GetLabel(), widget.GetValue());
                    if (States.TryGetValue(widget, out var previous) && previous == state) continue;
                    States[widget] = state;
                    widget.Refresh();
                    changed = true;
                }
                if (changed && focus != null) manager.RestoreFocus(_root, focus, announce: false);
            });
        }

        internal static void Tick() => Guard(() =>
        {
            if (_visual == null || _screen == null) { Shutdown(); return; }
            if (!_screen.IsOpen()) { RemoveDialog(); return; }
            if (_root == null && _visual.IsVisible() && UIManager.Instance != null) Build();
            Sync();
        });

        private static void RemoveDialog()
        {
            if (_root != null && !_root.Destroyed) _root.RemoveFromParent(destroy: true);
            _root = null;
            _input = null;
            _pending = _syncingText = false;
            States.Clear();
        }

        internal static void Shutdown()
        {
            RemoveDialog();
            UIManager.Instance?.UnbindGesture("Feedback.Toggle");
            _visual = null;
            _screen = null;
            _opening = false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(NativeScreen), "OnRegisterVisual")]
        private static void Register(NativeScreen __instance, FeedbackScreenVisual visual) => Guard(() =>
        {
            Shutdown();
            _screen = __instance;
            _visual = visual;
            UIManager.Instance?.BindGesture(new InputBinding
            {
                Id = "Feedback.Toggle", Key = Key.F8, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "feedback.toggle", When = e => CanToggle(),
                Action = e => { e.Prevent(); Guard(Toggle); },
            });
        });

        // The mod owns editing; retire the native delayed field activation on show and close.
        [HarmonyPostfix, HarmonyPatch(typeof(FeedbackScreenVisual), nameof(FeedbackScreenVisual.SetVisible))]
        private static void Visibility(FeedbackScreenVisual __instance) => Guard(() =>
        {
            if (__instance == _visual) __instance.KillCoroutine();
        });

        [HarmonyPostfix, HarmonyPatch(typeof(BaseScreenVisual), "OnDestroy")]
        private static void Destroy(BaseScreenVisual __instance) => Guard(() =>
        {
            if (ReferenceEquals(__instance, _visual)) Shutdown();
        });

        private static void BindNewline(EditBox input) => input.Bind(new InputBinding
        {
            Id = "Enter", Key = Key.Enter, Phase = InputPhase.Press, AllowRepeat = false,
            Description = "feedback.newline",
            Action = e => { e.Prevent(); input.InsertText("\n"); },
        });
    }
}
