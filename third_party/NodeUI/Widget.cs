#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI
{
    /// <summary>Widgets that open or expand so a descendant can take focus (submenus, tree items).</summary>
    public interface IExpandable
    {
        bool Expanded { get; }
        bool SetExpanded(bool value, bool silent = false, bool announce = true);
        void ClearDescent();
        bool IsLeaf();
    }

    /// <summary>Widgets that take typed characters (edit boxes). Return true when the character was consumed.</summary>
    public interface ICharInputHandler
    {
        bool OnCharInput(string text);
    }

    /// <summary>Ancestors that speak a cell position for descendants (grids).</summary>
    public interface ICellPositionProvider
    {
        string GetCellPositionString(Widget widget);
    }

    /// <summary>
    /// A node of the accessible UI tree: identity, hierarchy, lifecycle, events, bindings and spoken metadata.
    /// Widgets are built detached, then mounted by adding a root to the <see cref="UIManager"/> or a child to
    /// a mounted widget.
    /// </summary>
    public partial class Widget : InputScope
    {
        private static readonly SpeechElement[] DefaultSpeechOrder =
        {
            SpeechElement.Label, SpeechElement.Role, SpeechElement.State,
            SpeechElement.Value, SpeechElement.Shortcut, SpeechElement.Description, SpeechElement.Position,
        };

        private static int _nextId;

        private readonly List<Widget> _children = new List<Widget>();
        private Dynamic<string> _label, _value, _description, _state;
        private Func<string> _descriptionOverride;
        private Dynamic<bool> _hidden, _enabled;
        private Dynamic<float> _layer;
        private string _role, _focusKey;
        private bool _focusable = true, _transparent, _stickyTop;

        private EventSource<FocusEvent> _focus;
        private EventSource<ActionEvent> _activation;
        private EventSource<ValueChangeEvent> _valueChange;
        private EventSource<ChildEvent> _childAdded, _childRemoved, _childReordered;
        private EventSource<PropertyChangedEvent> _propertyChanged;
        private EventSource<WidgetEvent> _mounted, _unmounted, _destroying, _destroyed;

        public Widget(string id = null)
        {
            Id = string.IsNullOrEmpty(id) ? $"{GetType().Name}:{++_nextId}" : id;
        }

        public string Id { get; }
        public Widget Parent { get; private set; }
        public IReadOnlyList<Widget> Children => _children;
        public UIManager Manager { get; internal set; }
        public SpeechSettings Speech { get; } = new SpeechSettings();

        /// <summary>Spoken element order; null uses Label, Role, State, Value, Description, Position.</summary>
        public SpeechElement[] SpeechOrder { get; set; }

        /// <summary>Children of this widget speak "n of m".</summary>
        public bool PositionChildren { get; set; }

        public Widget LastFocusedChild { get; internal set; }
        public string LastFocusedKey { get; internal set; }

        /// <summary>Roots only: controls underneath keep unfinished edits, open lists and searches while this has focus.</summary>
        internal bool PreservesPreviousFocus { get; set; }

        internal bool Unmounting;
        internal int MountRevision;
        internal int QueueOrder;

        public EventSource<FocusEvent> OnFocus => Source(ref _focus, "Focus");
        internal EventSource<FocusEvent> OnFocusSource => _focus;
        public EventSource<ActionEvent> OnActivation => Source(ref _activation, "Activation");
        public EventSource<ValueChangeEvent> OnValueChange => Source(ref _valueChange, "ValueChange");
        public EventSource<ChildEvent> OnChildAdded => Source(ref _childAdded, "ChildAdded");
        public EventSource<ChildEvent> OnChildRemoved => Source(ref _childRemoved, "ChildRemoved");
        public EventSource<ChildEvent> OnChildReordered => Source(ref _childReordered, "ChildReordered");
        public EventSource<PropertyChangedEvent> OnPropertyChanged => Source(ref _propertyChanged, "PropertyChanged");
        public EventSource<WidgetEvent> OnMounted => Source(ref _mounted, "Mounted");
        public EventSource<WidgetEvent> OnUnmounted => Source(ref _unmounted, "Unmounted");
        public EventSource<WidgetEvent> OnDestroying => Source(ref _destroying, "Destroying");
        public EventSource<WidgetEvent> OnDestroyed => Source(ref _destroyed, "Destroyed");

        protected bool HasActivationSubscribers => Activated != null || Activating != null || (_activation != null && _activation.HasSubscribers);

        public override bool IsMounted => Manager != null;
        public override string DebugName => Id;

        protected override bool AllowAfterDestroy(IEventSource source) => source == _destroyed;

        // Properties. Setting one emits PropertyChanged and refreshes state; the Set* methods can also announce.

        public Dynamic<string> Label { get => _label; set => SetProperty(ref _label, value, nameof(Label)); }
        public Dynamic<string> Value { get => _value; set => SetProperty(ref _value, value, nameof(Value)); }
        public Dynamic<string> Description { get => _description; set => SetProperty(ref _description, value, nameof(Description)); }
        /// <summary>Optional live description renderer. Returning null uses the ordinary Description.</summary>
        public Func<string> DescriptionOverride { get => _descriptionOverride; set => SetProperty(ref _descriptionOverride, value, nameof(DescriptionOverride)); }
        /// <summary>Additional text for the focused widget's Interface review buffer.</summary>
        internal Func<string[]> ReviewDetails { get; set; }
        public Dynamic<string> State { get => _state; set => SetProperty(ref _state, value, nameof(State)); }

        /// <summary>Role name, spoken through the "role.&lt;name&gt;" locale key when one exists.</summary>
        public string Role { get => _role; set => SetProperty(ref _role, value, nameof(Role)); }

        public Dynamic<bool> Hidden { get => _hidden; set => SetProperty(ref _hidden, value, nameof(Hidden)); }
        public Dynamic<bool> Enabled { get => _enabled; set => SetProperty(ref _enabled, value, nameof(Enabled)); }
        public bool Focusable { get => _focusable; set => SetProperty(ref _focusable, value, nameof(Focusable)); }

        /// <summary>Stable key for focus restoration across rebuilds; defaults to the Id.</summary>
        public string FocusKey { get => _focusKey; set => SetProperty(ref _focusKey, value, nameof(FocusKey)); }

        /// <summary>Skipped when announcing a focus path.</summary>
        public bool Transparent { get => _transparent; set => SetProperty(ref _transparent, value, nameof(Transparent)); }

        /// <summary>Root ordering: higher layers sit on top of the queue and take focus.</summary>
        public Dynamic<float> Layer { get => _layer; set => SetProperty(ref _layer, value, nameof(Layer)); }

        /// <summary>Among roots of the same layer, sticky ones sort first.</summary>
        public bool StickyTop { get => _stickyTop; set => SetProperty(ref _stickyTop, value, nameof(StickyTop)); }

        public string EffectiveFocusKey => _focusKey ?? Id;

        /// <summary>
        /// Played when focus enters this widget. Per focus change only the deepest newly entered widget with a
        /// sound plays, so a dialog's sound doesn't stack with its first button's.
        /// </summary>
        public Action FocusSound { get; private set; }

        public void SetFocusSound(Action sound) => FocusSound = sound;

        public void SetLabel(Dynamic<string> value, bool announce) => SetProperty(ref _label, value, nameof(Label), announce);
        public void SetValueText(Dynamic<string> value, bool announce) => SetProperty(ref _value, value, nameof(Value), announce);
        public void SetDescription(Dynamic<string> value, bool announce) => SetProperty(ref _description, value, nameof(Description), announce);
        public void SetState(Dynamic<string> value, bool announce) => SetProperty(ref _state, value, nameof(State), announce);

        private void SetProperty<T>(ref T field, T value, string name, bool announce = false)
        {
            CheckAlive();
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            Emit(_propertyChanged, new PropertyChangedEvent { Property = name });
            Refresh();
            if (Parent == null && (name == nameof(Hidden) || name == nameof(Focusable)
                || name == nameof(Layer) || name == nameof(StickyTop))) Manager?.RootStateChanged(this);
            if (announce && HasFocus) Announce();
        }

        // Hierarchy.

        public Widget Root
        {
            get
            {
                var widget = this;
                while (widget.Parent != null) widget = widget.Parent;
                return widget;
            }
        }

        public bool IsDescendantOf(Widget ancestor)
        {
            for (var widget = Parent; widget != null; widget = widget.Parent)
                if (widget == ancestor) return true;
            return false;
        }

        public bool Contains(Widget widget) => widget != null && (widget == this || widget.IsDescendantOf(this));

        public int GetChildIndex(Widget child) => _children.IndexOf(child);
        public int IndexInParent => Parent?.GetChildIndex(this) ?? -1;

        public Widget GetChildById(string id, bool recursive = false)
        {
            foreach (var child in _children)
            {
                if (child.Id == id) return child;
                if (recursive)
                {
                    var found = child.GetChildById(id, true);
                    if (found != null) return found;
                }
            }
            return null;
        }

        /// <summary>Depth-first search including this widget.</summary>
        public Widget Find(Func<Widget, bool> predicate)
        {
            if (predicate(this)) return this;
            foreach (var child in _children)
            {
                var found = child.Find(predicate);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>This widget and all descendants, depth first.</summary>
        public IEnumerable<Widget> Walk()
        {
            yield return this;
            foreach (var child in _children.ToArray())
                foreach (var node in child.Walk())
                    yield return node;
        }

        public List<Widget> GetChildren() => new List<Widget>(_children);
        public List<Widget> GetVisibleChildren() => _children.Where(c => !c.IsHidden()).ToList();

        /// <summary>One-based position among visible siblings, or 0 when hidden or a root.</summary>
        public (int Index, int Total) GetVisiblePosition()
        {
            if (Parent == null) return (0, 0);
            var siblings = Parent.GetVisibleChildren();
            return (siblings.IndexOf(this) + 1, siblings.Count);
        }

        public Widget GetFocusedChild()
        {
            if (Manager != null)
            {
                var path = Manager.CurrentPath;
                for (int i = 0; i < path.Count - 1; i++)
                    if (path[i] == this) return path[i + 1];
            }
            var last = LastFocusedChild;
            return last != null && last.Parent == this && !last.IsHidden() ? last : null;
        }

        public bool IsFocused => Manager != null && Manager.FocusedWidget == this;
        public bool HasFocus => Manager != null && Contains(Manager.FocusedWidget);

        private InputBinding _quickNav;
        private Widget _quickNavScope;

        private EventSource<ActionEvent> _quickNavEvent;
        public EventSource<ActionEvent> OnQuickNav => Source(ref _quickNavEvent, "QuickNav");

        protected virtual string QuickNavHelp => "input.jump";
        protected virtual bool CanQuickNav(bool exact) => exact ? Focusable : Manager.FocusTarget(this, 0) != null;
        protected virtual bool PerformQuickNav(InputEvent input, bool exact) => Manager.SetFocus(this, exact: exact);

        /// <summary>Register an Alt shortcut after parenting. Prevent the Before event to replace the default action.</summary>
        public void QuickNav(Key key, Widget scope = null, bool exact = false, Func<string> label = null)
        {
            CheckAlive();
            scope = scope ?? Parent;
            if (scope == null || !IsDescendantOf(scope))
                throw new ArgumentException("Quick Nav requires an ancestor scope.", nameof(scope));
            if (key == Key.None) throw new ArgumentException(nameof(key));
            ClearQuickNav();
            bool Visible() => Manager != null && Manager.ActiveRoot == Root && !IsHidden();
            bool Available() => Visible() && CanQuickNav(exact);
            _quickNavScope = scope;
            _quickNav = new InputBinding
            {
                Id = "QuickNav." + key, Key = key, Alt = true, AllowRepeat = false,
                When = e => Visible(), Available = Available,
                HelpText = () => Host.T(QuickNavHelp, ("label", label?.Invoke() ?? GetLabel())),
                Action = e =>
                {
                    e.Prevent();
                    if (!Available()) return;
                    var request = Emit(_quickNavEvent, new ActionEvent { When = EventWhen.Before, Input = e });
                    if (request.Prevented || !Available()) return;
                    if (PerformQuickNav(e, exact) && IsMounted && _quickNavEvent != null)
                        Complete(_quickNavEvent, new ActionEvent { When = EventWhen.After, Input = e });
                },
            };
            if (IsMounted) BindQuickNav();
        }

        private void BindQuickNav()
        {
            if (_quickNav == null) return;
            var scope = _quickNavScope;
            var binding = _quickNav;
            if (!IsDescendantOf(scope)) { ClearQuickNav(); return; }
            if (scope.GetBinding(binding.Id) == binding) return;
            if (scope.GetBinding(binding.Id) != null)
            {
                Host.LogWarning($"Duplicate {binding.Id} on {scope.Id} for {Id}");
                ClearQuickNav();
                return;
            }
            scope.Bind(binding);
        }

        private void UnbindQuickNav()
        {
            if (_quickNav != null && _quickNavScope.GetBinding(_quickNav.Id) == _quickNav)
                _quickNavScope.Unbind(_quickNav.Id);
        }

        public void ClearQuickNav()
        {
            UnbindQuickNav();
            _quickNav = null;
            _quickNavScope = null;
        }

        public bool Focus(bool announce = true) => Manager != null && Manager.SetFocus(this, announce);

        // Tree mutation. Whole detached trees are validated before an attached hierarchy changes.

        internal static Dictionary<string, Widget> ValidateTree(Widget root, IReadOnlyDictionary<string, Widget> occupied,
            HashSet<Widget> excluding = null, Dictionary<string, Widget> incoming = null)
        {
            var ids = incoming ?? new Dictionary<string, Widget>();
            void Visit(Widget node, Widget parent)
            {
                if (node.Destroyed || node.Destroying || node.Unmounting)
                    throw new InvalidOperationException($"Cannot attach destroyed widget {node.Id}");
                if (node.Manager != null || node.Parent != parent)
                    throw new InvalidOperationException($"Widget {node.Id} is already attached");
                if (ids.ContainsKey(node.Id) || (occupied != null && occupied.TryGetValue(node.Id, out var existing)
                    && (excluding == null || !excluding.Contains(existing))))
                    throw new InvalidOperationException($"Duplicate widget ID: {node.Id}");
                ids[node.Id] = node;
                foreach (var child in node._children) Visit(child, node);
            }
            Visit(root, null);
            return ids;
        }

        // Mounted widgets use the manager's live registry. A detached root keeps its own registry
        // until mounting; additions/removals maintain it without rescanning the growing tree.
        private Dictionary<string, Widget> _detachedIds;

        internal void ClearDetachedIds() => _detachedIds = null;

        private IReadOnlyDictionary<string, Widget> OccupiedIds()
        {
            if (Manager != null) return Manager.WidgetsById;
            var root = Root;
            return root._detachedIds ?? (root._detachedIds = root.Walk().ToDictionary(node => node.Id));
        }

        private Dictionary<string, Widget> CheckChild(Widget child)
        {
            CheckAlive();
            if (child == this || IsDescendantOf(child)) throw new InvalidOperationException("Cyclic widget tree");
            return ValidateTree(child, OccupiedIds());
        }

        /// <summary>Runs inside a manager batch when mounted, so focus repair and speech coalesce.</summary>
        private void Mutate(Action action, bool announce = true)
        {
            if (Manager != null) Manager.Batch(action, announce);
            else action();
        }

        public T AddChild<T>(T child, int index = -1) where T : Widget
        {
            var incoming = CheckChild(child);
            BindBranch();
            if (index < 0) index = _children.Count;
            if (index > _children.Count) throw new ArgumentOutOfRangeException(nameof(index));
            var manager = Manager;
            var detached = manager == null ? Root._detachedIds : null;
            Mutate(() =>
            {
                _children.Insert(index, child);
                child.Parent = this;
                child.ClearDetachedIds();
                if (detached != null)
                    foreach (var pair in incoming) detached.Add(pair.Key, pair.Value);
                manager?.Attach(child);
                Emit(_childAdded, new ChildEvent { Child = child, Index = index });
                manager?.Changed(ChangeKind.Children, this);
            });
            return child;
        }

        public void AddChildren(IEnumerable<Widget> children)
        {
            var list = children.ToList();
            // Validate the combined result first, so a bad later child cannot half-attach.
            var occupied = OccupiedIds();
            var incoming = new Dictionary<string, Widget>();
            foreach (var child in list)
                ValidateTree(child, occupied, incoming: incoming);
            Mutate(() =>
            {
                foreach (var child in list) AddChild(child);
            });
        }

        public Widget RemoveChild(string id, bool destroy = false) => RemoveChild(GetChildById(id), destroy);

        public Widget RemoveChild(Widget child, bool destroy = false)
        {
            int index = child == null ? -1 : _children.IndexOf(child);
            if (index < 0) return null;
            var manager = Manager;
            var detached = manager == null ? Root._detachedIds : null;
            Mutate(() =>
            {
                _children.RemoveAt(index);
                if (detached != null)
                    foreach (var node in child.Walk()) detached.Remove(node.Id);
                manager?.Detach(child);
                child.Parent = null;
                child.ClearDetachedIds();
                Emit(_childRemoved, new ChildEvent { Child = child, Index = index });
                manager?.Changed(ChangeKind.Children, this);
                if (destroy) child.Destroy();
            });
            return child;
        }

        public bool ReorderChild(Widget child, int index)
        {
            if (index < 0 || index >= _children.Count) throw new ArgumentOutOfRangeException(nameof(index));
            int oldIndex = _children.IndexOf(child);
            if (oldIndex < 0) return false;
            _children.RemoveAt(oldIndex);
            _children.Insert(index, child);
            Emit(_childReordered, new ChildEvent { Child = child, OldIndex = oldIndex, Index = index });
            Manager?.Changed(ChangeKind.Children, this);
            return true;
        }

        public Widget RemoveFromParent(bool destroy = false)
        {
            if (Parent != null) return Parent.RemoveChild(this, destroy);
            return Manager?.Remove(Id, destroy);
        }

        public void ClearChildren(bool destroy = true)
        {
            Mutate(() =>
            {
                foreach (var child in GetChildren()) RemoveChild(child, destroy);
            });
        }

        /// <summary>Swaps the children, keeping focus on the equivalent widget (by focus key, then position).</summary>
        /// <remarks>
        /// By default an equivalent (matching key) restore is silent and a move to a different control is announced.
        /// Pass false for background refreshes the player is not meant to notice; true always announces a move.
        /// </remarks>
        public void ReplaceChildren(IEnumerable<Widget> children, bool destroy = true, bool? announce = null)
            => ReplacePage(children, null, destroy, announce);

        internal void ReplacePage(IEnumerable<Widget> children, Widget landing, bool destroy = true, bool? announce = null)
        {
            var list = children.ToList();
            var oldNodes = new HashSet<Widget>(_children.SelectMany(c => c.Walk()));
            var occupied = OccupiedIds();
            var incoming = new Dictionary<string, Widget>();
            foreach (var child in list)
                ValidateTree(child, occupied, oldNodes, incoming);
            var manager = Manager;
            var capture = manager?.CaptureFocus(this);
            // Remembered descent is keyed, so it survives the rebuild: an equivalent replacement
            // re-enters where the player left it, even when focus is elsewhere.
            var remembered = new Dictionary<string, string>();
            foreach (var node in oldNodes)
                if (node.LastFocusedKey != null) remembered[node.EffectiveFocusKey] = node.LastFocusedKey;
            Mutate(() =>
            {
                ClearChildren(destroy);
                AddChildren(list);
                foreach (var node in list.SelectMany(c => c.Walk()))
                    if (node.LastFocusedKey == null && remembered.TryGetValue(node.EffectiveFocusKey, out var key))
                        node.LastFocusedKey = key;
                if (landing != null) manager.SetFocus(landing);
                else if (capture != null) manager.RestoreFocus(this, capture, announce);
            }, announce ?? true);
        }

        // Events and lifecycle.

        internal T EmitEvent<T>(EventSource<T> source, T payload) where T : WidgetEvent => Emit(source, payload);

        /// <summary>Emits the event at the end of the next frame, if this widget is still mounted the same way.</summary>
        protected internal void Complete<T>(EventSource<T> source, T payload, Action callback = null) where T : WidgetEvent
        {
            if (ReferenceEquals(source, _activation) || ReferenceEquals(source, _valueChange))
                Manager?.TypeToFind.ClearForAction();
            DeferCompletion(() =>
            {
                Emit(source, payload);
                if (callback != null && !Destroyed) callback();
            });
        }

        protected void DeferCompletion(Action callback)
        {
            if (Manager != null) Manager.Defer(this, callback);
            else if (!Destroyed) callback();
        }

        internal void NotifyMounted()
        {
            BindQuickNav();
            Emit(_mounted, new WidgetEvent());
        }

        internal void NotifyUnmounted()
        {
            if (this is Widgets.RowCollection rows) rows.CancelPageRequest();
            UnbindQuickNav();
            Emit(_unmounted, new WidgetEvent());
        }

        public void Destroy()
        {
            if (Destroyed || Destroying) return;
            Destroying = true;
            Mutate(() =>
            {
                RemoveFromParent();
                Emit(_destroying, new WidgetEvent());
                ClearChildren(true);
                ReleaseResources(true);
                ReleaseResources(false);
                ClearBindings();
                Destroyed = true;
                Destroying = false;
                Emit(_destroyed, new WidgetEvent());
                ClearEvents();
                ReleaseHandlers();
            });
        }

        // State.

        public bool IsLocallyHidden() => Destroyed || Destroying || _hidden.Get(false);

        public bool IsHidden()
        {
            if (IsLocallyHidden()) return true;
            return Parent != null && (Parent.IsHidden() || !Parent.IsChildVisible(this));
        }

        public virtual bool IsChildVisible(Widget child) => EffectiveExpansion == ExpansionMode.None || Expanded;
        public virtual Widget GetDefaultChild() => null;

        /// <summary>Child to descend into when focus enters moving in <paramref name="direction"/> (1, -1, or 0).</summary>
        public virtual Widget GetEntryChild(int direction) => GetDefaultChild();

        /// <summary>Called when focus is moved to a descendant that this widget currently hides.</summary>
        protected internal virtual void OpenForDescendantFocus() { }

        public override bool IsEnabled()
        {
            if (Destroyed || Destroying || !_enabled.Get(true)) return false;
            return Parent == null || Parent.IsEnabled();
        }

        public float GetLayer()
        {
            float layer = _layer.Get(0f);
            if (float.IsNaN(layer)) throw new InvalidOperationException($"Layer of {Id} resolved to NaN");
            return layer;
        }

        /// <summary>Notifies a content change. Predicates are evaluated by focus/input, never cached here.</summary>
        public void Refresh() => Manager?.Changed(ChangeKind.State, this);

        // Speech.

        public virtual string GetLabel() => _label.Get() ?? "";
        public virtual string GetValue() => _value.Get() ?? "";
        public virtual string GetDescription() => _descriptionOverride?.Invoke() ?? _description.Get() ?? "";

        protected void Deliver(string text)
        {
            if (Manager != null) Manager.Announce(text);
            else Host.Say(text);
        }

        internal bool IsCollectionSelected()
        {
            for (var p = Parent; p != null; p = p.Parent)
                if (p is Widgets.CollectionContainer collection && collection.SelectedRow(this)) return true;
            return false;
        }

        public virtual string GetState()
        {
            var state = _state.Get() ?? "";
            if (CheckedState is CheckState check)
                state = Join(state, Host.T(check == CheckState.Mixed ? "value.mixed" :
                    check == CheckState.Checked ? "value.checked" : "value.unchecked"));
            if (ExpandedState is bool open) state = Join(state, ExpansionText(open));
            if (Selected.Get() || IsCollectionSelected()) state = Join(state, Host.T("state.selected"));
            if (Busy.Get()) state = Join(state, Host.T("state.busy"));
            if (Required.Get()) state = Join(state, Host.T("state.required"));
            if (ValidationError.IsSet) state = Join(state, ValidationError.Get());
            if (!IsEnabled()) state = Join(Host.T("state.disabled"), state);
            return state;
        }

        public (int Index, int Total)? SearchPosition => Manager?.TypeToFind.Position(this);

        public virtual string GetPositionString()
        {
            var result = SearchPosition;
            if (result.HasValue)
                return Host.T("position", ("index", result.Value.Index), ("total", result.Value.Total));
            for (var ancestor = Parent; ancestor != null; ancestor = ancestor.Parent)
            {
                if (!(ancestor is ICellPositionProvider provider)) continue;
                var position = provider.GetCellPositionString(this);
                if (position != "") return position;
            }
            if (Parent != null && Parent.PositionChildren)
            {
                if (Parent is Widgets.RowCollection rows && rows.HasPageSource) return rows.SourcePosition(this);
                var (index, total) = GetVisiblePosition();
                if (index > 0) return Host.T("position", ("index", index), ("total", total));
            }
            return "";
        }

        public virtual SpeechInfo GetInfo()
        {
            var label = GetLabel();
            var value = GetValue();
            var description = GetDescription();
            if (description == label || description == value) description = "";
            var roleKey = string.IsNullOrEmpty(_role) ? null : "role." + _role;
            return new SpeechInfo
            {
                Label = label,
                Role = roleKey != null && Host.Has(roleKey) ? Host.T(roleKey) : "",
                Shortcut = _quickNav != null && _quickNavScope.GetBinding(_quickNav.Id) == _quickNav
                    ? UIManager.ChordText(_quickNav) : "",
                Value = value,
                Description = description,
                State = GetState(),
                Position = GetPositionString(),
            };
        }

        public virtual IReadOnlyList<SpeechElement> GetSpeechOrder() => SpeechOrder ?? DefaultSpeechOrder;

        public virtual string BuildSpeech(IReadOnlyList<SpeechElement> elements = null)
        {
            var info = GetInfo();
            var parts = new List<string>();
            var order = elements != null && elements.Count > 0 ? elements : GetSpeechOrder();
            foreach (var element in order)
            {
                if (!Speech.Speaks(element) || (Manager != null && !Manager.Speech.Speaks(element)) || !Host.Allows(element, Role)) continue;
                var text = info.Get(element);
                if (!string.IsNullOrEmpty(text)) parts.Add(text);
            }
            return string.Join("\n", parts);
        }

        public string Describe() => BuildSpeech();

        public bool Announce(IReadOnlyList<SpeechElement> elements = null)
        {
            var speech = BuildSpeech(elements);
            if (speech == "") return false;
            Deliver(speech);
            return true;
        }

        public bool Announce(SpeechElement element) => Announce(new[] { element });

        protected static string Join(string first, string second)
        {
            if (string.IsNullOrEmpty(second)) return first ?? "";
            if (string.IsNullOrEmpty(first)) return second;
            return first + "\n" + second;
        }

        public override string ToString() => $"{GetType().Name}({Id})";
    }
}
