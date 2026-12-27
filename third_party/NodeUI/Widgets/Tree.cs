#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI.Widgets
{
    /// <summary>A general-purpose row. Children are visible while expanded; Enter activates when something listens.</summary>
    public class Item : RowCollection, IActivatable
    {
        public Item(string id = null) : base(id, navigation: false)
        {
            Role = "item";
            ExpansionMode = ExpansionMode.Inherit;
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

        public bool Activate(InputEvent input = null) => Button.ActivateWidget(this, input);

        public override Widget GetDefaultChild()
        {
            if (!Expanded || (LastFocusedChild == null && LastFocusedKey == null)) return null;
            return base.GetDefaultChild();
        }

        public override Widget GetEntryChild(int direction) => GetDefaultChild();
    }

    /// <summary>
    /// Tree view over nested <see cref="Widget"/>s, navigated as a flat list of visible rows. Right expands or
    /// enters, Left collapses or goes to the parent, Home/End stay on the current level, Ctrl+Home/End the whole tree.
    /// </summary>
    public class Tree : RowCollection
    {
        public Tree(string id = null) : base(id, navigation: false)
        {
            TypeToFindEnabled = true; SearchDepth = 3;
            Role = "tree";
            ChildExpansion = ExpansionMode.Inline;
            PositionChildren = true;
            WrapAround = false;
            BindListNavigation();
            Bind(new InputBinding { Id = "Expand", Key = Key.RightArrow, Description = "action.expand", Group = InputBindingGroups.Navigation, Action = e => { if (ExpandCurrent()) e.Prevent(); } });
            Bind(new InputBinding { Id = "Collapse", Key = Key.LeftArrow, Description = "action.collapse", Group = InputBindingGroups.Navigation, Action = e => { if (CollapseCurrent()) e.Prevent(); } });
            Bind(new InputBinding { Id = "ToggleExpand", Key = Key.Enter, Phase = InputPhase.Press, AllowRepeat = false, Description = "action.toggle_expand",
                Available = () => Manager?.FocusedWidget is Widget item && !item.IsLeaf(), PassThrough = true, Action = e => { if (ToggleCurrent()) e.Prevent(); } });
            Bind(new InputBinding { Id = "FirstTree", Key = Key.Home, Ctrl = true, Description = "action.first_tree_item", Group = InputBindingGroups.Navigation, Action = e => { if (NavigateTreeEdge(1)) e.Prevent(); } });
            Bind(new InputBinding { Id = "LastTree", Key = Key.End, Ctrl = true, Description = "action.last_tree_item", Group = InputBindingGroups.Navigation, Action = e => { if (NavigateTreeEdge(-1)) e.Prevent(); } });
        }

        /// <summary>Right expands and enters in one step; Left collapses the parent when leaving a child.</summary>
        private bool? _simplifyNavigation;
        public bool SimplifyNavigation { get => _simplifyNavigation ?? Host.SimpleTrees() ?? false; set => _simplifyNavigation = value; }

        /// <summary>Home/End move within the current level rather than the whole tree.</summary>
        private bool? _homeEndCurrentDepth;
        public bool HomeEndCurrentDepth { get => _homeEndCurrentDepth ?? Host.TreeLevelEdges() ?? true; set => _homeEndCurrentDepth = value; }

        private List<Widget> FlatRows() => NavigationRows();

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
            if (target.Expanded) target.ClearDescent();
            return Manager.SetFocus(target, direction: direction);
        }

        protected override bool NavigateRows(int direction)
        {
            var rows = FlatRows();
            int index = FocusedRow(rows).Index;
            int next = index >= 0 ? index + direction : direction == 1 ? 0 : rows.Count - 1;
            return next >= 0 && next < rows.Count && FocusRow(rows[next], direction);
        }

        protected override bool JumpRows(int direction)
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
            if (HasPageSource && !ManualPaging) return GoToIndex(direction == 1 ? 0 : TotalItems - 1);
            var rows = FlatRows();
            return FocusRow(direction == 1 ? rows.FirstOrDefault() : rows.LastOrDefault(), direction);
        }

        private bool NavigateLevelEdge(int direction)
        {
            if (!HomeEndCurrentDepth || HasPageSource && Manager?.FocusedWidget?.Parent == this) return NavigateTreeEdge(direction);
            var row = FocusedRow(FlatRows()).Row;
            var level = row?.Parent ?? this;
            var children = level.GetVisibleChildren();
            if (ManualPaging) children = children.Where(FlatRows().Contains).ToList();
            return FocusRow(direction == 1 ? children.FirstOrDefault() : children.LastOrDefault(), direction);
        }

        public override bool NavigateToFirst() => NavigateLevelEdge(1);
        public override bool NavigateToLast() => NavigateLevelEdge(-1);

        public bool ExpandCurrent()
        {
            var item = Manager?.FocusedWidget;
            if (item == null || item.IsLeaf()) return false;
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
            if (node.Expanded) return node.Collapse();
            for (var parent = node.Parent; parent != null && parent != this; parent = parent.Parent)
            {
                if (!parent.Expanded) continue;
                if (SimplifyNavigation) return parent.Collapse();
                return FocusRow(parent);
            }
            return false;
        }

        public bool ToggleCurrent()
        {
            if (SimplifyNavigation) return ExpandCurrent();
            if (!(Manager?.FocusedWidget is Widget item) || item.IsLeaf()) return false;
            return item.SetExpanded(!item.Expanded);
        }
    }
}
