#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI.Widgets
{
    /// <summary>
    /// Modal panel: traps input, Escape cancels, Enter triggers the default action. Content rows come first,
    /// then a row of action buttons navigated with Left/Right.
    /// </summary>
    public partial class Dialog : Panel
    {
        private EventSource<ActionEvent>? _cancel;

        public Dialog(string? id = null) : base(id)
        {
            Role = "dialog";
            TrapInput = true;
            WrapAround = true;
            BindListNavigation();
            RemoveAction("PagePrevious");
            RemoveAction("PageNext");
            RegisterAction(new UIAction
            {
                Id = "Cancel", AllowRepeat = false, Description = "action.cancel",
                Action = e => { e.Prevent(); Cancel(e); },
            });
            RegisterAction(new UIAction
            {
                Id = "DefaultAction", AllowRepeat = false, Description = "action.activate",
                Available = () => DefaultAction is IActivatable && Contains(DefaultAction) && DefaultAction.IsEnabled() && !DefaultAction.IsHidden(),
                Action = e =>
                {
                    e.Prevent();
                    if (DefaultAction is IActivatable target && Contains(DefaultAction)) target.Activate(e);
                },
            });
        }

        /// <summary>Before is preventable; closing the game's dialog belongs to subscribers.</summary>
        public EventSource<ActionEvent> OnCancel => Source(ref _cancel, "Cancel");

        public Widget? DefaultAction { get; set; }
        public HorizontalList? ButtonRow { get; private set; }

        /// <summary>Builds a dialog from content rows and action buttons.</summary>
        public static Dialog Make(string id, Dynamic<string> title, IEnumerable<Widget> content, IList<Button> actions, int? defaultButton = null)
        {
            if (actions.Count > 0 || defaultButton != null)
            {
                defaultButton = defaultButton ?? 0;
                if (defaultButton < 0 || defaultButton >= actions.Count) throw new ArgumentOutOfRangeException(nameof(defaultButton));
            }
            var dialog = new Dialog(id) { Label = title };
            dialog.AddChildren(content);
            dialog.SetButtons(actions, defaultButton ?? 0);
            return dialog;
        }

        /// <summary>Escape does nothing in this dialog, so help doesn't list it. The key is still consumed.</summary>
        public void BlockCancel()
        {
            OnCancel.Subscribe(e => { if (e.When == EventWhen.Before) e.Prevent(); });
            var binding = GetAction("Cancel");
            if (binding != null) binding.Available = () => false;
        }

        public bool Cancel(InputEvent? input = null)
        {
            if (!IsEnabled()) return false;
            var e = Emit(OnCancel, new ActionEvent { When = EventWhen.Before, Input = input });
            if (e.Prevented) return false;
            if (!Destroyed) Complete(OnCancel, new ActionEvent { When = EventWhen.After, Input = input });
            return true;
        }

        public HorizontalList? SetButtons(IList<Button> buttons, int defaultIndex = 0)
        {
            void Set()
            {
                if (ButtonRow != null)
                {
                    var focus = Manager?.CaptureFocus(ButtonRow);
                    foreach (var child in ButtonRow.GetChildren())
                        if (child is not Button existing || !buttons.Contains(existing)) ButtonRow.RemoveChild(child, destroy: true);
                    for (int i = 0; i < buttons.Count; i++)
                    {
                        var button = buttons[i];
                        if (button.Parent == ButtonRow)
                        {
                            if (button.IndexInParent != i) ButtonRow.ReorderChild(button, i);
                        }
                        else ButtonRow.AddChild(button, i);
                    }
                    DefaultAction = buttons.Count > defaultIndex ? buttons[defaultIndex] : null;
                    if (focus != null) Manager?.RestoreFocus(ButtonRow, focus, announce: false);
                    return;
                }
                if (buttons.Count == 0) { DefaultAction = null; return; }
                var row = new HorizontalList(Id + ":buttons", navigation: false) { Transparent = true, PositionChildren = false, WrapAround = false };
                row.BindTabNavigation();
                row.BindNavigation();
                row.RegisterAction(new UIAction
                {
                    Id = "PreviousButton", Description = "action.previous_item", Group = ActionGroups.Navigation,
                    Action = e => { if (row.Navigate(-1)) e.Prevent(); },
                });
                row.RegisterAction(new UIAction
                {
                    Id = "NextButton", Description = "action.next_item", Group = ActionGroups.Navigation,
                    Action = e => { if (row.Navigate(1)) e.Prevent(); },
                });
                row.AddChildren(buttons);
                AddChild(row);
                ButtonRow = row;
                DefaultAction = buttons.Count > defaultIndex ? buttons[defaultIndex] : null;
            }
            if (Manager != null) Manager.Batch(Set);
            else Set();
            return ButtonRow;
        }

        public void SetDefaultActionWidget(Widget widget)
        {
            if (widget != null && !Contains(widget)) throw new ArgumentException("Default action must belong to the dialog");
            DefaultAction = widget;
        }

        public List<Widget> GetActionButtons() => ButtonRow?.GetChildren() ?? new List<Widget>();
        public List<Widget> GetContent() => Children.Where(c => c != ButtonRow).ToList();
    }
}
