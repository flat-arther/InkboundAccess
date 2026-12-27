#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI.Widgets
{
    public sealed class DropdownOption
    {
        public string Id;
        public Dynamic<string> Label;
        public object Value;
        public Dynamic<bool> Enabled;
        public Dynamic<bool> Hidden;
        public Dynamic<string> Description;
    }

    public sealed class OptionFocusEvent : WidgetEvent
    {
        public EventWhen When;
        public FocusDirection Direction;
        public string OptionId;
        public object Value;
    }

    /// <summary>
    /// A collapsed choice: Enter or Space opens a trapped list of options, Enter picks one, Escape closes.
    /// The value is the selected option's Value.
    /// </summary>
    public class Dropdown : Container
    {
        private readonly List<DropdownOption> _options = new List<DropdownOption>();
        private EventSource<ActionEvent> _opened, _closed;
        private EventSource<OptionFocusEvent> _optionFocus;
        private int _openRevision;

        public Dropdown(string id = null, IEnumerable<DropdownOption> options = null) : base(id, navigation: false)
        {
            Role = "dropdown";
            // The options list already announces the dropdown label when entered directly.
            Speech.IgnoreWhenNotFocused = true;
            List = AddChild(new ListWidget(Id + ":options")
            {
                Label = new Dynamic<string>(() => GetLabel()),
                TrapInput = true,
            });
            List.Speech.Position = false;
            foreach (var key in new[] { Key.Enter, Key.Space })
                Bind(new InputBinding
                {
                    Id = "Open:" + key, Key = key, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.open",
                    Available = () => !IsOpen && _options.Count > 0,
                    Action = e => { e.Prevent(); Open(); },
                });
            List.Bind(new InputBinding
            {
                Id = "Cancel", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
                Action = e => { e.Prevent(); Close(); },
            });
            Listen(OnFocus, e =>
            {
                if (e.When == EventWhen.Before && e.Direction == FocusDirection.Leave && !e.OpensHelp) Close(restoreFocus: false, silent: true);
            });
            if (options != null) SetOptions(options);
        }

        public ListWidget List { get; }
        public bool IsOpen { get; private set; }
        public string SelectedId { get; private set; }
        public object RawValue { get; private set; }
        public Action<object> ValueSetter { get; set; }
        /// <summary>
        /// False keeps the list open after a pick so an asynchronous commit can close it once the
        /// authoritative result is known; the owner then calls <see cref="Close"/>.
        /// </summary>
        public bool CloseOnSelect { get; set; } = true;
        public IReadOnlyList<DropdownOption> Options => _options;

        public EventSource<ActionEvent> OnOpened => Source(ref _opened, "Opened");
        public EventSource<ActionEvent> OnClosed => Source(ref _closed, "Closed");
        public EventSource<OptionFocusEvent> OnOptionFocus => Source(ref _optionFocus, "OptionFocus");

        public override bool IsChildVisible(Widget child) => IsOpen;
        public override Widget GetDefaultChild() => IsOpen ? List : null;
        public override Widget GetEntryChild(int direction) => GetDefaultChild();

        public override bool? ExpandedState => IsOpen;

        public override string GetValue()
        {
            if (Value.IsSet) return base.GetValue();
            return _options.FirstOrDefault(o => o.Id == SelectedId)?.Label.Get() ?? "";
        }

        private string RowId(string optionId) => Id + ":option:" + optionId;

        public void SetOptions(IEnumerable<DropdownOption> options)
        {
            var rows = new List<Widget>();
            var normalized = new List<DropdownOption>();
            var ids = new HashSet<string>();
            int index = 0;
            foreach (var option in options)
            {
                index++;
                var id = option.Id ?? index.ToString();
                if (!ids.Add(id)) throw new ArgumentException("Dropdown options need unique IDs");
                var choice = new DropdownOption
                {
                    Id = id, Label = option.Label, Value = option.Value ?? id,
                    Enabled = option.Enabled, Hidden = option.Hidden, Description = option.Description,
                };
                normalized.Add(choice);
                var row = new MenuItem(RowId(id))
                {
                    Label = option.Label,
                    FocusKey = EffectiveFocusKey + ":option:" + id,
                    Enabled = option.Enabled,
                    Hidden = option.Hidden,
                    Description = option.Description,
                };
                row.Listen(row.OnActivation, e =>
                {
                    if (e.When == EventWhen.Before && !SetSelected(id)) e.Prevent();
                });
                row.Listen(row.OnFocus, e => Emit(_optionFocus, new OptionFocusEvent
                {
                    When = e.When, Direction = e.Direction, OptionId = id, Value = choice.Value,
                }));
                rows.Add(row);
            }
            List.ReplaceChildren(rows);
            _options.Clear();
            _options.AddRange(normalized);
            if (SelectedId == null) return;
            var selected = _options.FirstOrDefault(o => o.Id == SelectedId);
            if (selected != null) RawValue = selected.Value;
            else
            {
                SelectedId = null;
                RawValue = null;
            }
        }

        private UIManager.FocusCapture _quickNavReturn;

        protected override string QuickNavHelp => "input.open_dropdown";
        protected override bool CanQuickNav(bool exact) =>
            !IsOpen && IsEnabled() && List.Children.Any(row => !row.IsLocallyHidden());

        protected override bool PerformQuickNav(InputEvent input, bool exact)
        {
            var manager = Manager;
            var origin = manager.CaptureFocus(input.CurrentTarget ?? Root);
            if (!Open()) return false;
            // Enter the choices directly, without a stop on the closed control.
            var row = List.GetChildById(RowId(SelectedId ?? ""));
            if (row == null || row.IsHidden()) row = List.GetVisibleChildren().FirstOrDefault();
            _quickNavReturn = origin;
            if (row != null && manager.SetFocus(row)) return true;
            Close(restoreFocus: false, silent: true);
            return false;
        }

        public bool Open()
        {
            if (IsOpen || !IsEnabled() || _options.Count == 0) return false;
            var e = Emit(OnOpened, new ActionEvent { When = EventWhen.Before });
            if (e.Prevented || Destroyed) return false;
            IsOpen = true;
            Manager?.TypeToFind.ClearForAction();
            int revision = ++_openRevision;
            (Manager ?? UIManager.Instance).Defer(this, () =>
            {
                if (_openRevision != revision || !IsOpen) return;
                Emit(_opened, new ActionEvent { When = EventWhen.After });
                if (Manager != null && !Destroyed && IsFocused)
                    Manager.SetFocus(List.GetChildById(RowId(SelectedId ?? "")) ?? List.Children.FirstOrDefault());
            });
            return true;
        }

        public bool Close(bool restoreFocus = true, bool silent = false)
        {
            if (!IsOpen) return false;
            if (!silent)
            {
                var e = Emit(OnClosed, new ActionEvent { When = EventWhen.Before });
                if (e.Prevented || Destroyed) return false;
            }
            IsOpen = false;
            if (!silent) Manager?.TypeToFind.ClearForAction();
            var origin = _quickNavReturn;
            _quickNavReturn = null;
            int revision = ++_openRevision;
            var manager = Manager ?? UIManager.Instance;
            if (origin != null && restoreFocus && HasFocus && manager.ActiveRoot == Root)
            {
                // Return before focus repair can land on the now-closed dropdown.
                if (!manager.RestoreFocus(origin.Root, origin, announce: true)) manager.SetFocus(this);
                restoreFocus = false;
            }
            manager.Defer(this, () =>
            {
                if (_openRevision != revision || IsOpen) return;
                if (!silent) Emit(_closed, new ActionEvent { When = EventWhen.After });
                if (Manager != null && !Destroyed && restoreFocus && HasFocus) Manager.SetFocus(this);
            });
            return true;
        }

        public int SelectedIndex => _options.FindIndex(o => o.Id == SelectedId);

        public bool SetValue(object value, bool silent = false)
        {
            if (value == null) return ClearSelection(silent);
            var choice = _options.FirstOrDefault(o => Equals(o.Value, value));
            return choice != null && SetSelected(choice.Id, silent);
        }

        public bool SetSelectedIndex(int index, bool silent = false)
        {
            if (_options.Count == 0) return false;
            index = Math.Max(0, Math.Min(_options.Count - 1, index));
            return SetSelected(_options[index].Id, silent);
        }

        public bool ClearSelection(bool silent = false) => ApplySelection(null, null, silent);

        public bool SetSelected(string id, bool silent = false)
        {
            var choice = _options.FirstOrDefault(o => o.Id == id);
            if (choice == null) return false;
            var row = List.GetChildById(RowId(id));
            if (!silent && (!row.IsEnabled() || row.IsLocallyHidden() || !IsEnabled())) return false;
            return ApplySelection(id, choice.Value, silent);
        }

        // The ValueChange handlers and setter may rebuild the screen this dropdown lives in, so focus captures
        // during them prefer this dropdown.
        private bool ApplySelection(string id, object value, bool silent)
        {
            if (!silent && (!IsEnabled() || IsHidden())) return false;
            if (SelectedId == id && Equals(RawValue, value))
            {
                if (!silent) Close();
                return false;
            }
            var manager = Manager;
            var restoreOverride = manager?.FocusRestoreKeyOverride;
            var old = RawValue;
            if (!silent)
            {
                if (manager != null) manager.FocusRestoreKeyOverride = EffectiveFocusKey;
                var e = Emit(OnValueChange, new ValueChangeEvent { When = EventWhen.Before, OldValue = old, Value = value });
                if (manager != null) manager.FocusRestoreKeyOverride = restoreOverride;
                if (Destroyed)
                {
                    if (!e.Prevented) manager?.Refocus();
                    return !e.Prevented;
                }
                if (e.Prevented) return false;
            }
            SelectedId = id;
            RawValue = value;
            if (silent) return true;
            if (manager != null) manager.FocusRestoreKeyOverride = EffectiveFocusKey;
            ValueSetter?.Invoke(value);
            if (manager != null) manager.FocusRestoreKeyOverride = restoreOverride;
            if (Destroyed)
            {
                manager?.Refocus();
                return true;
            }
            (manager ?? UIManager.Instance).Defer(this, () =>
            {
                if (manager != null) manager.FocusRestoreKeyOverride = EffectiveFocusKey;
                Emit(OnValueChange, new ValueChangeEvent { When = EventWhen.After, OldValue = old, Value = value });
                if (manager != null) manager.FocusRestoreKeyOverride = restoreOverride;
                if (!Destroyed && CloseOnSelect) Close();
            });
            return true;
        }

        protected internal override void OpenForDescendantFocus()
        {
            if (_options.Count > 0) IsOpen = true;
        }
    }
}
