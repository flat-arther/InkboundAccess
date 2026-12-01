using System;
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
    /// keyboard layout, dead keys and IME apply; keys that type characters are claimed while editing.
    ///
    /// Set <see cref="AlwaysEdit"/> to edit on focus and never leave edit mode; pair it with
    /// <see cref="ReadOnly"/> for navigable text viewers. Cursor positions are UTF-16 offsets ("before this
    /// index") that never split a surrogate pair.
    /// </summary>
    public class EditBox : Widget, ICharInputHandler
    {
        private string _value = "", _buffer = "", _original = "";
        private int _cursor;
        private int? _selStart;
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

        public bool ReadOnly
        {
            get => _readOnly;
            set
            {
                _readOnly = value;
                Role = value ? "edit_readonly" : "edit";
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
            text = (text ?? "").Replace("\r\n", "\n");
            _buffer = text;
            // Read-only viewers anchor at the top so refreshed content doesn't drop the cursor on the last line.
            _cursor = _readOnly ? 0 : text.Length;
            _selStart = null;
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
            if (_selStart is int start)
            {
                int a = Math.Min(start, _cursor), b = Math.Max(start, _cursor);
                text = buffer.Substring(a, b - a);
            }
            else
            {
                text = EditText.GetCurrentLine(buffer, Math.Min(_cursor, buffer.Length));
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
            if (silent) return;

            var label = GetLabel();
            if (_selStart != null)
            {
                if (_buffer.Length > EditText.SpeakLimit)
                {
                    Say(Loc.T("edit.activate_selected_count", new { label, count = _buffer.Length }));
                    return;
                }
                var spoken = Mask(_buffer);
                Say(Loc.T("edit.activate_selected", new { label, text = spoken == "" ? Loc.T("edit.blank") : spoken }));
            }
            else
            {
                var spoken = Mask(EditText.GetCurrentLine(_buffer, _cursor));
                Say(Loc.T("edit.activate", new { label, text = spoken == "" ? Loc.T("edit.blank") : spoken }));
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
                _selStart = 0;
                _cursor = _buffer.Length;
            }
        }

        // Leaving mid-edit would strand the buffer, so it is cancelled; AlwaysEdit boxes keep their text live.
        private void OnFocusLeave(bool opensHelp)
        {
            if (opensHelp && _active) { _suspended = true; return; }
            if (_active && !_alwaysEdit) Cancel();
            else if (_alwaysEdit && !_readOnly && CommitOnFocusLeave) Commit();
        }

        private void FireTextChanged()
        {
            if (CommitOnBufferChanged) _value = _buffer;
            Emit(OnTextChange, new ValueChangeEvent { When = EventWhen.After, Value = _buffer });
        }

        // Character input.

        public bool OnCharInput(string text)
        {
            if (!_active) return false;
            if (_readOnly || !IsEnabled()) return true;
            if (string.IsNullOrEmpty(text) || !CharAllowed(Mode, text)) return true;
            if (!InsertText(text)) return true;
            Say(PasswordMask ? "*" : SpeakableChar(text));
            FireTextChanged();
            return true;
        }

        private static bool CharAllowed(EditMode mode, string text)
        {
            char c = text[0];
            switch (mode)
            {
                case EditMode.NumbersOnly: return c >= '0' && c <= '9';
                case EditMode.LettersOnly: return char.IsLetter(text, 0);
                case EditMode.AlphanumericOnly: return char.IsLetterOrDigit(text, 0);
                case EditMode.NumericSymbols: return (c >= '0' && c <= '9') || c == '+' || c == '-' || c == ' ';
                default: return true;
            }
        }

        internal static string SpeakableChar(string ch)
        {
            if (ch == "" || ch == "\n") return Loc.T("edit.blank");
            if (ch == " ") return Loc.T("key.Space");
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

        /// <summary>Inserts at the cursor, replacing any selection, within MaxCharacters and the Validator.</summary>
        public bool InsertText(string text)
        {
            text = (text ?? "").Replace("\r\n", "\n").Replace("\r", "\n");
            if (!_multiline) text = text.Replace("\n", "");
            // A rejected newline must not delete the current selection.
            if (text.Length == 0) return false;
            // Snapshot so a rejection rolls back the selection delete too.
            var origBuffer = _buffer;
            var origCursor = _cursor;
            var origSel = _selStart;
            if (_selStart != null) DeleteSelection();
            if (MaxCharacters is int max && _buffer.Length + text.Length > max)
            {
                int room = max - _buffer.Length;
                if (room <= 0)
                {
                    (_buffer, _cursor, _selStart) = (origBuffer, origCursor, origSel);
                    return false;
                }
                if (room < text.Length && char.IsHighSurrogate(text[room - 1])) room--;
                if (room <= 0)
                {
                    (_buffer, _cursor, _selStart) = (origBuffer, origCursor, origSel);
                    return false;
                }
                text = text.Substring(0, room);
            }
            var proposed = _buffer.Substring(0, _cursor) + text + _buffer.Substring(_cursor);
            if (Validator != null && !Validator(proposed))
            {
                (_buffer, _cursor, _selStart) = (origBuffer, origCursor, origSel);
                return false;
            }
            _buffer = proposed;
            _cursor += text.Length;
            return true;
        }

        private (int Start, int End)? SelectionRange()
        {
            if (!(_selStart is int start)) return null;
            return (Math.Min(start, _cursor), Math.Max(start, _cursor));
        }

        public string GetSelectedText()
        {
            var range = SelectionRange();
            return range is (int a, int b) ? _buffer.Substring(a, b - a) : "";
        }

        private string DeleteSelection()
        {
            if (!(SelectionRange() is (int a, int b))) return "";
            var deleted = _buffer.Substring(a, b - a);
            _buffer = _buffer.Remove(a, b - a);
            _cursor = a;
            _selStart = null;
            return deleted;
        }

        private string DeleteRange(int start, int end)
        {
            if (end <= start) return "";
            var deleted = _buffer.Substring(start, end - start);
            _buffer = _buffer.Remove(start, end - start);
            _cursor = start;
            return deleted;
        }

        private void DeleteAndSpeak(Func<string> delete)
        {
            var deleted = _selStart != null ? DeleteSelection() : delete();
            if (deleted == "") return;
            Say(Mask(deleted.Length == 1 ? SpeakableChar(deleted) : deleted));
            FireTextChanged();
        }

        public void SelectAll()
        {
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

        private string FormatSpan(string key, string text) => text.Length > EditText.SpeakLimit
            ? Loc.T(key + "_count", new { count = text.Length })
            : Loc.T(key, new { text = Mask(text) });

        private string FormatSelected(string text) => FormatSpan("edit.selected", text);
        private string FormatUnselected(string text) => FormatSpan("edit.unselected", text);

        private string LineText(int pos)
        {
            var line = Mask(EditText.GetCurrentLine(_buffer, pos));
            return line.Length > 0 ? line : Loc.T("edit.blank");
        }

        private string CharText(int pos) => Mask(SpeakableChar(EditText.CharAt(_buffer, pos)));

        private string WordText(int pos)
        {
            var word = EditText.GetWordAt(_buffer, pos);
            return word == "" ? Loc.T("edit.blank") : Mask(word);
        }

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

        private void SpeakSelectionChange(int? oldSelStart, int oldCursor)
        {
            var newRange = SelectionRange();
            if (oldSelStart != null && newRange == null)
            {
                SpeakWithDeselect(CharText(_cursor), oldSelStart, oldCursor);
                return;
            }
            if (newRange == null)
            {
                Say(CharText(_cursor));
                return;
            }
            if (oldSelStart == null)
            {
                var (a, b) = newRange.Value;
                if (b > a) Say(FormatSelected(_buffer.Substring(a, b - a)));
                return;
            }
            if (oldCursor == _cursor) return;
            int anchor = _selStart.Value;
            int lo = Math.Min(oldCursor, _cursor), hi = Math.Max(oldCursor, _cursor);
            var span = _buffer.Substring(lo, hi - lo);
            if (span == "") return;
            Say(Math.Abs(_cursor - anchor) > Math.Abs(oldCursor - anchor) ? FormatSelected(span) : FormatUnselected(span));
        }

        private void MoveCursor(int direction, bool shift, bool word)
        {
            int pos = _cursor;
            var oldSelStart = _selStart;

            // An unshifted move collapses the selection to the edge in the move's direction.
            if (_selStart != null && !shift)
            {
                var (a, b) = SelectionRange().Value;
                _cursor = direction < 0 ? a : b;
                _selStart = null;
                SpeakWithDeselect(word ? WordText(_cursor) : CharText(_cursor), oldSelStart, pos);
                return;
            }

            if (shift && _selStart == null) _selStart = pos;
            int target = word
                ? direction < 0 ? EditText.FindWordLeft(_buffer, pos) : EditText.FindWordRight(_buffer, pos)
                : direction < 0 ? EditText.PrevCharPos(_buffer, pos) : EditText.NextCharPos(_buffer, pos);
            _cursor = Math.Max(0, Math.Min(_buffer.Length, target));
            if (!shift) _selStart = null;

            if (shift) SpeakSelectionChange(oldSelStart, pos);
            else Say(word ? WordText(_cursor) : CharText(_cursor));
        }

        private void MoveToEdge(int target, bool shift)
        {
            int pos = _cursor;
            var oldSelStart = _selStart;
            if (shift && _selStart == null) _selStart = pos;
            _cursor = target;
            if (!shift) _selStart = null;
            SpeakSelectionChange(oldSelStart, pos);
        }

        private void MoveLine(int direction, bool shift)
        {
            int pos = _cursor;
            var oldSelStart = _selStart;
            int? target = direction < 0 ? EditText.PrevLinePos(_buffer, pos) : EditText.NextLinePos(_buffer, pos);
            if (shift)
            {
                if (target == null) return;
                if (_selStart == null) _selStart = pos;
                _cursor = target.Value;
                SpeakSelectionChange(oldSelStart, pos);
                return;
            }
            if (target != null) _cursor = target.Value;
            _selStart = null;
            SpeakWithDeselect(LineText(_cursor), oldSelStart, pos);
        }

        private void Copy()
        {
            var text = GetSelectedText();
            if (text == "") text = EditText.CharAt(_buffer, _cursor);
            if (text == "") return;
            GUIUtility.systemCopyBuffer = text;
            Say(FormatSpan("edit.copied", text));
        }

        private void Paste()
        {
            var text = GUIUtility.systemCopyBuffer;
            if (string.IsNullOrEmpty(text) || !InsertText(text)) return;
            Say(FormatSpan("edit.pasted", text));
            FireTextChanged();
        }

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
                () => DeleteAndSpeak(() => DeleteRange(EditText.PrevCharPos(_buffer, _cursor), _cursor)), write: true);
            BindEdit("DeleteWordBack", Key.Backspace, false, true, "action.delete_word_back",
                () => DeleteAndSpeak(() => DeleteRange(EditText.FindDeleteLeft(_buffer, _cursor), _cursor)), write: true);
            BindEdit("DeleteForward", Key.Delete, false, false, "action.delete_forward",
                () => DeleteAndSpeak(() =>
                {
                    int pos = _cursor;
                    var deleted = DeleteRange(pos, EditText.NextCharPos(_buffer, pos));
                    _cursor = pos;
                    return deleted;
                }), write: true);
            BindEdit("DeleteWordForward", Key.Delete, false, true, "action.delete_word_forward",
                () => DeleteAndSpeak(() =>
                {
                    int pos = _cursor;
                    var deleted = DeleteRange(pos, EditText.FindWordRight(_buffer, pos));
                    _cursor = pos;
                    return deleted;
                }), write: true);

            BindEdit("CursorLeft", Key.LeftArrow, false, false, "action.cursor_left", () => MoveCursor(-1, false, false));
            BindEdit("SelectLeft", Key.LeftArrow, true, false, "action.select_left", () => MoveCursor(-1, true, false));
            BindEdit("WordLeft", Key.LeftArrow, false, true, "action.word_left", () => MoveCursor(-1, false, true));
            BindEdit("SelectWordLeft", Key.LeftArrow, true, true, "action.select_word_left", () => MoveCursor(-1, true, true));
            BindEdit("CursorRight", Key.RightArrow, false, false, "action.cursor_right", () => MoveCursor(1, false, false));
            BindEdit("SelectRight", Key.RightArrow, true, false, "action.select_right", () => MoveCursor(1, true, false));
            BindEdit("WordRight", Key.RightArrow, false, true, "action.word_right", () => MoveCursor(1, false, true));
            BindEdit("SelectWordRight", Key.RightArrow, true, true, "action.select_word_right", () => MoveCursor(1, true, true));

            BindEdit("LineStart", Key.Home, false, false, "action.line_start",
                () => MoveToEdge(EditText.LineStart(_buffer, _cursor), false));
            BindEdit("SelectToLineStart", Key.Home, true, false, "action.select_to_line_start",
                () => MoveToEdge(EditText.LineStart(_buffer, _cursor), true));
            BindEdit("LineEnd", Key.End, false, false, "action.line_end",
                () => MoveToEdge(EditText.LineEnd(_buffer, _cursor), false));
            BindEdit("SelectToLineEnd", Key.End, true, false, "action.select_to_line_end",
                () => MoveToEdge(EditText.LineEnd(_buffer, _cursor), true));
            BindEdit("DocumentStart", Key.Home, false, true, "action.document_start", () =>
            {
                int prevCursor = _cursor;
                var prevSel = _selStart;
                _cursor = 0;
                _selStart = null;
                SpeakWithDeselect(LineText(0), prevSel, prevCursor);
            });
            BindEdit("DocumentEnd", Key.End, false, true, "action.document_end", () =>
            {
                int prevCursor = _cursor;
                var prevSel = _selStart;
                _cursor = _buffer.Length;
                _selStart = null;
                SpeakWithDeselect(LineText(_cursor), prevSel, prevCursor);
            });
            BindEdit("SelectToDocumentStart", Key.Home, true, true, "action.select_to_document_start",
                () => MoveToEdge(0, true));
            BindEdit("SelectToDocumentEnd", Key.End, true, true, "action.select_to_document_end",
                () => MoveToEdge(_buffer.Length, true));

            BindEdit("LineUp", Key.UpArrow, false, false, "action.line_up", () => MoveLine(-1, false));
            BindEdit("LineDown", Key.DownArrow, false, false, "action.line_down", () => MoveLine(1, false));
            BindEdit("SelectLineUp", Key.UpArrow, true, false, "action.select_line_up", () => MoveLine(-1, true));
            BindEdit("SelectLineDown", Key.DownArrow, true, false, "action.select_line_down", () => MoveLine(1, true));

            BindEdit("Copy", Key.C, false, true, "action.copy", Copy);
            BindEdit("Paste", Key.V, false, true, "action.paste", Paste, write: true);
            BindEdit("SelectAll", Key.A, false, true, "action.select_all", SelectAll);
        }

        /// <summary>A press binding (so held keys repeat) that only acts, and only claims the key, while editing.</summary>
        private void BindEdit(string id, Key key, bool shift, bool ctrl, string description, Action action,
            bool write = false)
        {
            Bind(new InputBinding
            {
                Id = id, Key = key, Shift = shift, Ctrl = ctrl, Description = description, Group = InputBindingGroups.Editing,
                When = _ => _active && (!write || !_readOnly),
                Action = e =>
                {
                    e.Prevent();
                    action();
                },
            });
        }
    }

    /// <summary>
    /// Stateless text navigation for <see cref="EditBox"/>. Positions are UTF-16 offsets meaning "before this
    /// index"; character steps never split a surrogate pair.
    /// </summary>
    public static class EditText
    {
        /// <summary>Above this length, selection speech collapses to a count so the screen reader doesn't lag.</summary>
        public const int SpeakLimit = 500;

        private static bool IsWordBoundary(char c) => c == ' ' || c == '\n' || c == '\t';

        public static int NextCharPos(string buf, int pos)
        {
            if (pos >= buf.Length) return buf.Length;
            if (char.IsHighSurrogate(buf[pos]) && pos + 1 < buf.Length && char.IsLowSurrogate(buf[pos + 1])) return pos + 2;
            return pos + 1;
        }

        public static int PrevCharPos(string buf, int pos)
        {
            if (pos <= 0) return 0;
            if (pos >= 2 && char.IsLowSurrogate(buf[pos - 1]) && char.IsHighSurrogate(buf[pos - 2])) return pos - 2;
            return pos - 1;
        }

        public static string CharAt(string buf, int pos) =>
            pos >= buf.Length ? "" : buf.Substring(pos, NextCharPos(buf, pos) - pos);

        /// <summary>Snaps to the start of the character containing <paramref name="pos"/>.</summary>
        public static int SnapToCharStart(string buf, int pos)
        {
            if (pos <= 0) return 0;
            if (pos >= buf.Length) return buf.Length;
            return char.IsLowSurrogate(buf[pos]) && char.IsHighSurrogate(buf[pos - 1]) ? pos - 1 : pos;
        }

        public static int FindWordLeft(string buf, int pos)
        {
            if (pos <= 0) return 0;
            int i = pos;
            while (i > 0 && buf[i - 1] == ' ') i--;
            if (i > 0 && buf[i - 1] == '\n') return i;
            while (i > 0 && !IsWordBoundary(buf[i - 1])) i--;
            return i;
        }

        /// <summary>Ctrl+Backspace start: the word and the spaces before it, or one newline.</summary>
        public static int FindDeleteLeft(string buf, int pos)
        {
            if (pos <= 0) return 0;
            int i = pos;
            bool skippedSpace = false;
            while (i > 0 && buf[i - 1] == ' ')
            {
                i--;
                skippedSpace = true;
            }
            if (i > 0 && buf[i - 1] == '\n') return i - 1;
            while (i > 0 && !IsWordBoundary(buf[i - 1])) i--;
            if (!skippedSpace)
                while (i > 0 && buf[i - 1] == ' ') i--;
            return i;
        }

        public static int FindWordRight(string buf, int pos)
        {
            if (pos >= buf.Length) return buf.Length;
            if (buf[pos] == '\n') return pos + 1;
            int i = pos;
            while (i < buf.Length && !IsWordBoundary(buf[i])) i++;
            while (i < buf.Length && buf[i] == ' ') i++;
            return i;
        }

        public static string GetWordAt(string buf, int pos)
        {
            if (pos >= buf.Length) return "";
            int i = pos;
            while (i < buf.Length && IsWordBoundary(buf[i])) i++;
            int start = i;
            while (i < buf.Length && !IsWordBoundary(buf[i])) i++;
            return buf.Substring(start, i - start);
        }

        public static int LineStart(string buf, int pos)
        {
            int i = Math.Min(pos, buf.Length);
            while (i > 0 && buf[i - 1] != '\n') i--;
            return i;
        }

        public static int LineEnd(string buf, int pos)
        {
            int i = Math.Max(0, pos);
            while (i < buf.Length && buf[i] != '\n') i++;
            return i;
        }

        public static string GetCurrentLine(string buf, int pos)
        {
            int start = LineStart(buf, pos), end = LineEnd(buf, pos);
            return buf.Substring(start, end - start);
        }

        /// <summary>Same column on the previous line, or null on the first line.</summary>
        public static int? PrevLinePos(string buf, int pos)
        {
            int start = LineStart(buf, pos);
            if (start <= 0) return null;
            int column = pos - start;
            int prevEnd = start - 1;
            int prevStart = LineStart(buf, prevEnd);
            return SnapToCharStart(buf, prevStart + Math.Min(column, prevEnd - prevStart));
        }

        /// <summary>Same column on the next line, or null on the last line.</summary>
        public static int? NextLinePos(string buf, int pos)
        {
            int end = LineEnd(buf, pos);
            if (end >= buf.Length) return null;
            int nextStart = end + 1;
            int nextEnd = LineEnd(buf, nextStart);
            int column = pos - LineStart(buf, pos);
            return SnapToCharStart(buf, nextStart + Math.Min(column, nextEnd - nextStart));
        }
    }
}
