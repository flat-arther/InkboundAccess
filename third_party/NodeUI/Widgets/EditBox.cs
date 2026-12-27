#nullable disable warnings
using System;
using System.Collections.Generic;

namespace NodeUI.Widgets
{
    /// <summary>Characters an <see cref="EditBox"/> accepts.</summary>
    public enum EditMode
    {
        Normal,
        LettersOnly,
        NumbersOnly,
        AlphanumericOnly,
        /// <summary>Digits plus a leading '+' and '-', e.g. for signed or relative numbers.</summary>
        NumericSymbols,
        LettersAndSpaces, AlphanumericAndSpaces, AlphanumericAndSymbols,
        Integer, Decimal, Hexadecimal, Binary, Email, Url, Phone, Custom,
        Text = Normal, Letters = LettersOnly, Digits = NumbersOnly, Alphanumeric = AlphanumericOnly,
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
    public partial class EditBox : Widget, ICharInputHandler
    {
        private readonly TextDocument document = new();
        private string _value { get => document.Value; set => document.Value = value; }
        private string _buffer { get => document.Buffer; set => document.Buffer = value; }
        private string _original { get => document.Original; set => document.Original = value; }
        private string _composition = "";
        private int _cursor { get => document.Cursor; set => document.Cursor = value; }
        private int? _selStart { get => document.Anchor; set => document.Anchor = value; }
        private int? _lineHint, _preferredColumn;
        private const int SpeakLimit = 500;
        private enum ChangeKind { Separate, Typing, Backspace, Delete }
        private ChangeKind _lastChange;
        public int HistoryLimit { get => document.History.Limit; set => document.History.Limit = value; }
        public bool CanUndo => document.History.Undo.Count > 0;
        public bool CanRedo => document.History.Redo.Count > 0;
        private bool _active, _suspended, _readOnly, _alwaysEdit, _enterToCommit = true, _multiline = true;
        private EventSource<ValueChangeEvent> _textChange;

