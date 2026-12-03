using System;
using System.Collections.Generic;
using InkboundAccess.Events;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using UnityEngine;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.UI.Widgets
{
    /// <summary>Characters an <see cref="EditBox"/> accepts.</summary>
    public enum EditMode
    {
        Normal,
        LettersOnly,
        NumbersOnly,
        AlphanumericOnly,
        /// <summary>Digits plus space, '+' and '-', e.g. for signed or relative numbers.</summary>
        NumericSymbols,
    }

    /// <summary>
    /// Editable text. <see cref="Text"/> is the committed value, <see cref="Buffer"/> the edit in progress:
    /// BeginEdit copies the value into the buffer, Commit promotes the buffer (ValueChange Before, preventable,
    /// then a deferred After), Cancel discards it. Characters arrive through <see cref="OnCharInput"/>, so the
    /// keyboard layout and dead keys apply; keys that type characters are claimed while editing.
    ///
    /// Set <see cref="AlwaysEdit"/> to edit on focus and never leave edit mode; pair it with
    /// <see cref="ReadOnly"/> for navigable text viewers. Cursor positions are UTF-16 offsets ("before this
    /// index"). Read-only fields wrap at the configured review length.
    /// </summary>
    public class EditBox : Widget, ICharInputHandler
    {
        private string _value = "", _buffer = "", _original = "";
        private string _composition = "";
        private int _cursor;
        private int? _selStart;
        private int? _lineHint, _preferredColumn;
        private EditTextLayout _layout;
        private const int HistoryLimit = 100, SpeakLimit = 500;
        private enum ChangeKind { Separate, Typing, Backspace, Delete }
        private ChangeKind _lastChange;
        private readonly List<(string Text, int Cursor, int? Anchor)> _undo = new List<(string, int, int?)>();
        private readonly List<(string Text, int Cursor, int? Anchor)> _redo = new List<(string, int, int?)>();
        private bool _active, _suspended, _readOnly, _alwaysEdit, _enterToCommit = true, _multiline = true;
        private EventSource<ValueChangeEvent> _textChange;

        public EditBox(string id = null) : base(id)
        {
            Role = "edit";
            BindKeys();
            OnInput.Subscribe(ClaimCharacterKey);
            OnFocus.Subscribe(e =>
            {
                if (e.When != EventWhen.Before) return;
                if (e.Direction == FocusDirection.Enter) OnFocusEnter();
                else OnFocusLeave(e.OpensHelp);
            });
            OnUnmounted.Subscribe(e =>
            {
                if (!_suspended) return;
                _suspended = false;
                OnFocusLeave(false);
            });
        }

        /// <summary>Thrown whenever the buffer changes (typing, deletion, paste, cancel). Value is the buffer.</summary>
        public EventSource<ValueChangeEvent> OnTextChange => Source(ref _textChange, "TextChange");

        public string Text => _value;
        public string Buffer => _buffer;
        public bool IsEditing => _active;
        public int Cursor => _cursor;
        internal bool CanCompose => _active && !_readOnly && HasFocus && IsEnabled() && !IsHidden();

        public bool ReadOnly
        {
            get => _readOnly;
            set
            {
                _readOnly = value;
                ResetMovement();
                Role = value ? "edit_readonly" : "edit";
                if (HasFocus) Manager?.UpdateImeTarget();
                // Select-all on edit would dump a viewer's whole text to speech.
                if (!value) return;
                HighlightOnEdit = false;
                _selStart = null;
                if (_active) _cursor = 0;
            }
        }

        /// <summary>Enters edit mode immediately (silently) and on every focus; Escape no longer cancels.</summary>
        public bool AlwaysEdit
        {
            get => _alwaysEdit;
            set
            {
                _alwaysEdit = value;
                if (value && !_active) BeginEdit(silent: true);
            }
        }

        /// <summary>Select the whole text when editing starts, so typing replaces it.</summary>
        public bool HighlightOnEdit { get; set; } = true;

        public EditMode Mode { get; set; }
        public int? MaxCharacters { get; set; }

        /// <summary>Per-keystroke guard on the proposed buffer; a rejected insertion is dropped silently.</summary>
        public Func<string, bool> Validator { get; set; }

        /// <summary>Commit guard: returns null to allow, or an error message that is spoken and blocks the commit.</summary>
        public Func<string, string> CommitValidator { get; set; }

        /// <summary>Enter commits. When off, Enter while editing bubbles up (e.g. to a dialog's default action).</summary>
        public bool EnterToCommit
        {
            get => _enterToCommit;
            set => _enterToCommit = value;
        }

        /// <summary>Allows newline input. Single-line fields keep all cursor and selection commands.</summary>
        public bool Multiline
        {
            get => _multiline;
            set => _multiline = value;
        }

        public bool PasswordMask { get; set; }

        /// <summary>Every buffer change also becomes the committed text, without commit events.</summary>
        public bool CommitOnBufferChanged { get; set; }

        /// <summary>AlwaysEdit boxes commit when focus leaves; others always cancel.</summary>
        public bool CommitOnFocusLeave { get; set; } = true;

        /// <summary>Sets the committed text (and the buffer). Newlines are normalized.</summary>
        public void SetText(string text, bool announce = false)
        {
            CheckAlive();
            text = Normalize(text);
            _buffer = text;
            // Read-only viewers anchor at the top so refreshed content doesn't drop the cursor on the last line.
            _cursor = _readOnly ? 0 : text.Length;
            _selStart = null;
            ResetMovement();
            ClearHistory();
            if (_active) _original = text;
            _value = text;
            FireTextChanged();
            Refresh();
            if (announce && HasFocus) Announce(SpeechElement.Value);
        }

        // Speech.

        /// <summary>What the cursor is on: the selection if any, otherwise the current line.</summary>
        public override string GetValue()
        {
            if (Value.IsSet) return base.GetValue();
            var buffer = _active ? _buffer : _value;
            if (buffer == "") return "";
            string text;
            if (_active && SelectionRange() is (int a, int b))
                text = buffer.Substring(a, b - a);
            else
            {
                var layout = LayoutFor(buffer);
                var (start, end) = layout.Line(layout.LineAt(Math.Min(_cursor, buffer.Length), _lineHint));
                text = buffer.Substring(start, end - start);
            }
            return Mask(text);
        }

        /// <summary>The interaction hint for the current edit state, before any caller description.</summary>
        public override string GetDescription()
        {
            var description = base.GetDescription();
            if (_readOnly) return description;
            var hint = _alwaysEdit ? Loc.T("edit.hint_type") : !_active ? Loc.T("edit.hint_press_enter") : "";
            if (hint == "") return description;
            if (description == "") return hint;
            return hint + " " + description;
        }

        internal string Mask(string text) =>
            PasswordMask && !string.IsNullOrEmpty(text) ? new string('*', text.Length) : text ?? "";

        private static void Say(string text) => ScreenReader.Say(text);

        private static void SayLines(string first, string second)
        {
            ScreenReader.Say(first);
            ScreenReader.Say(second);
        }

        // Edit lifecycle.

        /// <summary>
        /// Enters edit mode. Unless silent, speaks "Editing {label}: {selection or current line}"; focus entry and
        /// AlwaysEdit pass silent so the focus announcement isn't doubled.
        /// </summary>
        public void BeginEdit(bool silent = false)
        {
            _buffer = _value;
            _active = true;
            _original = _value;
            ResetMovement();
            ClearHistory();
            if (!silent && HighlightOnEdit && !_readOnly && _buffer.Length > 0)
            {
                _selStart = 0;
                _cursor = _buffer.Length;
            }
            else
            {
                _cursor = _readOnly ? 0 : _buffer.Length;
                _selStart = null;
            }
            if (HasFocus) Manager?.UpdateImeTarget();
            if (silent) return;

            var label = GetLabel();
            if (_selStart != null)
            {
                if (_buffer.Length > SpeakLimit)
                {
                    Say(Loc.T("edit.activate_selected_count", new { label, count = _buffer.Length }));
                    return;
                }
                var spoken = Mask(_buffer);
                Say(Loc.T("edit.activate_selected", new { label, text = spoken == "" ? Loc.T("edit.blank") : spoken }));
            }
            else
            {
                Say(Loc.T("edit.activate", new { label, text = LineText(CurrentLine) }));
            }
        }

        public bool Commit()
        {
            var text = _buffer;
            var error = CommitValidator?.Invoke(text);
            if (error != null)
            {
                Say(error);
                return false;
            }
            var old = _value;
            var e = Emit(OnValueChange, new ValueChangeEvent { When = EventWhen.Before, OldValue = old, Value = text });
            if (e.Prevented || Destroyed) return false;
            if (!_alwaysEdit) _active = false;
            _selStart = null;
            ResetMovement();
            if (_alwaysEdit) EndGrouping();
            else ClearHistory();
            if (HasFocus) Manager?.UpdateImeTarget();
            _value = text;
            Complete(OnValueChange, new ValueChangeEvent { When = EventWhen.After, OldValue = old, Value = text });
            // AlwaysEdit boxes commit on every Enter as part of normal use; listeners confirm if they need to.
            if (!_alwaysEdit) ScreenReader.Say(Loc.T("edit.committed", new { text = Mask(text) }));
            return true;
        }

        public void Cancel()
        {
            bool changed = _buffer != _original;
            _active = false;
            _selStart = null;
            _buffer = _original;
            _cursor = _buffer.Length;
            ResetMovement();
            ClearHistory();
            if (HasFocus) Manager?.UpdateImeTarget();
            ScreenReader.Say(Loc.T("edit.cancelled"));
            if (changed) FireTextChanged();
        }

        private void OnFocusEnter()
        {
            // Back from help: keep the text, cursor and selection as they were.
            if (_suspended) { _suspended = false; return; }
            if (_alwaysEdit && !_active) BeginEdit(silent: true);
            if (_alwaysEdit && HighlightOnEdit && !_readOnly && _buffer.Length > 0)
            {
                EndGrouping();
                _selStart = 0;
                _cursor = _buffer.Length;
            }
        }

        // Leaving mid-edit would strand the buffer, so it is cancelled; AlwaysEdit boxes keep their text live.
        private void OnFocusLeave(bool opensHelp)
        {
            if (opensHelp && _active) { _suspended = true; return; }
            EndGrouping();
            if (_active && !_alwaysEdit) Cancel();
            else if (_alwaysEdit && !_readOnly && CommitOnFocusLeave) Commit();
        }

        private void FireTextChanged()
        {
            if (CommitOnBufferChanged) _value = _buffer;
            Emit(OnTextChange, new ValueChangeEvent { When = EventWhen.After, Value = _buffer });
        }

        // Character input.

        internal bool UpdateComposition(string text)
        {
            bool accepts = CanCompose;
            if (!accepts) text = "";
            if (_composition == text) return accepts;
            _composition = text;
            if (text.Length > 0) Say(Mask(text));
            return accepts;
        }

        public bool OnCharInput(string text)
        {
            if (!_active) return false;
            if (_readOnly || !IsEnabled()) return true;
            ReplaceSelection(text, ChangeKind.Typing,
                accepted => Say(PasswordMask ? "*" : SpeakableChar(accepted)));
            return true;
        }

        private static bool CharAllowed(EditMode mode, string text, int index)
        {
            char c = text[index];
            switch (mode)
            {
                case EditMode.NumbersOnly: return c >= '0' && c <= '9';
                case EditMode.LettersOnly: return char.IsLetter(text, index);
                case EditMode.AlphanumericOnly: return char.IsLetterOrDigit(text, index);
                case EditMode.NumericSymbols: return (c >= '0' && c <= '9') || c == '+' || c == '-' || c == ' ';
                default: return true;
            }
        }

        internal static string SpeakableChar(string ch)
        {
            if (ch == "" || ch == "\n") return Loc.T("edit.blank");
            if (ch == " ") return Loc.T("key.Space");
            if (ch == "\t") return Loc.T("key.Tab");
            return ch;
        }

        /// <summary>
        /// While editing, presses of keys that type characters are claimed so the game never sees them; the
        /// character itself arrives as text input. AltGr (Ctrl+Alt) chords type characters on many layouts.
        /// </summary>
        private void ClaimCharacterKey(InputEvent e)
        {
            if (ClaimsInput(e)) e.Prevent();
        }

        internal override bool ClaimsInput(InputEvent e) =>
            _active && e.Phase == InputPhase.Press && !e.Gui && e.Ctrl == e.Alt && IsCharacterKey(e.Key);

        private static bool IsCharacterKey(Key key) =>
            key == Key.Space
            || (key >= Key.Backquote && key <= Key.Digit0)
            || (key >= Key.NumpadDivide && key <= Key.Numpad9)
            || (key >= Key.OEM1 && key <= Key.OEM5);

        // Mutation.

        private static string Normalize(string text) => (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');

        /// <summary>Inserts text as a single edit and notifies listeners.</summary>
        public bool InsertText(string text)
        {
            return ReplaceSelection(text, ChangeKind.Separate, accepted => Say(Mask(SpeakableChar(accepted))));
        }

        private bool ReplaceSelection(string text, ChangeKind kind, Action<string> announce)
        {
            if (_readOnly || !IsEnabled()) return false;
            text = Normalize(text);
            if (!_multiline) text = text.Replace("\n", "");
            if (Mode != EditMode.Normal)
            {
                for (int i = 0; i < text.Length; i += char.IsSurrogatePair(text, i) ? 2 : 1)
                    if (!CharAllowed(Mode, text, i)) return false;
            }
            if (text.Length == 0) return false;

            var (start, end) = SelectionRange() ?? (_cursor, _cursor);
            if (MaxCharacters is int max)
            {
                int room = max - (_buffer.Length - (end - start));
                if (room <= 0)
                    return false;
                if (room < text.Length)
                {
                    int accepted = new EditTextLayout(text, 0).Floor(room);
                    if (accepted == 0) return false;
                    text = text.Substring(0, accepted);
                }
            }
            var proposed = _buffer.Substring(0, start) + text + _buffer.Substring(end);
            if (Validator != null && !Validator(proposed)) return false;
            ApplyEdit(proposed, start + text.Length, kind, text, announce);
            return true;
        }

        private (int Start, int End)? SelectionRange() => Range(_selStart, _cursor);

        private static (int Start, int End)? Range(int? anchor, int cursor)
        {
            if (!(anchor is int start) || start == cursor) return null;
            return (Math.Min(start, cursor), Math.Max(start, cursor));
        }

        public string GetSelectedText()
        {
            var range = SelectionRange();
            return range is (int a, int b) ? _buffer.Substring(a, b - a) : "";
        }

        private void Delete(int start, int end, ChangeKind kind)
        {
            if (SelectionRange() is (int a, int b))
            {
                (start, end) = (a, b);
                kind = ChangeKind.Separate;
            }
            if (end <= start) return;
            ApplyEdit(_buffer.Remove(start, end - start), start, kind,
                _buffer.Substring(start, end - start), deleted => Say(Mask(SpeakableChar(deleted))));
        }

        private void ApplyEdit(string text, int cursor, ChangeKind kind, string affected, Action<string> announce)
        {
            bool changed = _buffer != text;
            if (changed)
            {
                if (kind == ChangeKind.Separate || _lastChange != kind || SelectionRange() != null)
                    Push(_undo);
                _redo.Clear();
                _buffer = text;
            }
            _lastChange = changed ? kind : ChangeKind.Separate;
            _selStart = null;
            ResetMovement();
            int floor = Layout.Floor(cursor);
            _cursor = floor == cursor ? cursor : Layout.Next(floor);
            announce(affected);
            if (changed) FireTextChanged();
        }

        private void Push(List<(string Text, int Cursor, int? Anchor)> history)
        {
            if (history.Count == HistoryLimit) history.RemoveAt(0);
            history.Add((_buffer, _cursor, _selStart));
        }

        private void RestoreEdit(bool redo)
        {
            var source = redo ? _redo : _undo;
            if (source.Count == 0) return;
            Push(redo ? _undo : _redo);
            (_buffer, _cursor, _selStart) = source[source.Count - 1];
            source.RemoveAt(source.Count - 1);
            EndGrouping();
            ResetMovement();
            Say(Loc.T(redo ? "edit.redone" : "edit.undone"));
            FireTextChanged();
        }

        private void EndGrouping() => _lastChange = ChangeKind.Separate;

        private void ClearHistory()
        {
            EndGrouping();
            _undo.Clear();
            _redo.Clear();
        }

        public void SelectAll()
        {
            EndGrouping();
            ResetMovement();
            if (_buffer.Length == 0)
            {
                Say(Loc.T("edit.blank"));
                return;
            }
            _selStart = 0;
            _cursor = _buffer.Length;
            Say(FormatSelected(_buffer));
        }

        // Selection announcements; long spans collapse to a character count.

        private string FormatSpan(string key, string text) => text.Length > SpeakLimit
            || (text.Length > 1 && string.IsNullOrWhiteSpace(text))
            ? Loc.T(key + "_count", new { count = text.Length })
            : Loc.T(key, new { text = Mask(SpeakableChar(text)) });

        private string FormatSelected(string text) => FormatSpan("edit.selected", text);
        private string FormatUnselected(string text) => FormatSpan("edit.unselected", text);

        private EditTextLayout Layout => LayoutFor(_buffer);

        private EditTextLayout LayoutFor(string text)
        {
            int width = _readOnly ? UIPreferences.ReviewLength?.Value ?? 75 : 0;
            if (_layout?.Text != text || _layout.Width != width)
            {
                _layout = new EditTextLayout(text, width);
                ResetMovement();
            }
            return _layout;
        }

        private void ResetMovement() => (_lineHint, _preferredColumn) = (null, null);

        private int CurrentLine => Layout.LineAt(_cursor, _lineHint);

        private string LineText(int line)
        {
            var (start, end) = Layout.Line(line);
            var text = _buffer.Substring(start, end - start);
            return string.IsNullOrWhiteSpace(text) ? Loc.T("edit.blank") : Mask(text);
        }

        private string CharText(int pos) => Mask(SpeakableChar(Layout.CharacterAt(pos)));
        private string WordText(int pos) => Mask(SpeakableChar(Layout.WordAt(pos)));

        /// <summary>Speaks the landing text, then queues an "unselected" notice if a selection was dropped.</summary>
        private void SpeakWithDeselect(string primary, int? prevSelStart, int prevCursor)
        {
            if (!(prevSelStart is int start))
            {
                Say(primary);
                return;
            }
            int a = Math.Min(start, prevCursor), b = Math.Max(start, prevCursor);
            if (b <= a)
            {
                Say(primary);
                return;
            }
            SayLines(primary, FormatUnselected(_buffer.Substring(a, b - a)));
        }

        private void SpeakSelectionChange(int anchor, int oldCursor)
        {
            if (oldCursor == _cursor) return;
            if (_cursor == anchor || (oldCursor < anchor && _cursor > anchor) || (oldCursor > anchor && _cursor < anchor))
            {
                Say(FormatUnselected(SpanBetween(anchor, oldCursor)));
                if (_cursor != anchor) Say(FormatSelected(SpanBetween(anchor, _cursor)));
                return;
            }
            var span = SpanBetween(oldCursor, _cursor);
            Say(Math.Abs(_cursor - anchor) > Math.Abs(oldCursor - anchor) ? FormatSelected(span) : FormatUnselected(span));
        }

        private string SpanBetween(int a, int b) => _buffer.Substring(Math.Min(a, b), Math.Abs(a - b));

        private void MoveTo(int target, bool shift, Func<string> landing)
        {
            EndGrouping();
            int oldCursor = _cursor;
            var oldAnchor = _selStart;
            _cursor = target;
            int anchor = oldAnchor ?? oldCursor;
            _selStart = shift && anchor != target ? anchor : (int?)null;
            if (shift) SpeakSelectionChange(anchor, oldCursor);
            else SpeakWithDeselect(landing(), oldAnchor, oldCursor);
        }

        private void MoveCursor(int direction, bool shift, bool word)
        {
            ResetMovement();
            int target;
            if (!word && !shift && SelectionRange() is (int start, int end))
                target = direction < 0 ? start : end;
            else if (word)
                target = direction < 0 ? Layout.WordLeft(_cursor) : Layout.WordRight(_cursor);
            else
                target = direction < 0 ? Layout.Previous(_cursor) : Layout.Next(_cursor);
            MoveTo(target, shift, () => word ? WordText(target) : CharText(target));
        }

        private void MoveToEdge(bool end, bool shift, bool document = false)
        {
            int line = document ? end ? Layout.LineCount - 1 : 0 : CurrentLine;
            int target = end ? Layout.EndOfLine(line) : Layout.Line(line).Start;
            _preferredColumn = null;
            _lineHint = line;
            MoveTo(target, shift, () => document ? LineText(line) : CharText(target));
        }

        private void MoveLine(int direction, bool shift)
        {
            int line = CurrentLine;
            int next = line + direction;
            if (next < 0 || next >= Layout.LineCount)
            {
                if (!shift) MoveTo(_cursor, false, () => LineText(line));
                return;
            }
            int column = _preferredColumn ?? Layout.Column(line, _cursor);
            _preferredColumn = column;
            _lineHint = next;
            MoveTo(Layout.AtColumn(next, column), shift, () => LineText(next));
        }

        private void MoveParagraph(bool forward, bool shift)
        {
            ResetMovement();
            int boundary = forward
                ? _buffer.IndexOf('\n', _cursor)
                : _cursor == 0 ? -1 : _buffer.LastIndexOf('\n', _cursor - 1);
            if (!forward && boundary == _cursor - 1 && boundary >= 0)
                boundary = boundary == 0 ? -1 : _buffer.LastIndexOf('\n', boundary - 1);
            int target = forward && boundary < 0 ? _buffer.Length : boundary + 1;
            MoveTo(target, shift, () => LineText(CurrentLine));
        }

        private void Copy(bool cut = false)
        {
            EndGrouping();
            if (PasswordMask || !(SelectionRange() is (int start, int end))) return;
            var text = _buffer.Substring(start, end - start);
            GUIUtility.systemCopyBuffer = text.Replace("\n", "\r\n");
            if (cut)
                ApplyEdit(_buffer.Remove(start, end - start), start, ChangeKind.Separate, text,
                    affected => Say(FormatSpan("edit.cut", affected)));
            else Say(FormatSpan("edit.copied", text));
        }

        private void Paste() => ReplaceSelection(GUIUtility.systemCopyBuffer, ChangeKind.Separate,
            accepted => Say(FormatSpan("edit.pasted", accepted)));

        // Bindings. Most apply only while editing and otherwise bubble.

        private void BindKeys()
        {
            Bind(new InputBinding
            {
                Id = "Enter", Key = Key.Enter, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.edit_enter",
                Available = () => !_active || (!_readOnly && _enterToCommit), PassThrough = true,
                Action = e =>
                {
                    if (!_active)
                    {
                        e.Prevent();
                        BeginEdit();
                        return;
                    }
                    if (_readOnly || !_enterToCommit) return;
                    e.Prevent();
                    Commit();
                },
            });
            Bind(new InputBinding
            {
                Id = "Cancel", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.edit_cancel",
                When = _ => _active && !_alwaysEdit,
                Action = e =>
                {
                    e.Prevent();
                    Cancel();
                },
            });

            BindEdit("DeleteBack", Key.Backspace, false, false, "action.delete_back",
                () => Delete(Layout.Previous(_cursor), _cursor, ChangeKind.Backspace), write: true);
            BindEdit("DeleteWordBack", Key.Backspace, false, true, "action.delete_word_back",
                () => Delete(Layout.WordLeft(_cursor), _cursor, ChangeKind.Separate), write: true);
            BindEdit("DeleteForward", Key.Delete, false, false, "action.delete_forward",
                () => Delete(_cursor, Layout.Next(_cursor), ChangeKind.Delete), write: true);
            BindEdit("DeleteWordForward", Key.Delete, false, true, "action.delete_word_forward",
                () => Delete(_cursor, Layout.WordRight(_cursor), ChangeKind.Separate), write: true);

            BindEdit("CursorLeft", Key.LeftArrow, false, false, "action.cursor_left", () => MoveCursor(-1, false, false));
            BindEdit("SelectLeft", Key.LeftArrow, true, false, "action.select_left", () => MoveCursor(-1, true, false));
            BindEdit("WordLeft", Key.LeftArrow, false, true, "action.word_left", () => MoveCursor(-1, false, true));
            BindEdit("SelectWordLeft", Key.LeftArrow, true, true, "action.select_word_left", () => MoveCursor(-1, true, true));
            BindEdit("CursorRight", Key.RightArrow, false, false, "action.cursor_right", () => MoveCursor(1, false, false));
            BindEdit("SelectRight", Key.RightArrow, true, false, "action.select_right", () => MoveCursor(1, true, false));
            BindEdit("WordRight", Key.RightArrow, false, true, "action.word_right", () => MoveCursor(1, false, true));
            BindEdit("SelectWordRight", Key.RightArrow, true, true, "action.select_word_right", () => MoveCursor(1, true, true));

            BindEdit("LineStart", Key.Home, false, false, "action.line_start",
                () => MoveToEdge(false, false));
            BindEdit("SelectToLineStart", Key.Home, true, false, "action.select_to_line_start",
                () => MoveToEdge(false, true));
            BindEdit("LineEnd", Key.End, false, false, "action.line_end",
                () => MoveToEdge(true, false));
            BindEdit("SelectToLineEnd", Key.End, true, false, "action.select_to_line_end",
                () => MoveToEdge(true, true));
            BindEdit("DocumentStart", Key.Home, false, true, "action.document_start",
                () => MoveToEdge(false, false, document: true));
            BindEdit("DocumentEnd", Key.End, false, true, "action.document_end",
                () => MoveToEdge(true, false, document: true));
            BindEdit("SelectToDocumentStart", Key.Home, true, true, "action.select_to_document_start",
                () => MoveToEdge(false, true, document: true));
            BindEdit("SelectToDocumentEnd", Key.End, true, true, "action.select_to_document_end",
                () => MoveToEdge(true, true, document: true));

            BindEdit("LineUp", Key.UpArrow, false, false, "action.line_up", () => MoveLine(-1, false));
            BindEdit("LineDown", Key.DownArrow, false, false, "action.line_down", () => MoveLine(1, false));
            BindEdit("SelectLineUp", Key.UpArrow, true, false, "action.select_line_up", () => MoveLine(-1, true));
            BindEdit("SelectLineDown", Key.DownArrow, true, false, "action.select_line_down", () => MoveLine(1, true));

            BindEdit("ParagraphUp", Key.UpArrow, false, true, "action.paragraph_up", () => MoveParagraph(false, false), multiline: true);
            BindEdit("ParagraphDown", Key.DownArrow, false, true, "action.paragraph_down", () => MoveParagraph(true, false), multiline: true);
            BindEdit("SelectParagraphUp", Key.UpArrow, true, true, "action.select_paragraph_up", () => MoveParagraph(false, true), multiline: true);
            BindEdit("SelectParagraphDown", Key.DownArrow, true, true, "action.select_paragraph_down", () => MoveParagraph(true, true), multiline: true);

            BindEdit("Copy", Key.C, false, true, "action.copy", () => Copy(), repeat: false);
            BindEdit("CopyInsert", Key.Insert, false, true, "action.copy", () => Copy(), repeat: false);
            BindEdit("Cut", Key.X, false, true, "action.cut", () => Copy(cut: true), write: true, repeat: false);
            BindEdit("CutDelete", Key.Delete, true, false, "action.cut", () => Copy(cut: true), write: true, repeat: false);
            BindEdit("Paste", Key.V, false, true, "action.paste", Paste, write: true, repeat: false);
            BindEdit("PasteInsert", Key.Insert, true, false, "action.paste", Paste, write: true, repeat: false);
            BindEdit("Undo", Key.Z, false, true, "action.undo_edit", () => RestoreEdit(false), write: true, repeat: false);
            BindEdit("Redo", Key.Y, false, true, "action.redo_edit", () => RestoreEdit(true), write: true, repeat: false);
            BindEdit("SelectAll", Key.A, false, true, "action.select_all", SelectAll, repeat: false);
        }

        /// <summary>A press binding (so held keys repeat) that only acts, and only claims the key, while editing.</summary>
        private void BindEdit(string id, Key key, bool shift, bool ctrl, string description, Action action,
            bool write = false, bool repeat = true, bool multiline = false)
        {
            Bind(new InputBinding
            {
                Id = id, Key = key, Shift = shift, Ctrl = ctrl, Description = description, Group = InputBindingGroups.Editing,
                When = _ => _active && (!write || !_readOnly) && (!multiline || _multiline),
                AllowRepeat = repeat,
                Action = e =>
                {
                    e.Prevent();
                    action();
                },
            });
        }
    }
}
