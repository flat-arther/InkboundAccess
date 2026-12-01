using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Events;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.UI.Widgets
{
    /// <summary>A tree row. Children are visible while expanded; Enter activates when something listens.</summary>
    public class TreeItem : Container, IExpandable, IActivatable
    {
        private EventSource<WidgetEvent> _expanded, _collapsed;

        public TreeItem(string id = null) : base(id, navigation: false)
        {
            Role = "tree_item";
            PositionChildren = true;
            Speech.Role = false;
            Speech.IgnoreWhenNotFocused = true;
            Bind(new InputBinding
            {
                Id = "Activate", Key = Key.Enter, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.activate",
                Available = () => HasActivationSubscribers, PassThrough = true,
                Action = e =>
                {
                    if (!HasActivationSubscribers) return;
                    e.Prevent();
                    Activate(e);
                },
            });
        }

        public bool Expanded { get; private set; }

        /// <summary>Optional one-time child factory, evaluated on expansion, including silent restoration.</summary>
        public Func<IEnumerable<Widget>> ChildrenProvider { get; set; }

        /// <summary>Speak the visible child count after "expanded".</summary>
        public bool SpeakItemCount { get; set; } = true;

        public EventSource<WidgetEvent> OnExpanded => Source(ref _expanded, "Expanded");
        public EventSource<WidgetEvent> OnCollapsed => Source(ref _collapsed, "Collapsed");

        public bool Activate(InputEvent input = null) => Button.ActivateWidget(this, input);

        public override bool IsChildVisible(Widget child) => Expanded;

        public bool IsLeaf() => ChildrenProvider == null && Children.All(c => c.IsLocallyHidden());

        public override string GetValue()
        {
            if (IsLeaf()) return "";
            var value = Loc.T(Expanded ? "value.expanded" : "value.collapsed");
            if (Expanded && SpeakItemCount && (UIPreferences.TreeCounts?.Value ?? true))
            {
                int count = GetVisibleChildren().Count;
                value = Join(value, Loc.T(count == 1 ? "tree.item_count_one" : "tree.item_count", new { count }));
            }
            return value;
        }

        public override Widget GetDefaultChild()
        {
            if (!Expanded || (LastFocusedChild == null && LastFocusedKey == null)) return null;
            return base.GetDefaultChild();
        }

        public override Widget GetEntryChild(int direction) => GetDefaultChild();

        public void ClearDescent()
        {
            LastFocusedChild = null;
            LastFocusedKey = null;
        }

        /// <summary>Expansion is inspection, not activation, so it is available on disabled rows.</summary>
        public bool SetExpanded(bool value, bool silent = false, bool announce = true)
        {
            if (value && ChildrenProvider != null)
            {
                // Materialize detached children first. A failed factory remains retryable.
                var children = ChildrenProvider().ToArray();
                ReplaceChildren(children);
                ChildrenProvider = null;
            }
            if (Expanded == value || (value && IsLeaf())) return false;
            bool movesFocus = !value && HasFocus && !IsFocused;
            void Update()
            {
                Expanded = value;
                if (!value)
                {
                    ClearDescent();
                    foreach (var node in Walk().Skip(1))
                        if (node is IExpandable expandable)
                        {
                            expandable.SetExpanded(false, silent: true, announce: false);
                            expandable.ClearDescent();
                        }
                }
                if (!silent)
                {
                    Emit(value ? OnExpanded : OnCollapsed, new WidgetEvent());
                    if (announce && !movesFocus) Announce(SpeechElement.Value);
                }
                Manager?.Changed(ChangeKind.State, this);
            }
            if (Manager != null) Manager.Batch(Update, announce: !silent && announce);
            else Update();
            return true;
        }

        public bool Expand(bool silent = false, bool skipAnnouncement = false) => SetExpanded(true, silent, !skipAnnouncement);
        public bool Collapse(bool silent = false, bool skipAnnouncement = false) => SetExpanded(false, silent, !skipAnnouncement);
    }

    /// <summary>
    /// Tree view over nested <see cref="TreeItem"/>s, navigated as a flat list of visible rows. Right expands or
    /// enters, Left collapses or goes to the parent, Home/End stay on the current level, Ctrl+Home/End the whole tree.
    /// </summary>
    public class Tree : Container
    {
        public Tree(string id = null) : base(id, navigation: false)
        {
            TypeToFindEnabled = true; SearchDepth = 3;
            Role = "tree";
            PositionChildren = true;
            WrapAround = false;
            BindListNavigation();
            Bind(new InputBinding { Id = "Expand", Key = Key.RightArrow, Description = "action.expand", Group = InputBindingGroups.Navigation, Action = e => { if (ExpandCurrent()) e.Prevent(); } });
            Bind(new InputBinding { Id = "Collapse", Key = Key.LeftArrow, Description = "action.collapse", Group = InputBindingGroups.Navigation, Action = e => { if (CollapseCurrent()) e.Prevent(); } });
            Bind(new InputBinding { Id = "ToggleExpand", Key = Key.Enter, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.toggle_expand",
                Available = () => Manager?.FocusedWidget is TreeItem item && !item.IsLeaf(), PassThrough = true, Action = e => { if (ToggleCurrent()) e.Prevent(); } });
            Bind(new InputBinding { Id = "FirstTree", Key = Key.Home, Ctrl = true, Description = "action.first_tree_item", Group = InputBindingGroups.Navigation, Action = e => { if (NavigateTreeEdge(1)) e.Prevent(); } });
            Bind(new InputBinding { Id = "LastTree", Key = Key.End, Ctrl = true, Description = "action.last_tree_item", Group = InputBindingGroups.Navigation, Action = e => { if (NavigateTreeEdge(-1)) e.Prevent(); } });
        }

        /// <summary>Right expands and enters in one step; Left collapses the parent when leaving a child.</summary>
        private bool? _simplifyNavigation;
        public bool SimplifyNavigation { get => _simplifyNavigation ?? UIPreferences.SimpleTrees?.Value ?? false; set => _simplifyNavigation = value; }

        /// <summary>Home/End move within the current level rather than the whole tree.</summary>
        private bool? _homeEndCurrentDepth;
        public bool HomeEndCurrentDepth { get => _homeEndCurrentDepth ?? UIPreferences.TreeLevelEdges?.Value ?? true; set => _homeEndCurrentDepth = value; }

        private List<Widget> FlatRows()
        {
            var rows = new List<Widget>();
            void Visit(Widget node)
            {
                foreach (var child in node.Children)
                {
                    if (child.IsHidden()) continue;
                    rows.Add(child);
                    if (child is IExpandable expandable && expandable.Expanded) Visit(child);
                }
            }
            Visit(this);
            return rows;
        }

        private (Widget Row, int Index) FocusedRow(List<Widget> rows)
        {
            for (var node = Manager?.FocusedWidget; node != null && node != this; node = node.Parent)
            {
                int index = rows.IndexOf(node);
                if (index >= 0) return (node, index);
            }
            return (null, -1);
        }

        private bool FocusRow(Widget target, int direction = 0)
        {
            if (target == null) return false;
            (target as IExpandable)?.ClearDescent();
            return Manager.SetFocus(target, direction: direction);
        }

        public override bool Navigate(int direction)
        {
            var rows = FlatRows();
            int index = FocusedRow(rows).Index;
            int next = index >= 0 ? index + direction : direction == 1 ? 0 : rows.Count - 1;
            return next >= 0 && next < rows.Count && FocusRow(rows[next], direction);
        }

        public override bool NavigatePage(int direction)
        {
            var rows = FlatRows();
            if (rows.Count == 0) return false;
            int index = FocusedRow(rows).Index;
            int next = index >= 0 ? System.Math.Max(0, System.Math.Min(rows.Count - 1, index + direction * PageSize))
                : direction == 1 ? 0 : rows.Count - 1;
            if (next == index) return false;
            return FocusRow(rows[next], direction);
        }

        public bool NavigateTreeEdge(int direction)
        {
            var rows = FlatRows();
            return FocusRow(direction == 1 ? rows.FirstOrDefault() : rows.LastOrDefault(), direction);
        }

        private bool NavigateLevelEdge(int direction)
        {
            if (!HomeEndCurrentDepth) return NavigateTreeEdge(direction);
            var row = FocusedRow(FlatRows()).Row;
            var level = row?.Parent ?? this;
            var children = level.GetVisibleChildren();
            return FocusRow(direction == 1 ? children.FirstOrDefault() : children.LastOrDefault(), direction);
        }

        public override bool NavigateToFirst() => NavigateLevelEdge(1);
        public override bool NavigateToLast() => NavigateLevelEdge(-1);

        public bool ExpandCurrent()
        {
            var node = Manager?.FocusedWidget;
            if (!(node is TreeItem item) || item.IsLeaf()) return false;
            if (!item.Expanded)
            {
                if (!item.Expand(false, SimplifyNavigation)) return false;
                if (!SimplifyNavigation) return true;
            }
            return FocusRow(item.GetVisibleChildren().FirstOrDefault());
        }

        public bool CollapseCurrent()
        {
            var node = Manager?.FocusedWidget;
            if (node == null) return false;
            if (node is TreeItem item && item.Expanded) return item.Collapse();
            for (var parent = node.Parent; parent != null && parent != this; parent = parent.Parent)
            {
                if (!(parent is TreeItem parentItem)) continue;
                if (SimplifyNavigation) return parentItem.Collapse();
                return FocusRow(parentItem);
            }
            return false;
        }

        public bool ToggleCurrent()
        {
            if (SimplifyNavigation) return ExpandCurrent();
            if (!(Manager?.FocusedWidget is TreeItem item) || item.IsLeaf()) return false;
            return item.SetExpanded(!item.Expanded);
        }
    }
}