        public EditBox(string id = null) : base(id)
        {
            Role = "edit";
            BindSuggestions();
            BindKeys();
            OnInput.Subscribe(ClaimCharacterKey);
            OnFocus.Subscribe(e =>
            {
                if (e.When != EventWhen.Before) return;
                if (e.Direction == FocusDirection.Enter) OnFocusEnter();
                else OnFocusLeave(e.OpensHelp);
            });
            OnDestroying.Subscribe(_ =>
            {
                DismissSuggestions();
                StopValidation();
                search = "";
                ReleaseEditHandlers();
                document.Clear();
                _composition = "";
                Conceal();
            });
            OnUnmounted.Subscribe(e =>
            {
                DismissSuggestions();
                StopValidation();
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

        public bool PasswordMask { get => Sensitive; set => Sensitive = value; }

        /// <summary>Every buffer change also becomes the committed text, without commit events.</summary>
        public bool CommitOnBufferChanged { get; set; }

        /// <summary>AlwaysEdit boxes commit when focus leaves; others always cancel.</summary>
        public bool CommitOnFocusLeave { get; set; } = true;

        /// <summary>Sets the committed text (and the buffer). Newlines are normalized.</summary>
        public void SetText(string text, bool announce = false)
        {
            CheckAlive();
            DismissSuggestions();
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
            if (!Sensitive && Value.IsSet) return base.GetValue();
            var buffer = _active ? _buffer : _value;
            if (buffer == "") return Placeholder;
            string text;
            if (_active && SelectionRange() is (int a, int b))
                text = buffer.Substring(a, b - a);
            else
            {
                var layout = LayoutFor(buffer);
                var (start, end) = layout.Line(layout.LineAt(Math.Min(_cursor, buffer.Length), _lineHint));
                text = buffer.Substring(start, end - start);
            }
            return Sensitive ? Mask(text) : text == buffer ? FormatText(text) : text;
        }

        /// <summary>The interaction hint for the current edit state, before any caller description.</summary>
        public override string GetDescription()
        {
            var description = base.GetDescription();
            if (_readOnly) return description;
            var hint = _alwaysEdit ? Host.T("edit.hint_type") : !_active ? Host.T("edit.hint_press_enter") : "";
            if (hint == "") return description;
            if (description == "") return hint;
            return hint + " " + description;
        }

        internal string Mask(string text) =>
            PasswordMask && !string.IsNullOrEmpty(text) ? new string(MaskCharacter, AnnouncePasswordLength ? Measure(text) : 1) : text ?? "";

        private void Say(string text) => Deliver(text);

        private void SayLines(string first, string second)
        {
            Deliver(first);
            Deliver(second);
        }

        // Edit lifecycle.

        /// <summary>
        /// Enters edit mode. Unless silent, speaks "Editing {label}: {selection or current line}"; focus entry and
        /// AlwaysEdit pass silent so the focus announcement isn't doubled.
        /// </summary>
        public void BeginEdit(bool silent = false)
        {
            if (!silent && (!NotifyEdit("BeginEdit", true, EditingStarting) || !Route("BeginEdit", true))) return;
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
            Route("BeginEdit", false);
            NotifyEdit("BeginEdit", false, EditingStarted);

            var label = GetLabel();
            if (_selStart != null)
            {
                if ((!Sensitive || AnnouncePasswordLength) && _buffer.Length > SpeakLimit)
                {
                    Say(Host.T("edit.activate_selected_count", ("label", label), ("count", _buffer.Length)));
                    return;
                }
                var spoken = Mask(_buffer);
                Say(Host.T("edit.activate_selected", ("label", label), ("text", spoken == "" ? Host.T("edit.blank") : spoken)));
            }
            else
            {
                Say(Host.T("edit.activate", ("label", label), ("text", LineText(CurrentLine))));
            }
        }

        public bool Commit()
        {
            if (!NotifyEdit("Commit", true, Committing)) return false;
            return ValidateText(Whitespace == TextWhitespace.TrimOnCommit ? Buffer.Trim() : Buffer, true);
        }

        private bool CommitValidated(string text)
        {
            var snapshot = Buffer;
            var old = _value;
            var e = Emit(OnValueChange, new ValueChangeEvent { When = EventWhen.Before, OldValue = old, Value = text });
            if (e.Prevented || Destroyed || Buffer != snapshot) return false;
            if (!_alwaysEdit) _active = false;
            _selStart = null;
            ResetMovement();
            if (_alwaysEdit) EndGrouping();
            else ClearHistory();
            if (HasFocus) Manager?.UpdateImeTarget();
            if (_buffer != text) { _buffer = text; _cursor = text.Length; FireTextChanged(); }
            _value = text;
            RememberInput(text);
            NotifyEdit("Commit", false, Committed);
            Complete(OnValueChange, new ValueChangeEvent { When = EventWhen.After, OldValue = old, Value = text });
            // AlwaysEdit boxes commit on every Enter as part of normal use; listeners confirm if they need to.
            if (!_alwaysEdit) Deliver(Host.T("edit.committed", ("text", Mask(text))));
            return true;
        }

        public void Cancel()
        {
            if (!NotifyEdit("CancelEdit", true, Cancelling) || !Route("CancelEdit", true)) return;
            DismissSuggestions();
            StopValidation();
            bool changed = _buffer != _original;
            _active = false;
            _selStart = null;
            _buffer = _original;
            _cursor = _buffer.Length;
            ResetMovement();
            ClearHistory();
            if (HasFocus) Manager?.UpdateImeTarget();
            Route("CancelEdit", false);
            NotifyEdit("CancelEdit", false, Cancelled);
            Deliver(Host.T("edit.cancelled"));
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
            DismissSuggestions();
            Conceal();
            if (opensHelp && _active) { _suspended = true; return; }
            EndGrouping();
            if (_active && !_alwaysEdit) { if (ValidateOnFocusLeave) Commit(); else Cancel(); }
            else if (_alwaysEdit && !_readOnly && CommitOnFocusLeave) Commit();
            else if (ValidateOnFocusLeave) Validate();
        }

        private void FireTextChanged()
        {
            StopValidation();
            if (LastValidation.Valid == false) { LastValidation = new(); ValidationError = ""; }
            if (!_readOnly) Manager?.TypeToFind.ClearForAction();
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
            if (_readOnly || !IsEnabled() || text == "\r" || text == "\n" || text == "\r\n") return true;
            ReplaceSelection(text, ChangeKind.Typing,
                EchoInput);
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
            if (ch == "" || ch == "\n") return Host.T("edit.blank");
            if (ch == " ") return Host.T("key.Space");
            if (ch == "\t") return Host.T("key.Tab");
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

        public bool ReplaceRange(int start, int end, string text)
        {
            if (_readOnly || !IsEnabled() || start < 0 || end < start || end > Buffer.Length ||
                Layout.Floor(start) != start || Layout.Floor(end) != end) return false;
            if (!string.IsNullOrEmpty(text) && !PrepareInsertion(ref text, start, end, false)) return false;
            text ??= "";
            return ApplyEdit(Buffer.Substring(0,start) + text + Buffer.Substring(end), start + text.Length,
                ChangeKind.Separate, text, _ => {}, start, end, "Replace");
        }

        private bool ReplaceSelection(string text, ChangeKind kind, Action<string> announce, bool paste = false)
        {
            if (_readOnly || !IsEnabled()) return false;
            var (start, end) = SelectionRange() ?? (_cursor, _cursor);
            if (Overwrite && kind == ChangeKind.Typing && start == end && end < Buffer.Length && Buffer[end] != '\n')
                end = Layout.Next(end);
            if (!PrepareInsertion(ref text, start, end, paste)) return false;
            var proposed = _buffer.Substring(0, start) + text + _buffer.Substring(end);
            return ApplyEdit(proposed, start + text.Length, kind, text, announce, start, end, paste ? "Paste" : kind.ToString());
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
                _buffer.Substring(start, end - start), deleted => { if (Feedback.SpeakDeletion) Say(Mask(SpeakableChar(deleted))); }, start, end, kind.ToString());
        }

        private bool ApplyEdit(string text, int cursor, ChangeKind kind, string affected, Action<string> announce,
            int start, int end, string origin)
        {
            var edit = new TextEditEvent { Previous = Buffer, Proposed = text, Range = new TextSelection(start,end),
                Inserted = text.Substring(start, cursor-start), Origin = origin };
            TextChanging?.Invoke(this, edit);
            if (edit.Cancel || Destroyed || Buffer != edit.Previous || edit.Proposed == null) return false;
            if (edit.Proposed != text)
            {
                text = Normalize(edit.Proposed);
                cursor = Math.Max(0, Math.Min(text.Length, text.Length - (edit.Previous.Length - end)));
                edit.Proposed = text;
                affected = text.Substring(Math.Min(start,cursor),Math.Max(0,cursor-start));
                edit.Inserted = affected;
                if (!Multiline && text.Contains("\n")) return Reject("edit.invalid");
                for (int i = 0; i < text.Length; i += char.IsSurrogatePair(text,i) ? 2 : 1)
                    if (!Allows(text,i)) return Reject("edit.invalid");
            }
            if (!AcceptEdit(text) || Destroyed || Buffer != edit.Previous) return false;
            bool changed = _buffer != text;
            if (changed)
            {
                if (kind == ChangeKind.Separate || _lastChange != kind || SelectionRange() != null)
                    document.Push(false);
                document.History.Redo.Clear();
                _buffer = text;
            }
            _lastChange = changed ? kind : ChangeKind.Separate;
            _selStart = null;
            ResetMovement();
            int floor = Layout.Floor(cursor);
            _cursor = floor == cursor ? cursor : Layout.Next(floor);
            announce(affected);
            if (changed)
            {
                FireTextChanged();
                CheckRemaining(edit.Previous);
                TextChanged?.Invoke(this, edit);
                if (ValidateWhileTyping) Validate();
                RefreshSuggestions();
            }
            return true;
        }

        private void RestoreEdit(bool redo)
        {
            var source = redo ? document.History.Redo : document.History.Undo;
            if (source.Count == 0) return;
            string name = redo ? "Redo" : "Undo";
            if (!NotifyEdit(name, true, redo ? Redoing : Undoing)) return;
            var edit = new TextEditEvent { Previous = Buffer, Proposed = source[source.Count-1].Text,
                Inserted = source[source.Count-1].Text, Range = new TextSelection(0,Buffer.Length), Origin = name };
            TextChanging?.Invoke(this, edit);
            if (edit.Cancel || Destroyed || Buffer != edit.Previous || source.Count == 0 || edit.Proposed != source[source.Count-1].Text) return;
            document.Push(!redo);
            (_buffer, _cursor, _selStart) = source[source.Count - 1];
            source.RemoveAt(source.Count - 1);
            EndGrouping();
            ResetMovement();
            Say(Host.T(redo ? "edit.redone" : "edit.undone"));
            FireTextChanged();
            TextChanged?.Invoke(this, edit);
            if (ValidateWhileTyping) Validate();
            RefreshSuggestions();
            NotifyEdit(name, false, redo ? Redone : Undone);
        }

        private void EndGrouping() => _lastChange = ChangeKind.Separate;

        private void ClearHistory()
        {
            EndGrouping();
            document.History.Undo.Clear();
            document.History.Redo.Clear();
        }

        public void SelectAll()
        {
            EndGrouping();
            ResetMovement();
            if (_buffer.Length == 0)
            {
                Say(Host.T("edit.blank"));
                return;
            }
            if (SetSelection(0, Buffer.Length)) Say(FormatSelected(_buffer));
        }

        // Selection announcements; long spans collapse to a character count.

        private string FormatSpan(string key, string text) => (!Sensitive || AnnouncePasswordLength) && (text.Length > SpeakLimit
            || (text.Length > 1 && string.IsNullOrWhiteSpace(text)))
            ? Host.T(key + "_count", ("count", text.Length))
            : Host.T(key, ("text", Mask(SpeakableChar(text))));

        private string FormatSelected(string text) => FormatSpan("edit.selected", text);
        private string FormatUnselected(string text) => FormatSpan("edit.unselected", text);

        private EditTextLayout Layout => LayoutFor(_buffer);

        private EditTextLayout LayoutFor(string text)
        {
            int width = _readOnly ? Host.ReviewLength() : 0;
            var layout = document.Layout(text, width, ResetMovement);
            layout.WordBoundary = WordBoundary;
            return layout;
        }

        private void ResetMovement() => (_lineHint, _preferredColumn) = (null, null);

        private int CurrentLine => Layout.LineAt(_cursor, _lineHint);

        private string LineText(int line)
        {
            var (start, end) = Layout.Line(line);
            var text = _buffer.Substring(start, end - start);
            if (Feedback.SpeakIndentation && !Sensitive && text.Length > text.TrimStart().Length)
                return Host.T("edit.indent", ("count", text.Length - text.TrimStart().Length), ("text", text.TrimStart()));
            return string.IsNullOrWhiteSpace(text) ? Host.T("edit.blank") : Mask(text);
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

        public TextSelection Selection => new(_selStart ?? _cursor, _cursor);
        public bool SetCaret(int position) => SetSelection(position, position);
        public bool SetSelection(int anchor, int caret)
        {
            if (anchor < 0 || caret < 0 || anchor > Buffer.Length || caret > Buffer.Length) return false;
            var next = new TextSelection(Layout.Floor(anchor), Layout.Floor(caret));
            bool move = next.Caret != Cursor;
            bool select = (Selection.Length > 0 || next.Length > 0) && (move || next.Anchor != Selection.Anchor);
            if (move && !NotifyEdit("Caret", true, CaretMoving, next) ||
                select && !NotifyEdit("Selection", true, SelectionChanging, next)) return false;
            EndGrouping();
            _cursor = next.Caret;
            _selStart = next.Length == 0 ? null : next.Anchor;
            if (move) NotifyEdit("Caret", false, CaretMoved, next);
            if (select) NotifyEdit("Selection", false, SelectionChanged, next);
            return true;
        }

        private void MoveTo(int target, bool shift, Func<string> landing)
        {
            EndGrouping();
            int oldCursor = _cursor;
            var oldAnchor = _selStart;
            int anchor = oldAnchor ?? oldCursor;
            if (!SetSelection(shift ? anchor : target, target)) return;
            if (!Feedback.SpeakNavigation) return;
            if (shift) SpeakSelectionChange(anchor, oldCursor);
            else SpeakWithDeselect(landing(), oldAnchor, oldCursor);
        }

        private void MoveCursor(int direction, bool shift, bool word)
        {
            ResetMovement();
            int target;
            if (direction < 0 && Cursor == 0 || direction > 0 && Cursor == Buffer.Length) Feedback.BoundaryCue?.Invoke();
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
            string name = cut ? "Cut" : "Copy";
            if (!NotifyEdit(name, true, cut ? Cutting : Copying)) return;
            if (cut && !ApplyEdit(_buffer.Remove(start, end - start), start, ChangeKind.Separate, text,
                    affected => Say(FormatSpan("edit.cut", affected)), start, end, name)) return;
            Host.WriteClipboard(text.Replace("\n", "\r\n"));
            if (!cut) Say(FormatSpan("edit.copied", text));
            NotifyEdit(name, false, cut ? Cut : Copied);
        }

        public bool AllowPaste { get; set; } = true;
        private void Paste()
        {
            if (!AllowPaste || !NotifyEdit("Paste", true, Pasting)) return;
            if (ReplaceSelection(Host.ReadClipboard(), ChangeKind.Separate,
                accepted => { if (Feedback.SpeakPaste) Say(FormatSpan("edit.pasted", accepted)); }, paste: true))
                NotifyEdit("Paste", false, Pasted);
        }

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

            Bind(new InputBinding { Id = "Indent", Key = Key.Tab, Description = "action.indent",
                Group = InputBindingGroups.Editing, Available = () => TabText != null && Multiline && !ReadOnly,
                When = _ => _active && TabText != null && Multiline && !ReadOnly,
                Action = e => { e.Prevent(); InsertText(TabText); } });
            BindEdit("Newline", Key.Enter, true, false, "action.newline", InsertNewline, write: true, repeat: false, multiline: true);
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
