#nullable disable warnings
using System.Collections.Generic;

namespace NodeUI.Widgets
{
    public class TabPage : Panel
    {
        public TabPage(string id = null) : base(id)
        {
            Role = "tab_page";
            WrapAround = false;
            Speech.Position = false;
        }
    }

    public sealed class SelectionChangedEvent : WidgetEvent
    {
        public int OldIndex;
        public int Index;
        public Widget Page;
    }

    /// <summary>
    /// A strip of tabs above the active page. Tab moves from the strip into the page and Shift+Tab back;
    /// Ctrl+Tab and Ctrl+Shift+Tab switch pages from anywhere inside.
    /// </summary>
    public class TabControl : Panel
    {
        private readonly List<(Widget Page, Tab Tab)> _pages = new List<(Widget, Tab)>();
        private EventSource<SelectionChangedEvent> _selectionChanged;

        public TabControl(string id = null) : base(id)
        {
            Role = "tab_control";
            Transparent = true;
            TabStrip = AddChild(new HorizontalList(Id + ":tabs")
            {
                Label = new Dynamic<string>(() => Host.T("tab_strip")),
                WrapAround = true,
                PositionChildren = true,
            });
            TabStrip.Speech.Role = false;
            TabStrip.Speech.Position = false;
            Listen(OnChildRemoved, e =>
            {
                int index = _pages.FindIndex(p => p.Page == e.Child);
                if (index >= 0) ForgetPage(index);
            });
            Bind(new InputBinding
            {
                Id = "NextControl", Key = Key.Tab, Description = "action.next_stop", Group = InputBindingGroups.Navigation,
                Action = e =>
                {
                    var page = ActivePage;
                    if (TabStrip.HasFocus && page != null && Manager.SetFocus(page, direction: 1)) e.Prevent();
                },
            });
            Bind(new InputBinding
            {
                Id = "PreviousControl", Key = Key.Tab, Shift = true, Description = "action.previous_stop", Group = InputBindingGroups.Navigation,
                Action = e =>
                {
                    var page = ActivePage;
                    if (page != null && page.HasFocus && Manager.SetFocus(_pages[ActiveIndex].Tab)) e.Prevent();
                },
            });
            var digits = new[] { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5,
                Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0 };
            for (int i = 0; i < digits.Length; i++)
            {
                int index = i;
                bool Present() => index < PageCount && !GetTab(index).IsHidden();
                Bind(new InputBinding
                {
                    Id = "SelectPage." + index, Key = digits[index], Ctrl = true, AllowRepeat = false,
                    Group = InputBindingGroups.Navigation, When = e => Present(),
                    Available = () => Present() && GetTab(index).IsEnabled(),
                    HelpText = () => Host.T("input.select_tab", ("label", GetTab(index).GetLabel())),
                    Action = e => { e.Prevent(); if (index != ActiveIndex) SetActivePage(index); },
                });
            }
            Bind(new InputBinding { Id = "NextPage", Key = Key.Tab, Ctrl = true, Description = "action.next_tab", Available = CanChangePage, PassThrough = true, Action = e => { if (ChangePage(1)) e.Prevent(); } });
            Bind(new InputBinding { Id = "PreviousPage", Key = Key.Tab, Ctrl = true, Shift = true, Description = "action.previous_tab", Available = CanChangePage, PassThrough = true, Action = e => { if (ChangePage(-1)) e.Prevent(); } });
        }

        internal bool CanChangePage() => _pages.Exists(p => p.Page != ActivePage && !p.Page.IsLocallyHidden() && p.Tab.IsEnabled());

        public HorizontalList TabStrip { get; }

        /// <summary>Index of the active page, or -1 without pages.</summary>
        public int ActiveIndex { get; private set; } = -1;

        /// <summary>Land on the tab strip, rather than the active page, when focus first enters.</summary>
        private bool? _focusTabStripOnFirstEntry;
        public bool FocusTabStripOnFirstEntry { get => _focusTabStripOnFirstEntry ?? Host.FocusTabs() ?? false; set => _focusTabStripOnFirstEntry = value; }

        public EventSource<SelectionChangedEvent> OnSelectionChanged => Source(ref _selectionChanged, "SelectionChanged");

        public int PageCount => _pages.Count;
        public Widget ActivePage => ActiveIndex >= 0 && ActiveIndex < _pages.Count ? _pages[ActiveIndex].Page : null;
        public Widget GetPage(int index) => index >= 0 && index < _pages.Count ? _pages[index].Page : null;
        public Widget GetPageById(string id) => _pages.Find(p => p.Page.Id == id).Page;
        /// <summary>The page's tab; set its Enabled to lock selection of that page.</summary>
        public Tab GetTab(int index) => _pages[index].Tab;

