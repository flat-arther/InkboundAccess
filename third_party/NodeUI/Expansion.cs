#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NodeUI.Widgets;
namespace NodeUI;

public enum ExpansionMode { Inherit, None, Inline, Submenu }

public partial class Widget : IExpandable
{
        private EventSource<WidgetEvent>? _expanded, _collapsed;
        private ExpansionMode _mode;
        public ExpansionMode ExpansionMode
        {
            get => _mode;
            set
            {
                if (_mode == value) return;
                _mode = value;
                if (value == ExpansionMode.None) Expanded = false;
                else if (Children.Count > 0) BindBranch();
                Refresh();
            }
        }
        public ExpansionMode ChildExpansion { get; set; } = ExpansionMode.Inherit;
        public ExpansionMode EffectiveExpansion
        {
            get
            {
                if (this is Dropdown) return ExpansionMode.None;
                if (ExpansionMode != ExpansionMode.Inherit) return ExpansionMode;
                for (var p = Parent; p != null; p = p.Parent)
                    if (p.ChildExpansion != ExpansionMode.Inherit) return p.ChildExpansion;
                return ExpansionMode.Inline;
            }
        }

        private bool _branchBindings;
        private void BindBranch()
        {
            if (_branchBindings || ExpansionMode == ExpansionMode.None) return;
            _branchBindings = true;
            void BranchAction(string id, string description, Func<bool> when, Func<bool> run)
            {
                RegisterAction(new UIAction { Id = id, Description = description,
                    Group = ActionGroups.Navigation, AllowDisabled = true, Available = when,
                    When = _ => when(), Action = e => { if (run()) e.Prevent(); } });
            }
            bool Local() => Expanded && EffectiveExpansion == ExpansionMode.Submenu;
            bool InTree() => Ancestors().OfType<Tree>().Any();
            bool CanEnter() => IsFocused && !IsLeaf() && (EffectiveExpansion == ExpansionMode.Submenu || !InTree());
            bool EnterBranch()
            {
                bool submenu = EffectiveExpansion == ExpansionMode.Submenu;
                if (!Expanded)
                {
                    if (!Expand(skipAnnouncement: submenu)) return false;
                    if (!submenu) return true;
                }
                var child = GetVisibleChildren().FirstOrDefault();
                return child != null && Manager != null && Manager.SetFocus(child);
            }
            BranchAction("Branch.Expand", "action.expand", CanEnter, EnterBranch);
            BranchAction("Branch.Open", "action.open", () => CanEnter() && !HasActivationSubscribers, EnterBranch);
            BranchAction("Branch.Collapse", "action.collapse", () => Local() || (Expanded && !InTree()), () => Collapse());
            BranchAction("Branch.Cancel", "action.collapse", Local, () => Collapse());
            bool Step(int delta)
            {
                if (this is RowCollection collection && collection.PagingEnabled) return collection.Navigate(delta);
                var rows = GetVisibleChildren();
                if (rows.Count == 0) return false;
                int i = GetFocusedChild() is Widget focused ? rows.IndexOf(focused) : -1;
                return Manager != null && Manager.SetFocus(rows[(i + delta + rows.Count) % rows.Count]);
            }
            BranchAction("Branch.Previous", "action.previous_item", Local, () => Step(-1));
            BranchAction("Branch.Next", "action.next_item", Local, () => Step(1));
        }

        private IEnumerable<Widget> Ancestors()
        {
            for (var p = Parent; p != null; p = p.Parent) yield return p;
        }

        public bool Expanded { get; private set; }

        /// <summary>Optional one-time child factory, evaluated on expansion, including silent restoration.</summary>
        private Func<IEnumerable<Widget>>? _provider;
        public Func<IEnumerable<Widget>>? ChildrenProvider
        {
            get => _provider;
            set { _provider = value; if (value != null) BindBranch(); }
        }

        /// <summary>Speak the visible child count after "expanded".</summary>
        public bool SpeakItemCount { get; set; } = true;

        public EventSource<WidgetEvent> OnExpanded => Source(ref _expanded, "Expanded");
        public EventSource<WidgetEvent> OnCollapsed => Source(ref _collapsed, "Collapsed");

        // Transient popup children do not turn their owner into an expandable branch.
        internal virtual bool ParticipatesInExpansion => true;
        public bool IsLeaf() => EffectiveExpansion == ExpansionMode.None ||
            (ChildrenProvider == null && Children.All(c => !c.ParticipatesInExpansion || c.IsLocallyHidden()));

        protected virtual string ExpansionText(bool open)
        {
            if (IsLeaf()) return "";
            var value = Services.T(Expanded ? "value.expanded" : "value.collapsed");
            if (Expanded && SpeakItemCount && (Services.TreeCounts() ?? true))
            {
                int count = GetVisibleChildren().Count;
                value = Join(value, Services.T(count == 1 ? "tree.item_count_one" : "tree.item_count", ("count", count)));
            }
            return value;
        }

        public void ClearDescent()
        {
            LastFocusedChild = null;
            LastFocusedKey = null;
        }

        /// <summary>Expansion is inspection, not activation, so it is available on disabled rows.</summary>
        public bool SetExpanded(bool value, bool silent = false, bool announce = true)
        {
            if (Expanded == value || (value && IsLeaf())) return false;
            string action = value ? "Expand" : "Collapse";
            if (!silent && !Route(action, true)) return false;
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
                        if (node is Widgets.Dropdown dropdown) dropdown.Close(false, true);
                        else if (node is IExpandable expandable && expandable.Expanded)
                        {
                            expandable.SetExpanded(false, silent: true, announce: false);
                            expandable.ClearDescent();
                        }
                }
                if (!silent)
                {
                    Manager?.TypeToFind.ClearForAction();
                    Route(action, false);
                    Emit(value ? OnExpanded : OnCollapsed, new WidgetEvent());
                    if (announce && !movesFocus) Announce(SpeechElement.State);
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
