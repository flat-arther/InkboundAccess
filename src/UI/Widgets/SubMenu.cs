using System;
using InkboundAccess.Events;
using InkboundAccess.Input;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.UI.Widgets
{
    /// <summary>A menu entry that opens a nested list: Enter or Right opens, Left or Escape closes.</summary>
    public class SubMenu : Container, IExpandable
    {
        private EventSource<WidgetEvent> _expanded, _collapsed;

        public SubMenu(string id = null) : base(id)
        {
            Role = "submenu";
            Speech.IgnoreWhenNotFocused = true;
            BindListNavigation();
            // List navigation applies only inside the opened menu.
            foreach (var binding in GetBindings())
            {
                var when = binding.When;
                binding.When = e => Expanded && (when == null || when(e));
            }
            Bind(new InputBinding { Id = "Enter:Enter", Key = Key.Enter, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.open", Available = () => IsFocused && !Expanded && !IsLeaf(), PassThrough = true, Action = e => { if (Enter()) e.Prevent(); } });
            Bind(new InputBinding { Id = "Enter:Right", Key = Key.RightArrow, Description = "action.open", Available = () => IsFocused && !Expanded && !IsLeaf(), PassThrough = true, Action = e => { if (Enter()) e.Prevent(); } });
            Bind(new InputBinding { Id = "Leave:Left", Key = Key.LeftArrow, Description = "action.collapse", Available = () => Expanded, PassThrough = true, Action = e => { if (Collapse()) e.Prevent(); } });
            Bind(new InputBinding { Id = "Leave:Escape", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.collapse", Available = () => Expanded, PassThrough = true, Action = e => { if (Collapse()) e.Prevent(); } });
        }

        public bool Expanded { get; private set; }

        public EventSource<WidgetEvent> OnExpanded => Source(ref _expanded, "Expanded");
        public EventSource<WidgetEvent> OnCollapsed => Source(ref _collapsed, "Collapsed");

        public override bool IsChildVisible(Widget child) => Expanded;

        public bool IsLeaf()
        {
            foreach (var child in Children)
                if (!child.IsLocallyHidden()) return false;
            return true;
        }

        public override Widget GetDefaultChild()
        {
            if (!Expanded || (LastFocusedChild == null && LastFocusedKey == null)) return null;
            return base.GetDefaultChild();
        }

        public override Widget GetEntryChild(int direction) =>
            !Expanded || (LastFocusedChild == null && LastFocusedKey == null) ? null : base.GetEntryChild(direction);

        public void ClearDescent()
        {
            LastFocusedChild = null;
            LastFocusedKey = null;
        }

        internal static void CollapseDescendants(Widget node)
        {
            foreach (var child in node.GetChildren())
            {
                CollapseDescendants(child);
                if (child is IExpandable expandable) expandable.SetExpanded(false, silent: true, announce: false);
                else if (child is Dropdown dropdown) dropdown.Close(restoreFocus: false, silent: true);
            }
        }

        public bool SetExpanded(bool value, bool silent = false, bool announce = true)
        {
            if (!silent && !IsEnabled()) return false;
            if (Expanded == value || (value && IsLeaf())) return false;
            void Update()
            {
                Expanded = value;
                if (!value)
                {
                    ClearDescent();
                    CollapseDescendants(this);
                }
                if (!silent) Emit(value ? OnExpanded : OnCollapsed, new WidgetEvent());
                Manager?.Changed(ChangeKind.State, this);
            }
            if (Manager != null) Manager.Batch(Update, announce: !silent && announce);
            else Update();
            return true;
        }

        public bool Expand(bool silent = false) => SetExpanded(true, silent);
        public bool Collapse(bool silent = false) => SetExpanded(false, silent);

        public bool Enter()
        {
            if (Expanded || Manager == null) return false;
            if (!Expand()) return false;
            return NavigateToFirst();
        }
    }
}