        public int GetPageIndex(Widget page) => _pages.FindIndex(p => p.Page == page);

        public override bool IsChildVisible(Widget child) => child == TabStrip || child == ActivePage;

        public TabPage AddPage(Dynamic<string> label) =>
            AddPage(new TabPage($"{Id}:page:{_pages.Count + 1}") { Label = label });

        public T AddPage<T>(T page, Dynamic<string> label = default) where T : Widget
        {
            if (page.Parent != null || page.Manager != null) throw new System.InvalidOperationException("Tab page already attached");
            if (page is Container container) container.WrapAround = false;
            var tab = new Tab($"{Id}:tab:{page.Id}")
            {
                Label = label.IsSet ? label : page.Label,
                FocusKey = page.EffectiveFocusKey + ":tab",
                Hidden = new Dynamic<bool>(() => page.IsLocallyHidden()),
                Enabled = new Dynamic<bool>(() => page.IsEnabled()),
            };
            void Add()
            {
                _pages.Add((page, tab));
                if (ActiveIndex < 0) ActiveIndex = 0;
                TabStrip.AddChild(tab);
                AddChild(page);
                tab.Listen(tab.OnFocus, e =>
                {
                    if (e.When == EventWhen.Before && e.Direction == FocusDirection.Enter) SetActivePage(GetPageIndex(page), focus: false);
                });
            }
            if (Manager != null) Manager.Batch(Add);
            else Add();
            return page;
        }

        private void ForgetPage(int index)
        {
            var tab = _pages[index].Tab;
            _pages.RemoveAt(index);
            if (index < ActiveIndex) ActiveIndex--;
            ActiveIndex = _pages.Count == 0 ? -1 : System.Math.Max(0, System.Math.Min(_pages.Count - 1, ActiveIndex));
            TabStrip.RemoveChild(tab, destroy: true);
        }

        public Widget RemovePage(int index, bool destroy = false)
        {
            if (index < 0 || index >= _pages.Count) return null;
            var page = _pages[index].Page;
            void Remove()
            {
                ForgetPage(index);
                RemoveChild(page, destroy);
            }
            if (Manager != null) Manager.Batch(Remove);
            else Remove();
            return page;
        }

        public bool SetActivePage(int index, bool focus = true)
        {
            if (index < 0 || index >= _pages.Count) return false;
            var (page, tab) = _pages[index];
            if (page.IsLocallyHidden() || !tab.IsEnabled()) return false;
            int old = ActiveIndex;
            if (old != index && (!Route("Selection", true, page) || index >= _pages.Count || _pages[index].Page != page)) return false;
            ActiveIndex = index;
            TabStrip.LastFocusedChild = tab;
            TabStrip.LastFocusedKey = tab.EffectiveFocusKey;
            if (old != index) Route("Selection", false, page);
            if (old != index) Emit(_selectionChanged, new SelectionChangedEvent { OldIndex = old, Index = index, Page = page });
            if (Manager != null)
            {
                if (focus && HasFocus) Manager.SetFocus(TabStrip.HasFocus ? tab : page);
                Manager.Changed(ChangeKind.State, this);
            }
            return true;
        }

        public bool SetActivePageById(string id, bool focus = true)
        {
            var page = GetPageById(id);
            return page != null && SetActivePage(GetPageIndex(page), focus);
        }

        public bool ChangePage(int direction)
        {
            if (_pages.Count == 0) return false;
            int index = ActiveIndex;
            bool wrapped = false;
            for (int i = 0; i < _pages.Count; i++)
            {
                index += direction;
                if (index < 0 || index >= _pages.Count)
                {
                    if (!WrapAround) return false;
                    index = (index + _pages.Count) % _pages.Count;
                    wrapped = true;
                }
                if (index == ActiveIndex) return false;
                if (!SetActivePage(index)) continue;
                if (wrapped) EmitNavigationWrap(direction);
                return true;
            }
            return false;
        }

        public bool NextPage() => ChangePage(1);
        public bool PreviousPage() => ChangePage(-1);

        public override Widget GetDefaultChild()
        {
            if (!FocusTabStripOnFirstEntry) return ActivePage ?? TabStrip;
            return base.GetDefaultChild();
        }

        public override Widget GetEntryChild(int direction)
        {
            if (direction == 1) return TabStrip;
            if (direction == -1) return ActivePage ?? TabStrip;
            return GetDefaultChild();
        }
    }
}
