#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI.Widgets
{
    /// <summary>A widget whose children are navigated one at a time (Up/Down by default).</summary>
    public class Container : Widget, ICharInputHandler
    {
        private EventSource<NavigationEvent> _navigationWrap;
        private int _pageSize = 10;

        public Container(string id = null, bool navigation = false) : base(id)
        {
            ExpansionMode = ExpansionMode.None;
            if (navigation) BindNavigation(Key.UpArrow, Key.DownArrow);
            Bind(new InputBinding { Id = "SearchBackspace", Key = Key.Backspace, Description = "modsettings.search_backspace", Group = InputBindingGroups.Standard,
                When = e => Manager?.TypeToFind.Active(this) == true,
                Action = e => { if (Manager?.TypeToFind.Backspace(this) == true) e.Prevent(); } });
            Bind(new InputBinding { Id = "SearchClear", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false,
                When = e => Manager?.TypeToFind.Active(this) == true,
                Description = "modsettings.search_clear", Group = InputBindingGroups.Standard, Action = e => { if (Manager?.TypeToFind.Clear(this) == true) e.Prevent(); } });
        }

        public virtual bool OnCharInput(string text) => Manager?.TypeToFind.Append(this, text) == true;
        internal bool UpdateSearchComposition(string text) => Manager?.TypeToFind.UpdateComposition(this, text) == true;

        public Func<Container, string, Widget, IReadOnlyList<SearchResult>> SearchProvider { get; set; }
        public bool SearchDescriptions { get; set; } = true;
        public bool SearchCollapsed { get; set; } = true;
        public bool TypeToFindEnabled { get; set; }
        /// <summary>Inclusive descent depth; list default 2, tree default 3, other containers 5.</summary>
        public int SearchDepth { get; set; } = 5;
        public Func<bool, IEnumerable<SearchCandidate>> TypeToFindCandidateProvider { get; set; }
        public virtual IEnumerable<SearchCandidate> GetTypeToFindCandidates(bool includeTooltips) =>
            TypeToFindCandidateProvider != null ? TypeToFindCandidateProvider(includeTooltips)
                : TypeaheadSearch.CollectCandidates(this, SearchDepth, includeTooltips);

        public EventSource<NavigationEvent> OnNavigationWrap => Source(ref _navigationWrap, "NavigationWrap");

        public int PageSize
        {
            get => _pageSize;
            set
            {
                if (value < 1) throw new ArgumentOutOfRangeException(nameof(value));
                _pageSize = value;
            }
        }

        /// <summary>Child index focused on first entry, when nothing was focused before.</summary>
        public int DefaultIndex { get; set; }

        public bool WrapAround { get; set; } = true;

        /// <summary>Enter at the first or last child when focus arrives by navigation. Defaults to Transparent.</summary>
        public bool? UseDirectionalEntry { get; set; }

        /// <summary>Swallow navigation keys at the ends instead of letting them bubble to ancestors.</summary>
        public bool ConsumeNavigationAtBoundary { get; set; }

        public T Add<T>(T child, int index = -1) where T : Widget => AddChild(child, index);
        public Widget Remove(Widget child, bool destroy = false) => RemoveChild(child, destroy);

        protected void EmitNavigationWrap(int direction)
        {
            Emit(_navigationWrap, new NavigationEvent { Direction = direction });
            Manager?.HandleNavigationWrap();
        }
        internal void NotifySearchWrap(int direction) => EmitNavigationWrap(direction);

        /// <summary>Visible children that can take focus.</summary>
        protected List<Widget> Candidates() =>
            Children.Where(c => !c.IsHidden() && (Manager == null || Manager.FocusTarget(c, 0) != null)).ToList();

        public override Widget GetDefaultChild()
        {
            var candidates = Candidates();
            return candidates.FirstOrDefault(c => c.EffectiveFocusKey == LastFocusedKey)
                ?? candidates.FirstOrDefault(c => c == LastFocusedChild)
                ?? candidates.FirstOrDefault(c => GetChildIndex(c) >= DefaultIndex)
                ?? candidates.FirstOrDefault();
        }

        public override Widget GetEntryChild(int direction)
        {
            if (UseDirectionalEntry ?? Transparent)
            {
                var candidates = Candidates();
                if (direction == -1) return candidates.LastOrDefault();
                if (direction == 1) return candidates.FirstOrDefault();
            }
            return GetDefaultChild();
        }

        public Func<Container, IEnumerable<Widget>> NavigationView { get; set; }

        protected List<Widget> NavigationRows()
        {
            var rows = AllNavigationRows();
            return this is RowCollection collection ? collection.NavigationWindow(rows) : rows;
        }

        protected List<Widget> AllNavigationRows()
        {
            if (NavigationView != null) return NavigationView(this).Where(w => !w.IsHidden()).ToList();
            var rows = new List<Widget>();
            void Visit(Widget parent)
            {
                if (parent != this && parent is RowCollection branch && branch.Pagination.Mode == PaginationMode.Manual)
                {
                    rows.AddRange(branch.NavigationRows());
                    return;
                }
                foreach (var row in parent.GetVisibleChildren())
                {
                    if (Manager != null && Manager.FocusTarget(row, 0) == null) continue;
                    rows.Add(row);
                    if (row.Expanded && row.EffectiveExpansion == ExpansionMode.Inline) Visit(row);
                }
            }
            Visit(this);
            return rows;
        }

        private int CurrentRow(List<Widget> rows)
        {
            for (var w = Manager?.FocusedWidget; w != null && w != this; w = w.Parent)
            {
                int index = rows.IndexOf(w);
                if (index >= 0) return index;
            }
            return -1;
        }

        private bool MoveTo(Widget row, int direction)
        {
            if (row.Expanded) row.ClearDescent();
            return Manager.SetFocus(row, direction: direction);
        }

        public virtual bool Navigate(int direction)
        {
            if (direction != 1 && direction != -1) throw new ArgumentOutOfRangeException(nameof(direction));
            if (Manager == null) return false;
            var candidates = NavigationRows();
            int current = CurrentRow(candidates);
            int index = current >= 0 ? current + direction : direction == 1 ? 0 : candidates.Count - 1;
            bool wrapped = index < 0 || index >= candidates.Count;
            if (candidates.Count == 0 || (wrapped && !WrapAround)) return false;
            index = ((index % candidates.Count) + candidates.Count) % candidates.Count;
            bool result = MoveTo(candidates[index], direction: direction);
            if (wrapped && result) EmitNavigationWrap(direction);
            return result;
        }

        public virtual bool NavigateToFirst()
        {
            var first = NavigationRows().FirstOrDefault();
            return Manager != null && first != null && MoveTo(first, direction: 1);
        }

        public virtual bool NavigateToLast()
        {
            var last = NavigationRows().LastOrDefault();
            return Manager != null && last != null && MoveTo(last, direction: -1);
        }

        public virtual bool NavigatePage(int direction)
        {
            if (direction != 1 && direction != -1) throw new ArgumentOutOfRangeException(nameof(direction));
            if (Manager == null) return false;
            var candidates = NavigationRows();
            if (candidates.Count == 0) return false;
            int current = CurrentRow(candidates);
            int index = current >= 0
                ? Math.Max(0, Math.Min(candidates.Count - 1, current + direction * PageSize))
                : direction == 1 ? 0 : candidates.Count - 1;
            if (index == current) return false;
            return MoveTo(candidates[index], direction: direction);
        }

        public void BindNavigation(Key previousKey, Key nextKey)
        {
            Bind(new InputBinding
            {
                Id = "Previous", Key = previousKey, Description = "action.previous_item", Group = InputBindingGroups.Navigation,
                Action = e => { if (Manager?.TypeToFind.Navigate(this, -1) == true || Navigate(-1) || ConsumeNavigationAtBoundary) e.Prevent(); },
            });
            Bind(new InputBinding
            {
                Id = "Next", Key = nextKey, Description = "action.next_item", Group = InputBindingGroups.Navigation,
                Action = e => { if (Manager?.TypeToFind.Navigate(this, 1) == true || Navigate(1) || ConsumeNavigationAtBoundary) e.Prevent(); },
            });
        }

        internal void BindTabNavigation()
        {
            Bind(new InputBinding
            {
                Id = "NextControl", Key = Key.Tab, Description = "action.next_stop", Group = InputBindingGroups.Navigation,
                Action = e => { if (Navigate(1) || ConsumeNavigationAtBoundary) e.Prevent(); },
            });
            Bind(new InputBinding
            {
                Id = "PreviousControl", Key = Key.Tab, Shift = true, Description = "action.previous_stop", Group = InputBindingGroups.Navigation,
                Action = e => { if (Navigate(-1) || ConsumeNavigationAtBoundary) e.Prevent(); },
            });
        }

        public void BindListNavigation()
        {
            BindNavigation(Key.UpArrow, Key.DownArrow);
            BindEdgeNavigation();
        }

        protected void BindEdgeNavigation()
        {
            Bind(new InputBinding { Id = "First", Key = Key.Home, Description = "action.first_item", Group = InputBindingGroups.Navigation, Action = e => { if (NavigateToFirst()) e.Prevent(); } });
            Bind(new InputBinding { Id = "Last", Key = Key.End, Description = "action.last_item", Group = InputBindingGroups.Navigation, Action = e => { if (NavigateToLast()) e.Prevent(); } });
            Bind(new InputBinding { Id = "PagePrevious", Key = Key.PageUp, Description = "action.previous_page", Group = InputBindingGroups.Navigation, Action = e => { if (NavigatePage(-1)) e.Prevent(); } });
            Bind(new InputBinding { Id = "PageNext", Key = Key.PageDown, Description = "action.next_page", Group = InputBindingGroups.Navigation, Action = e => { if (NavigatePage(1)) e.Prevent(); } });
        }
    }

    /// <summary>Vertical list: Up/Down, Home/End, Page Up/Down; children speak "n of m".</summary>
    public class ListWidget : RowCollection
    {
        public ListWidget(string id = null, bool navigation = true) : base(id, navigation)
        {
            TypeToFindEnabled = true; SearchDepth = 2;
            Role = "list";
            ChildExpansion = ExpansionMode.Submenu;
            PositionChildren = true;
            if (navigation) BindListNavigation();
        }
    }

    /// <summary>List navigated with Left/Right.</summary>
    public class HorizontalList : ListWidget
    {
        public HorizontalList(string id = null, bool navigation = true) : base(id, navigation: false)
        {
            TypeToFindEnabled = false;
            Role = "horizontal_list";
            ChildExpansion = ExpansionMode.Inline;
            PositionChildren = false;
            if (navigation)
            {
                BindNavigation(Key.LeftArrow, Key.RightArrow);
                BindEdgeNavigation();
            }
        }
    }

    /// <summary>Group of controls navigated with Tab/Shift+Tab.</summary>
    public class Panel : Container
    {
        public Panel(string id = null, bool navigation = true) : base(id, navigation: false)
        {
            Role = "panel";
            ChildExpansion = ExpansionMode.Inline;
            if (navigation) BindTabNavigation();
        }

        public override Widget GetEntryChild(int direction)
        {
            var candidates = Candidates();
            if (direction == 1) return candidates.FirstOrDefault();
            if (direction == -1) return candidates.LastOrDefault();
            return GetDefaultChild();
        }
    }
}
