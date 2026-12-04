using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using InkboundAccess.Exploration;
using InkboundAccess.Screens;
using UnityEngine;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Buffers
{
    /// <summary>Global review gestures and the focused widget source, owned by one UI manager.</summary>
    public sealed class ReviewBuffers : IDisposable
    {
        private readonly UIManager _manager;
        private readonly IDisposable _focusSubscription;
        private string _context;
        private int? _scanner, _navigation;
        private int _cursorRevision = -1;
        private float _nextCheck;
        private static readonly Key[] ShortcutKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5,
            Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0, Key.Minus, Key.Equals };
        public BufferCollection Collection { get; }

        internal ReviewBuffers(UIManager manager)
        {
            _manager = manager;
            Collection = new BufferCollection(e => Plugin.Log.LogError("[buffers] " + e), TextUtil.StripRichText);
            Collection.Register(() => ItemBufferSources.Collect(_manager.FocusedWidget), 0);
            Collection.Register(CollectInterface, 1, mayContainKey: key => key.StartsWith("ui:", StringComparison.Ordinal));
            Collection.Register(GameBufferSources.PlayerBuffers, 6, BufferSlot.Player,
                key => key.EndsWith(":player", StringComparison.Ordinal));
            Collection.Register(GameBufferSources.ScannerBuffers, 2, BufferSlot.Scanner,
                key => key.IndexOf(":scanner:", StringComparison.Ordinal) >= 0);
            Collection.Register(GameBufferSources.NavigationCursorBuffers, 3, BufferSlot.NavigationCursor,
                key => key.IndexOf(":nav:", StringComparison.Ordinal) >= 0);
            Collection.Register(HazardBuffers.Collect, 4, mayContainKey: key =>
                key.IndexOf(":hazard:", StringComparison.Ordinal) >= 0 || key.IndexOf(":aura:", StringComparison.Ordinal) >= 0
                || key.IndexOf(":spawn:", StringComparison.Ordinal) >= 0);
            Collection.Register(GameBufferSources.RunBuffers, 10, BufferSlot.Run,
                key => key.EndsWith(":run", StringComparison.Ordinal));
            Collection.Register(ChatScreen.Buffers, 15, BufferSlot.Chat, key => key == "chat");
            Collection.Register(Events.GameEventLog.Buffers, 20, BufferSlot.Events, key => key == "events");
            _focusSubscription = manager.OnFocusChanged.Subscribe(e =>
            {
                if (e.When == EventWhen.Before)
                {
                    // Live screens restore focus even when the player has not moved it.
                    // Keep manual buffer/line selection through those equivalent restores.
                    var previous = e.OldPath.Count > 0 ? e.OldPath[e.OldPath.Count - 1] : null;
                    if (previous != null && e.FocusedWidget != null && e.Path.Count > 0
                        && e.OldPath[0] == e.Path[0]
                        && previous.EffectiveFocusKey == e.FocusedWidget.EffectiveFocusKey) return;
                    using var read = GameBufferSources.BeginRead();
                    string preferred = null;
                    if (GameBufferSources.Available && e.FocusedWidget?.Id == "navigation" && NavigationCursor.InitializedForWorld)
                    {
                        var item = GameBufferSources.NavigationSubject();
                        if (item != null) preferred = GameBufferSources.NavKey(item.Id);
                    }
                    Collection.AutoSelect(preferred);
                }
            });
            Bind(BufferCommand.Previous, Key.LeftArrow, "buffers.previous");
            Bind(BufferCommand.Next, Key.RightArrow, "buffers.next");
            Bind(BufferCommand.PreviousLine, Key.UpArrow, "buffers.previous_line");
            Bind(BufferCommand.NextLine, Key.DownArrow, "buffers.next_line");
            Bind(BufferCommand.FirstLine, Key.Home, "buffers.first_line");
            Bind(BufferCommand.LastLine, Key.End, "buffers.last_line");
            for (int i = 0; i < ShortcutKeys.Length; i++) BindShortcut(i);
            manager.BindGesture(new InputBinding {
                Id = "Buffers.ShareFocus", Key = Key.F3, Shift = true, AllowRepeat = false,
                Description = "chat.share_focus", Action = e => {
                    e.Prevent();
                    var info = _manager.FocusedWidget?.GetInfo();
                    if (info == null) return;
                    ChatScreen.SendPartyText(Message.Join("\n", Message.Raw(info.Label),
                        Message.Raw(info.Value), Message.Raw(info.Description)).Resolve());
                },
            });
            manager.BindGesture(new InputBinding {
                Id = "Buffers.ShareEntry", Key = Key.F4, Shift = true, AllowRepeat = false,
                Description = "chat.share_buffer", Action = e => {
                    e.Prevent();
                    BufferReadout readout;
                    using (GameBufferSources.BeginRead())
                    {
                        Tick(force: true);
                        readout = Collection.Run(BufferCommand.CurrentLine);
                    }
                    if (readout == null) ScreenReader.Say(Loc.T("buffers.none"));
                    else ChatScreen.SendPartyText(readout.Text);
                },
            });
        }

        private void BindShortcut(int shortcut)
        {
            _manager.BindGesture(new InputBinding {
                Id = "Buffers.Select" + shortcut, Key = ShortcutKeys[shortcut], Alt = true,
                Phase = InputPhase.Press, AllowRepeat = false, Description = "buffers.select",
                HelpText = () => shortcut < 3 ? Loc.T("buffers.select." + (BufferSlot)shortcut)
                    : shortcut == 9 ? Loc.T("buffers.select.Run") : shortcut == 10 ? Loc.T("buffers.select.Chat")
                    : shortcut == 11 ? Loc.T("buffers.select.Events") : Loc.T("buffers.select_number", new { number = shortcut + 1 }),
                Available = () => { using (GameBufferSources.BeginRead()) return Collection.HasShortcut(shortcut); },
                Action = e => {
                    e.Prevent();
                    BufferReadout readout;
                    using (GameBufferSources.BeginRead())
                    {
                        Tick(force: true);
                        readout = Collection.SelectShortcut(shortcut);
                    }
                    string unavailable = shortcut < 3 ? Loc.T("buffers.no_active." + (BufferSlot)shortcut)
                        : shortcut == 9 ? Loc.T("buffers.no_active.Run")
                        : shortcut == 10 ? Loc.T("buffers.no_active.Chat")
                        : shortcut == 11 ? Loc.T("buffers.no_active.Events")
                        : Loc.T("buffers.no_active_number", new { number = shortcut + 1 });
                    Speak(readout, unavailable);
                },
            });
        }

        private static void Speak(BufferReadout readout, string unavailable)
        {
            if (readout == null) ScreenReader.Say(unavailable);
            else ScreenReader.Say(readout.IncludeLabel
                ? Loc.T("buffers.entry", new { name = readout.Label, text = readout.Text }) : readout.Text);
        }

        private IEnumerable<ReviewBuffer> CollectInterface()
        {
            var widget = _manager.FocusedWidget;
            if (widget == null || widget.Manager != _manager || widget.IsHidden()) yield break;
            if (ItemBufferSources.HasSubject(widget)) yield break;
            for (var ancestor = widget; ancestor != null; ancestor = ancestor.Parent)
                if (ancestor is GameView) yield break;
            yield return new ReviewBuffer("ui:" + widget.Id, Loc.T("buffers.interface"), () =>
            {
                if (_manager.FocusedWidget != widget || widget.Manager != _manager || widget.IsHidden())
                    return Array.Empty<string>();
                var info = widget.GetInfo();
                return new[] { info.Label, info.Value, info.Description }
                    .Concat(widget.ReviewDetails?.Invoke() ?? Array.Empty<string>())
                    .SelectMany(text => TextUtil.ReviewSections(text, UIPreferences.ReviewLength?.Value ?? 75)).ToArray();
            });
        }

        internal void Tick(bool force = false)
        {
            if (!force && Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + .15f;
            if (!GameBufferSources.Available)
            {
                if (_context != null) Collection.AutoSelect();
                _context = null; _scanner = _navigation = null;
                _cursorRevision = -1;
                return;
            }
            using var read = GameBufferSources.BeginRead();
            string context = GameBufferSources.Context;
            int? scanner = Scanner.SelectedId;
            bool inspectCursor = force || context != _context || _cursorRevision != NavigationCursor.CursorRevision;
            int? navigation = _navigation;
            if (NavigationCursor.InitializedForWorld && NavigationCursor.CursorSettled)
            {
                var hit = NavigationCursor.Hit();
                navigation = hit?.Id;
                if (hit == null)
                    navigation = inspectCursor || _navigation >= 0 ? GameBufferSources.NavigationSubject()?.Id : _navigation;
            }
            if (NavigationCursor.CursorSettled) _cursorRevision = NavigationCursor.CursorRevision;
            bool changed = context != _context || scanner != _scanner || navigation != _navigation;
            string preferred = scanner != _scanner && scanner.HasValue ? GameBufferSources.ScannerKey(scanner.Value)
                : navigation != _navigation && navigation.HasValue ? GameBufferSources.NavKey(navigation.Value) : null;
            _context = context; _scanner = scanner; _navigation = navigation;
            // Menus retain their Interface preference. Polling is silent and does not move accessible focus.
            if (changed && GameViewScreen.View?.HasFocus == true) Collection.AutoSelect(preferred);
        }

        private void Bind(BufferCommand command, Key key, string description)
        {
            _manager.BindGesture(new InputBinding
            {
                Id = "Buffers." + command, Key = key, Alt = true, Description = description,
                Available = () => { using (GameBufferSources.BeginRead()) return Collection.HasAny(); },
                Action = e =>
                {
                    e.Prevent();
                    BufferReadout readout;
                    using (GameBufferSources.BeginRead())
                    {
                        Tick(force: true);
                        readout = Collection.Run(command);
                    }
                    Speak(readout, Loc.T("buffers.none"));
                },
            });
        }

        public void Dispose()
        {
            _focusSubscription.Dispose();
            _manager.UnbindGesture("Buffers.ShareFocus");
            _manager.UnbindGesture("Buffers.ShareEntry");
            foreach (BufferCommand command in Enum.GetValues(typeof(BufferCommand))) _manager.UnbindGesture("Buffers." + command);
            for (int i = 0; i < ShortcutKeys.Length; i++) _manager.UnbindGesture("Buffers.Select" + i);
            Collection.Reset();
        }
    }
}
