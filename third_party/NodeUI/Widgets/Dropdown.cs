#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI.Widgets
{
    public class DropdownOption
    {
        public string Id;
        public Dynamic<string> Label;
        public object Value;
        public Dynamic<bool> Enabled;
        public Dynamic<bool> Hidden;
        public Dynamic<string> Description;
        public Dynamic<string> DisabledReason;
        public string[] Keywords = Array.Empty<string>();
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
    public partial class Dropdown : Container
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
            List.ChildExpansion = ExpansionMode.None;
            ConfigureChoices();
            foreach (var key in new[] { Key.Enter, Key.Space })
                Bind(new InputBinding
                {
                    Id = "Open:" + key, Key = key, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.open",
                    Available = () => !IsOpen && CanOpen,
                    When = _ => !IsOpen,
                    Action = e => { e.Prevent(); Open(); },
                });
            List.Bind(new InputBinding
            {
                Id = "Cancel", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.cancel",
                Action = e => { e.Prevent(); Cancel(); },
            });
            Listen(OnFocus, e =>
            {
                if (e.When == EventWhen.Before && e.Direction == FocusDirection.Leave && !e.OpensHelp) CloseCore(DropdownCloseReason.FocusLost, false, true);
            });
            if (options != null) SetOptions(options);
        }

        // Closed controls must not start an ancestor list's typeahead session.
        public override bool OnCharInput(string text) => !IsOpen && IsFocused;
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
            return Summary();
        }

        private string RowId(string optionId) => Id + ":option:" + optionId;

        public void SetOptions(IEnumerable<DropdownOption> options)
        {
            ReconcileOptions(options);
        }

        private UIManager.FocusCapture _quickNavReturn;

        protected override string QuickNavHelp => "input.open_dropdown";
        protected override bool CanQuickNav(bool exact) =>
            !IsOpen && IsEnabled() && CanOpen;

        protected override bool PerformQuickNav(InputEvent input, bool exact)
        {
            var manager = Manager;
            var origin = manager.CaptureFocus(input.CurrentTarget ?? Root);
            if (!Open()) return false;
            _quickNavReturn = origin;
            if (FocusChoice()) return true;
            Close(restoreFocus: false, silent: true);
            return false;
        }

        public bool Open()
        {
            if (IsOpen || !IsEnabled() || IsHidden() || !CanOpen) return false;
            if (!_options.Any(o => !o.Hidden.Get())) { ReloadOptions(); return false; }
            if (!Signal("Open", true, Opening)) return false;
            var e = Emit(OnOpened, new ActionEvent { When = EventWhen.Before });
            if (e.Prevented || Destroyed || !_options.Any(o => !o.Hidden.Get())) return false;
            BeginSession();
            IsOpen = true;
            Manager?.TypeToFind.ClearForAction();
            int revision = ++_openRevision;
            DeferCompletion(() =>
            {
                if (_openRevision != revision || !IsOpen) return;
                Emit(_opened, new ActionEvent { When = EventWhen.After });
                Signal("Open", false, Opened);
                if (Manager != null && !Destroyed && IsFocused)
                    FocusChoice();
            });
            return true;
        }

        public bool Close(bool restoreFocus = true, bool silent = false) =>
            CloseCore(DropdownCloseReason.Programmatic, restoreFocus, silent);

        private bool CloseCore(DropdownCloseReason reason, bool restoreFocus = true, bool silent = false)
        {
            if (!IsOpen) return false;
            if (!silent)
            {
                if (!Signal("Close", true, Closing, reason)) return false;
                var e = Emit(OnClosed, new ActionEvent { When = EventWhen.Before });
                if (e.Prevented || Destroyed) return false;
            }
            if (!silent && reason != DropdownCloseReason.Cancelled && reason != DropdownCloseReason.Confirmed && CommitMode == SelectionCommitMode.OnClose && !CommitPending(false)) return false;
            CancelLoading();
            LastCloseReason = reason;
            IsOpen = false;
            ActiveOption = null;
            List.Selection.Reset(selectedIds);
            if (!silent) Manager?.TypeToFind.ClearForAction();
            var origin = _quickNavReturn;
            _quickNavReturn = null;
            int revision = ++_openRevision;
            var manager = Manager;
            if (origin != null && restoreFocus && HasFocus && manager.ActiveRoot == Root)
            {
                // Return before focus repair can land on the now-closed dropdown.
                if (!manager.RestoreFocus(origin.Root, origin, announce: true)) manager.SetFocus(this);
                restoreFocus = false;
            }
            DeferCompletion(() =>
            {
                if (_openRevision != revision || IsOpen) return;
                if (!silent) { Emit(_closed, new ActionEvent { When = EventWhen.After }); Signal("Close", false, Closed, reason); }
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

        public bool ClearSelection(bool silent = false) => SetSelectedIds(Array.Empty<string>(), silent);

        public bool SetSelected(string id, bool silent = false)
        {
            return id != null && SetSelectedIds(new[] { id }, silent);
        }

        protected internal override void OpenForDescendantFocus()
        {
            if (!IsOpen && CanOpen) { BeginSession(); IsOpen = true; }
        }
    }
}
