#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodeUI
{
    /// <summary>
    /// Owns the accessible UI: a queue of root widgets ordered by layer, the focus path from the top root to the
    /// focused leaf, input dispatch along that path, and focus announcements.
    ///
    /// Mutations run in <see cref="Batch"/>: changes are collected, then the queue is re-sorted, invalid focus is
    /// repaired and change events fire once. Focus announcements and After events are deferred to the end of the
    /// next frame (<see cref="EndTick"/>), so code reacting to a change can still adjust the tree first.
    /// </summary>
    public sealed partial class UIManager : InputScope, IDisposable
    {
        private sealed class Completion
        {
            public Widget Widget;
            public Widget Root;
            public UIManager Manager;
            public int MountRevision;
            public int Generation;
            public int Tick;
            public Action Callback;
        }

        private sealed class FocusAnnouncement
        {
            public int Revision;
            public Widget Root;
            public string Key;
            public int Divergence;
            public int Tick;
        }

        private sealed class PendingFocusRequest
        {
            public Widget Widget;
            public bool Announce;
            public int Direction;
            public bool Exact;
        }

        /// <summary>Remembered focus inside a root, for <see cref="RestoreFocus"/>.</summary>
        public sealed class FocusCapture
        {
            internal Widget Root;
            internal List<(string Key, int Index)> Chain;
            internal string Key;
        }

        private const int MaxPasses = 32;

        private readonly List<Widget> _queue = new List<Widget>();
        private readonly List<InputBinding> _gestures = new List<InputBinding>();
        private readonly Dictionary<string, Widget> _widgetsById = new Dictionary<string, Widget>();
        private List<Widget> _currentPath = new List<Widget>();
        private List<Change> _changes = new List<Change>();
        private List<Completion> _completions = new List<Completion>();
        private FocusAnnouncement _focusAnnouncement;
        private PendingFocusRequest _pendingFocus;
        private Widget _topRoot;
        private int _nextQueueOrder;
        private int _batchDepth;
        private bool? _batchAnnounce;
        private List<Widget> _batchInitialPath;
        private bool _pendingAnnouncement;
        private bool _finishingBatch;
        private bool _flushing;
        private bool _applyingFocus;
        private int _focusRevision;
        private int _completionTick;
        private int _completionGeneration;
        private bool _enterKeyIsDown;
        private Widget _enterKeyDownOwner;
        private IDisposable _inputSubscription, _resetSubscription, _charSubscription;

        private EventSource<ChangesEvent> _queueChanged, _changed;
        private EventSource<FocusChangedEvent> _focusChanged;
        private EventSource<WidgetEvent> _started, _stopped, _destroyedEvent;

        public static UIManager Instance { get; private set; }

        public Action<string> Output { get; set; } = Host.Say;
        public event Action<string> Announced;
        public void Announce(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            Output(text);
            Announced?.Invoke(text);
        }

        public UIManager()
        {
            Instance = this;
            BindGesture(new InputBinding { Id = "UI.ReadPath", Key = Key.F2, Shift = true,
                Phase = InputPhase.Press, AllowRepeat = false, Description = "input.read_focus_path",
                Action = e => { e.Prevent(); ReadPath(); } });
            TypeToFind = new TypeToFind(this);
            Bind(new InputBinding { Id = "Search.Clear", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "modsettings.search_clear", When = e => TypeToFind.HasQuery,
                Action = e => { TypeToFind.ClearActive(); e.Prevent(); } });
            Bind(new InputBinding { Id = "Search.Backspace", Key = Key.Backspace, Phase = InputPhase.Press,
                Description = "modsettings.search_backspace", When = e => TypeToFind.HasQuery,
                Action = e => { TypeToFind.BackspaceActive(); e.Prevent(); } });
        }

        public bool Running { get; private set; }
        public SpeechSettings Speech { get; } = new SpeechSettings();
        internal TypeToFind TypeToFind { get; }
        public IDisposable Attachment { get; private set; }

        /// <summary>While set, focus captures prefer this key; used so a control that rebuilds its own screen keeps focus.</summary>
        public string FocusRestoreKeyOverride { get; set; }

        public EventSource<ChangesEvent> OnQueueChanged => Source(ref _queueChanged, "QueueChanged");
        public EventSource<ChangesEvent> OnChanged => Source(ref _changed, "Changed");
        public EventSource<FocusChangedEvent> OnFocusChanged => Source(ref _focusChanged, "FocusChanged");
        public EventSource<WidgetEvent> OnStarted => Source(ref _started, "Started");
        public EventSource<WidgetEvent> OnStopped => Source(ref _stopped, "Stopped");
        public EventSource<WidgetEvent> OnDestroyed => Source(ref _destroyedEvent, "Destroyed");

        public override bool IsEnabled() => !Destroyed && !Destroying;
        public override bool IsMounted => Running;
        public override string DebugName => "UIManager";

        protected override bool AllowAfterDestroy(IEventSource source) => source == _destroyedEvent;

        public IReadOnlyDictionary<string, Widget> WidgetsById => _widgetsById;
        public IReadOnlyList<Widget> CurrentPath => _currentPath;
        public Widget FocusedWidget => _currentPath.Count > 0 ? _currentPath[_currentPath.Count - 1] : null;
        public Widget ActiveRoot => _currentPath.Count > 0 ? _currentPath[0] : null;
        public List<Widget> GetQueue() => new List<Widget>(_queue);
        public bool IsEmpty => _queue.Count == 0;

        public Widget Get(string id) => id != null && _widgetsById.TryGetValue(id, out var widget) ? widget : null;

        /// <summary>Highest root that can receive focus.</summary>
        public Widget GetTop()
        {
            foreach (var root in _queue)
                if (FocusTarget(root, 0) != null) return root;
            return null;
        }

        /// <summary>Global bindings, matched before the focus path and never trapped.</summary>
        public InputBinding BindGesture(InputBinding binding)
        {
            binding.Validate();
            UnbindGesture(binding.Id);
            _gestures.Add(binding);
            return binding;
        }

        public void UnbindGesture(string id) => _gestures.RemoveAll(b => b.Id == id);

        internal IReadOnlyList<InputBinding> Gestures => _gestures;

        internal bool IsGestureChord(InputEvent input) => _gestures.Any(b => b.MatchesChord(input));

        // Queue.

        private void SortQueue()
        {
            var previous = GetQueue();
            var layers = _queue.ToDictionary(root => root, root => root.GetLayer());
            _queue.Sort((a, b) =>
            {
                if (layers[a] != layers[b]) return layers[b].CompareTo(layers[a]);
                if (a.StickyTop != b.StickyTop) return a.StickyTop ? -1 : 1;
                return b.QueueOrder.CompareTo(a.QueueOrder);
            });
            for (int i = 0; i < _queue.Count; i++)
                if (previous[i] != _queue[i]) _changes.Add(new Change(ChangeKind.Reorder, _queue[i]));
        }

        internal void Attach(Widget widget)
        {
            widget.ClearDetachedIds();
            var mounted = new List<Widget>();
            foreach (var node in widget.Walk())
            {
                node.MountRevision++;
                node.Manager = this;
                _widgetsById[node.Id] = node;
                mounted.Add(node);
            }
            foreach (var node in mounted)
                if (node.Manager == this) node.NotifyMounted();
        }

        internal void Detach(Widget widget)
        {
            var nodes = widget.Walk().ToList();
            foreach (var node in nodes)
            {
                TypeToFind.Detached(node);
                _widgetsById.Remove(node.Id);
                node.Manager = null;
                node.Unmounting = true;
            }
            for (int i = nodes.Count - 1; i >= 0; i--)
            {
                nodes[i].ReleaseResources(true);
                nodes[i].NotifyUnmounted();
            }
            foreach (var node in nodes) node.Unmounting = false;
        }

        private bool Visible(Widget widget) => widget != null && widget.Manager == this && !widget.IsHidden();

        /// <summary>The widget focus lands on when moving to <paramref name="widget"/>: its deepest default descendant.</summary>
        internal Widget FocusTarget(Widget widget, int direction)
        {
            if (!Visible(widget)) return null;
            var child = direction != 0 ? widget.GetEntryChild(direction) : widget.GetDefaultChild();
            if (child != null)
            {
                var target = FocusTarget(child, direction);
                if (target != null) return target;
            }
            return widget.Focusable ? widget : null;
        }

        internal void Changed(ChangeKind kind, Widget widget)
        {
            _changes.Add(new Change(kind, widget));
            if (_batchDepth == 0) Flush();
        }

        /// <summary>Native opening/closing or modal ownership changed for this root.</summary>
        public void RootStateChanged(Widget root)
        {
            if (root?.Manager == this && root.Parent == null) Changed(ChangeKind.RootState, root);
        }

        /// <summary>
        /// Coalesces focus repair, change notifications and speech. Exceptions propagate after the repair, with no
        /// rollback. Only the outermost batch's <paramref name="announce"/> applies.
        /// </summary>
        public void Batch(Action callback, bool announce = true)
        {
            bool outer = _batchDepth == 0;
            if (outer)
            {
                _batchAnnounce = announce;
                _batchInitialPath = new List<Widget>(_currentPath);
                _pendingAnnouncement = false;
            }
            _batchDepth++;
            try
            {
                callback();
            }
            finally
            {
                _batchDepth--;
                if (outer) FinishBatch();
            }
        }

        private void FinishBatch()
        {
            try
            {
                _finishingBatch = true;
                Flush();
                _finishingBatch = false;
                if (_pendingAnnouncement && _batchAnnounce != false && PathValid(_currentPath))
                    QueueAnnouncement(SpokenDivergence(_batchInitialPath, _currentPath));
            }
            finally
            {
                _finishingBatch = false;
                _batchAnnounce = null;
                _batchInitialPath = null;
                _pendingAnnouncement = false;
            }
        }

        /// <summary>First index where the paths differ, clamped to the new leaf.</summary>
        private static int Divergence(IReadOnlyList<Widget> oldPath, IReadOnlyList<Widget> path)
        {
            int divergence = 0;
            while (divergence < oldPath.Count && divergence < path.Count && oldPath[divergence] == path[divergence])
                divergence++;
            if (divergence >= path.Count && path.Count > 0) divergence = path.Count - 1;
            return divergence;
        }

        /// <summary>
        /// Like <see cref="Divergence"/>, but a rebuilt ancestor with the same focus key is the same
        /// control to the player: only containers actually entered are spoken.
        /// </summary>
        private static int SpokenDivergence(IReadOnlyList<Widget> oldPath, IReadOnlyList<Widget> path)
        {
            int divergence = 0;
            while (divergence < oldPath.Count && divergence < path.Count && (oldPath[divergence] == path[divergence]
                || oldPath[divergence].EffectiveFocusKey == path[divergence].EffectiveFocusKey))
                divergence++;
            if (divergence >= path.Count && path.Count > 0) divergence = path.Count - 1;
            return divergence;
        }

        private bool PathValid(IReadOnlyList<Widget> path)
        {
            for (int i = 0; i < path.Count; i++)
                if (!Visible(path[i]) || path[i].Parent != (i == 0 ? null : path[i - 1])) return false;
            return path.Count == 0 || path[path.Count - 1].Focusable;
        }

        private void Flush()
        {
            if (_flushing || _applyingFocus || _batchDepth > 0) return;
            _flushing = true;
            try
            {
                bool announce = _batchAnnounce != false;
                int passes = 0;
                do
                {
                    bool rootChange = _changes.Any(c => c.Kind == ChangeKind.Add || c.Kind == ChangeKind.Remove
                        || c.Kind == ChangeKind.Reorder || c.Kind == ChangeKind.RootState);
                    if (rootChange)
                    {
                        SortQueue();
                        var top = GetTop();
                        if (_topRoot != top || ActiveRoot != top)
                        {
                            if (Host.Tracing) Host.Trace($"[ui] Active root {_topRoot?.Id ?? "(none)"} -> {top?.Id ?? "(none)"}");
                            _topRoot = top;
                            SetFocus(top, announce);
                        }
                    }
                    var changes = _changes;
                    _changes = new List<Change>();
                    // Content updates repair only their own focused subtree. They do not discover
                    // unrelated roots or inherit a background batch's silence for a new screen.
                    bool focusedChange = changes.Any(c => c.Widget != null && _currentPath.Contains(c.Widget));
                    if (!PathValid(_currentPath) && (rootChange || (focusedChange && ActiveRoot == GetTop())))
                        RepairFocus(announce);
                    if (changes.Count > 0)
                    {
                        if (changes.Any(c => c.Kind == ChangeKind.Add || c.Kind == ChangeKind.Remove || c.Kind == ChangeKind.Reorder))
                            Emit(_queueChanged, new ChangesEvent { Queue = GetQueue(), Changes = changes });
                        Emit(_changed, new ChangesEvent { Queue = GetQueue(), Changes = changes });
                    }
                    passes++;
                } while (_changes.Count > 0 && passes < MaxPasses);
                if (_changes.Count > 0) Host.LogError("[UI] Recursive change handlers exceeded 32 passes");
            }
            finally
            {
                _flushing = false;
            }
        }

        /// <summary>
        /// Mounts a root. Focus moves to it when it becomes the top root; pass <paramref name="focusKey"/> or
        /// <paramref name="focusTarget"/> to land on a specific descendant, or focus: false to leave focus alone.
        /// </summary>
        public Widget Add(Widget root, bool focus = true, bool announce = true, string focusKey = null, Widget focusTarget = null)
        {
            CheckAlive();
            var existing = Get(root.Id);
            if (existing != null)
            {
                if (existing.Parent != null) throw new InvalidOperationException($"ID {root.Id} already belongs to a child");
                return existing;
            }
            Widget.ValidateTree(root, _widgetsById);
            root.GetLayer();
            var oldTop = GetTop();
            Batch(() =>
            {
                root.QueueOrder = ++_nextQueueOrder;
                _queue.Add(root);
                SortQueue();
                Attach(root);
                if (Host.Debugging) Host.LogDebug($"[ui] Mounted {root.Id}, depth={_queue.Count}");
                Changed(ChangeKind.Add, root);
                var top = GetTop();
                _topRoot = top;
                if (!focus) return;
                var target = focusTarget ?? (focusKey != null ? FindByFocusKey(root, focusKey) : null);
                if (top == root && (focusKey != null || focusTarget != null))
                {
                    if (target != null && !root.Contains(target))
                        throw new InvalidOperationException("Add focus target must belong to the added root");
                    SetFocus(target ?? top, announce);
                }
                else if (top != oldTop || ActiveRoot != top)
                {
                    SetFocus(top, announce);
                }
            }, announce);
            return root;
        }

        public Widget Remove(string id, bool destroy = false, bool announce = true)
        {
            var root = _queue.Find(w => w.Id == id);
            if (root == null) return null;
            Batch(() =>
            {
                _queue.Remove(root);
                if (Host.Debugging) Host.LogDebug($"[ui] Removed {root.Id}, depth={_queue.Count}");
                Detach(root);
                root.QueueOrder = 0;
                Changed(ChangeKind.Remove, root);
                if (destroy) root.Destroy();
            }, announce);
            return root;
        }

        /// <summary>Explicitly revalidates focus from live predicates; native adapters own content updates.</summary>
        public void Refresh() => ValidateInputFocus();

        /// <summary>Removes every root, destroying them unless <paramref name="destroy"/> is false.</summary>
        public void Clear(bool destroy = true)
        {
            _completionGeneration++;
            _completions = new List<Completion>();
            _focusAnnouncement = null;
            Batch(() =>
            {
                CancelEnterKeyOwnership();
                SetFocus((Widget)null, false);
                foreach (var root in GetQueue()) Remove(root.Id, destroy, false);
                _topRoot = null;
            }, false);
        }

        public void Start()
        {
            CheckAlive();
            if (Running) return;
            Running = true;
            Attachment = Host.Attach(this);
            _inputSubscription = Host.SubscribeInput(Dispatch);
            _resetSubscription = Host.SubscribeReset(CancelEnterKeyOwnership);
            _charSubscription = Host.SubscribeText(DispatchChar);
            UpdateImeTarget();
            Emit(_started, new WidgetEvent());
        }

        internal void UpdateImeTarget()
        {
            Host.SetImeTarget(Running ? ImeTargetForFocus() : null);
        }

        internal Func<string, bool> ImeTargetForFocus()
        {
            for (int i = _currentPath.Count - 1; i >= 0; i--)
            {
                var widget = _currentPath[i];
                if (widget is IKeyCapture) return null;
                if (widget is Widgets.EditBox editor && editor.IsEditing)
                    return editor.CanCompose ? editor.UpdateComposition : (Func<string, bool>)null;
                if (widget is Widgets.Container scope && TypeToFind.CanSearch(scope))
                    return scope.UpdateSearchComposition;
                if (widget.TrapInput && widget is ICharInputHandler) break;
            }
            return null;
        }

        public void Dispose() { if (!Destroyed) Destroy(); }

        public void Stop()
        {
            Attachment?.Dispose();
            Attachment = null;
            _inputSubscription?.Dispose();
            _resetSubscription?.Dispose();
            _charSubscription?.Dispose();
            _inputSubscription = _resetSubscription = _charSubscription = null;
            Host.SetImeTarget(null);
            Clear();
            _history.Clear();
            ClearBindings();
            _gestures.Clear();
            Running = false;
            ReleaseResources(true);
            Emit(_stopped, new WidgetEvent());
        }

        public void Destroy()
        {
            if (Destroyed || Destroying) return;
            Destroying = true;
            Stop();
            ReleaseResources(false);
            Destroyed = true;
            Destroying = false;
            Emit(_destroyedEvent, new WidgetEvent());
            ClearEvents();
            Announced = null;
            if (Instance == this) Instance = null;
        }

        // Focus.

        private List<Widget> BuildFocusPath(Widget widget, int direction, bool exact)
        {
            if (widget.Manager != this || widget.Root != GetTop()) return null;
            var ancestors = new List<Widget>();
            for (var node = widget.Parent; node != null; node = node.Parent) ancestors.Insert(0, node);
            foreach (var ancestor in ancestors)
            {
                if (ancestor is IExpandable expandable && !expandable.Expanded) expandable.SetExpanded(true, silent: true);
                ancestor.OpenForDescendantFocus();
            }
            if (!Visible(widget)) return null;
            var target = exact ? widget : FocusTarget(widget, direction);
            if (target == null || !target.Focusable) return null;
            var path = new List<Widget>();
            for (; target != null; target = target.Parent) path.Insert(0, target);
            return PathValid(path) ? path : null;
        }

        private void CommitFocus(List<Widget> path, bool announce, ActionOrigin origin)
        {
            var oldPath = _currentPath;
            int divergence = Divergence(oldPath, path);
            if (Host.Debugging)
                Host.LogDebug($"[focus] {oldPath.LastOrDefault()?.Id ?? "(none)"} -> {(path.Count == 0 ? "(none)" : string.Join("/", path.Select(w => w.Id)))}, announce={announce}");
            if (path.Count > 0 && oldPath.Count > 0 && oldPath[0] == path[0] && PathValid(oldPath))
                Remember(oldPath[oldPath.Count - 1], path[path.Count - 1]);
            _currentPath = path;
            TypeToFind.FocusChanged(path);
            CancelEnterKeyOwnershipOutsidePath(path);
            _focusRevision++;
            for (int i = 0; i < path.Count - 1; i++)
            {
                path[i].LastFocusedChild = path[i + 1];
                path[i].LastFocusedKey = path[i + 1].EffectiveFocusKey;
            }

            _applyingFocus = true;
            try
            {
                for (int i = oldPath.Count - 1; i >= divergence; i--)
                    oldPath[i].EmitEvent(oldPath[i].OnFocusSource, new FocusEvent
                    { When = EventWhen.Before, Direction = FocusDirection.Leave, OldPath = oldPath, Path = path });
                for (int i = divergence; i < path.Count; i++)
                {
                    if (_pendingFocus != null || !PathValid(path)) break;
                    path[i].EmitEvent(path[i].OnFocusSource, new FocusEvent
                    { When = EventWhen.Before, Direction = FocusDirection.Enter, OldPath = oldPath, Path = path });
                }
                if (Running) UpdateImeTarget();
                if (_pendingFocus == null && PathValid(path))
                    FocusedWidget?.Route("Focus", false, oldPath.LastOrDefault(), origin);
                Emit(_focusChanged, new FocusChangedEvent
                { When = EventWhen.Before, OldPath = oldPath, Path = path, FocusedWidget = path.LastOrDefault() });
            }
            finally
            {
                _applyingFocus = false;
            }

            int revision = _focusRevision;
            var target = path.LastOrDefault();
            Defer(target, () =>
            {
                if (revision != _focusRevision || !PathValid(path)) return;
                for (int i = oldPath.Count - 1; i >= divergence; i--)
                {
                    oldPath[i].EmitEvent(oldPath[i].OnFocusSource, new FocusEvent
                    { When = EventWhen.After, Direction = FocusDirection.Leave, OldPath = oldPath, Path = path });
                    if (revision != _focusRevision) return;
                }
                for (int i = divergence; i < path.Count; i++)
                {
                    path[i].EmitEvent(path[i].OnFocusSource, new FocusEvent
                    { When = EventWhen.After, Direction = FocusDirection.Enter, OldPath = oldPath, Path = path });
                    if (revision != _focusRevision) return;
                }
                Emit(_focusChanged, new FocusChangedEvent
                { When = EventWhen.After, OldPath = oldPath, Path = path, FocusedWidget = target });
            });

            bool speak = _pendingFocus == null && PathValid(path) && announce;
            int spoken = SpokenDivergence(oldPath, path);
            if (speak) PlayFocusSound(path, spoken);
            // Any announced move in a batch speaks the final path once; a later silent equivalent restore keeps it.
            if (_batchDepth > 0 || _finishingBatch) _pendingAnnouncement |= speak;
            else if (speak) QueueAnnouncement(spoken);
        }

        /// <summary>Default wrap listener: every container wrap, including type-to-find results, clicks.</summary>
        internal void HandleNavigationWrap() => PlayNavigationWrap();

        internal static void PlayNavigationWrap()
        {
            try { Host.Play("NavigationWrap"); }
            catch (Exception e) { Host.LogError($"[UIManager] wrap sound: {e}"); }
        }

        /// <summary>One focus sound per focus change: the deepest newly entered widget that has one wins.</summary>
        private static void PlayFocusSound(List<Widget> path, int divergence)
        {
            for (int i = path.Count - 1; i >= divergence; i--)
            {
                var sound = path[i].FocusSound;
                if (sound == null) continue;
                try { sound(); }
                catch (Exception e) { Host.LogError($"[UIManager] focus sound of {path[i].Id}: {e}"); }
                return;
            }
        }

        public bool SetFocus(string id, bool announce = true, int direction = 0, bool exact = false)
        {
            var widget = Get(id);
            return widget != null && SetFocus(widget, announce, direction, exact);
        }

        /// <summary>
        /// Moves focus to <paramref name="widget"/>'s focus target (or exactly to it), or clears focus for null.
        /// <paramref name="direction"/> is 1 or -1 when focus arrives by navigation, so containers enter at an edge.
        /// </summary>
        public bool Focus(Widget widget, FocusOptions options = default)
        {
            if (widget == null || widget.Manager != this || widget.Root != GetTop()) return false;
            if (FocusedWidget == widget && options.Exact && Visible(widget))
                return options.Announcement != AnnouncementMode.Always || Refocus();
            var previous = FocusedWidget;
            if (!SetFocus(widget, options.Announcement != AnnouncementMode.Never, exact: options.Exact, origin: options.Origin)) return false;
            return previous != FocusedWidget || options.Announcement != AnnouncementMode.Always || Refocus();
        }

        public bool SetFocus(Widget widget, bool announce = true, int direction = 0, bool exact = false,
            ActionOrigin origin = ActionOrigin.Programmatic)
        {
            // Only an intentional transition can be vetoed. A disappearing root or hidden
            // owner must always let the manager repair its path.
            var previous = FocusedWidget;
            if (!_applyingFocus && widget != null && widget != previous && previous != null &&
                previous.Root == widget.Root && widget.Manager == this && PathValid(_currentPath))
            {
                int revision = _focusRevision;
                if (!widget.Route("Focus", true, previous, origin)) return false;
                if (revision != _focusRevision) return FocusedWidget == widget;
            }
            var path = widget == null ? new List<Widget>() : BuildFocusPath(widget, direction, exact);
            if (path == null)
            {
                if (Host.Tracing) Host.Trace($"[focus] No valid path to {widget?.Id}, exact={exact}");
                return false;
            }
            if (_currentPath.SequenceEqual(path)) return true;
            if (_applyingFocus)
            {
                _pendingFocus = new PendingFocusRequest { Widget = widget, Announce = announce, Direction = direction, Exact = exact };
                return true;
            }
            int passes = 0;
            do
            {
                _pendingFocus = null;
                List<Widgets.PageChange> pages = null;
                int revision = _focusRevision;
                foreach (var node in path)
                {
                    if (!(node is Widgets.CollectionContainer collection) || !collection.PagingEnabled) continue;
                    var change = collection.PreparePage(path[path.Count - 1], direction, origin, PathValid(_currentPath));
                    if (change == null) continue;
                    if (change.Cancelled || revision != _focusRevision || !PathValid(path)) return false;
                    (pages ??= new List<Widgets.PageChange>()).Add(change);
                }
                if (pages != null)
                    foreach (var change in pages) change.Owner.RememberPage(change.Page);
                CommitFocus(path, announce, origin);
                if (pages != null)
                    foreach (var change in pages) change.Owner.Route("Page", false, change, origin);
                var pending = _pendingFocus;
                if (pending != null)
                {
                    announce = pending.Announce;
                    path = pending.Widget == null ? new List<Widget>() : BuildFocusPath(pending.Widget, pending.Direction, pending.Exact);
                }
                passes++;
            } while (_pendingFocus != null && path != null && passes < MaxPasses);
            _pendingFocus = null;
            Flush();
            return true;
        }

        private void RepairFocus(bool announce)
        {
            if (_currentPath.Count == 0 || PathValid(_currentPath)) return;
            Host.Trace("[focus] Repairing invalid focus path");
            var top = GetTop();
            for (int i = _currentPath.Count - 1; i >= 0; i--)
            {
                var node = _currentPath[i];
                if (node.Root != top) continue;
                var target = FocusTarget(node, 0);
                if (target != null)
                {
                    SetFocus(target, announce);
                    return;
                }
            }
            SetFocus(top, announce);
        }

        public Widget FindByFocusKey(Widget root, string key) => root?.Find(node => node.EffectiveFocusKey == key);

        public FocusCapture CaptureFocus(Widget root)
        {
            var focused = FocusedWidget;
            if (root == null || !root.Contains(focused)) return null;
            var chain = new List<(string, int)>();
            string key = null;
            for (var node = focused; node != root; node = node.Parent)
            {
                if (key == null && node.FocusKey != null) key = node.FocusKey;
                chain.Insert(0, (node.EffectiveFocusKey, node.IndexInParent));
            }
            if (FocusRestoreKeyOverride != null && FindByFocusKey(root, FocusRestoreKeyOverride) != null)
                key = FocusRestoreKeyOverride;
            return new FocusCapture { Root = root, Chain = chain, Key = key ?? focused.Id };
        }

        /// <summary>
        /// Focuses the widget matching a capture's key, or failing that the widget at the same child positions.
        /// A matched key restores silently, since focus did not really move.
        /// </summary>
        public bool RestoreFocus(Widget root, FocusCapture capture, bool? announce = null)
        {
            if (root == null || capture == null || capture.Root != root || root.Manager != this) return false;
            if (root.Root != GetTop())
            {
                Host.Trace("[focus] Remembered selection for inactive root");
                PrepareFocus(root, capture.Key);
                return false;
            }
            var target = FindByFocusKey(root, capture.Key);
            bool matched = target != null;
            if (!matched)
            {
                target = root;
                foreach (var (_, index) in capture.Chain)
                {
                    if (target != root && target is IExpandable expandable && !expandable.IsLeaf() && !expandable.Expanded) break;
                    var children = target.Children;
                    if (children.Count == 0) break;
                    var child = children[Math.Min(index, children.Count - 1)];
                    if (child.IsHidden())
                    {
                        var visible = target.GetVisibleChildren();
                        child = visible.FirstOrDefault(c => target.GetChildIndex(c) >= index) ?? visible.FirstOrDefault();
                    }
                    if (child == null) break;
                    target = child;
                }
            }
            var announcement = _focusAnnouncement;
            bool preserve = announcement != null && announcement.Root == root.Root && matched
                && announcement.Key == target.EffectiveFocusKey;
            bool restored = SetFocus(target, announce ?? !matched);
            if (Host.Tracing) Host.Trace($"[focus] Restore {root.Id}, matched={matched}, target={target.Id}, restored={restored}");
            if (restored && preserve && FocusedWidget == target)
            {
                announcement.Revision = _focusRevision;
                // Equivalent refreshes keep the original deadline. Moving it forward every frame
                // can starve a pending opening/navigation announcement indefinitely.
                _focusAnnouncement = announcement;
            }
            return restored;
        }

        /// <summary>Makes <paramref name="key"/> the remembered focus inside a root that is not on top yet.</summary>
        public bool PrepareFocus(Widget root, string key)
        {
            var target = FindByFocusKey(root, key);
            if (target == null) return false;
            while (target != root)
            {
                var parent = target.Parent;
                parent.LastFocusedChild = target;
                parent.LastFocusedKey = target.EffectiveFocusKey;
                if (parent is IExpandable expandable && !expandable.Expanded) expandable.SetExpanded(true, silent: true);
                parent.OpenForDescendantFocus();
                target = parent;
            }
            return true;
        }

        // Completion: deferred callbacks run at the end of the next frame, while their widget is still valid.

        public void Defer(Widget widget, Action callback)
        {
            _completions.Add(new Completion
            {
                Widget = widget,
                Root = widget?.Root,
                Manager = widget?.Manager,
                MountRevision = widget?.MountRevision ?? 0,
                Generation = _completionGeneration,
                Tick = _completionTick + 1,
                Callback = callback,
            });
        }

        /// <summary>Start of a frame, before input.</summary>
        private readonly System.Collections.Concurrent.ConcurrentQueue<Action> editWork = new();
        internal void PostEdit(Action work) => editWork.Enqueue(work);
        public void BeginTick()
        {
            _completionTick++;
            while (editWork.TryDequeue(out var work)) work();
        }

        /// <summary>End of a frame: runs due completions, then the pending focus announcement.</summary>
        public void EndTick()
        {
            // Focus announcements still run on idle frames; completion snapshots are only
            // needed when there is work whose callbacks can mutate the pending queue.
            if (_completions.Count > 0) RunCompletions();

            var announcement = _focusAnnouncement;
            if (announcement == null || announcement.Tick > _completionTick) return;
            if (announcement.Revision != _focusRevision || !PathValid(_currentPath))
            {
                _focusAnnouncement = null;
                return;
            }
            _focusAnnouncement = null;
            SpeakPath(_currentPath, announcement.Divergence);
        }

        private void RunCompletions()
        {
            var pending = _completions;
            var waiting = new List<Completion>();
            _completions = new List<Completion>();
            foreach (var completion in pending)
            {
                var widget = completion.Widget;
                bool valid = completion.Generation == _completionGeneration;
                if (widget != null)
                    valid = valid && !widget.Destroyed && widget.Manager == completion.Manager
                        && widget.MountRevision == completion.MountRevision && widget.Root == completion.Root;
                if (!valid || (completion.Manager != null && GetTop() != completion.Root)) continue;
                if (completion.Tick > _completionTick)
                    waiting.Add(completion);
                else
                    Run(completion.Callback, widget?.Id);
            }
            var queued = _completions;
            _completions = waiting.Where(c => c.Generation == _completionGeneration).ToList();
            _completions.AddRange(queued);
        }

        private static void Run(Action callback, string owner)
        {
            try { callback(); }
            catch (Exception e) { Host.LogError(Host.T("input.handler_error", ("handler", owner ?? "UIManager"), ("error", e.ToString()))); }
        }

        // Speech.

        private void QueueAnnouncement(int divergence)
        {
            var previous = _focusAnnouncement;
            if (previous != null && previous.Root == ActiveRoot)
            {
                divergence = Math.Min(divergence, previous.Divergence);
            }
            _focusAnnouncement = new FocusAnnouncement
            {
                Revision = _focusRevision,
                Root = ActiveRoot,
                Key = FocusedWidget?.EffectiveFocusKey,
                Divergence = divergence,
                Tick = _completionTick + 1,
            };
        }

        public List<string> BuildAnnouncement(IReadOnlyList<Widget> path, int divergence)
        {
            var parts = new List<string>();
            for (int i = divergence; i < path.Count; i++)
            {
                var widget = path[i];
                if (widget.Transparent || (widget.Speech.IgnoreWhenNotFocused && widget != FocusedWidget)) continue;
                try
                {
                    var text = widget.BuildSpeech();
                    if (text != "") parts.Add(text);
                }
                catch (Exception e)
                {
                    Host.LogError(Host.T("input.handler_error", ("handler", widget.Id), ("error", e.ToString())));
                }
            }
            for (int i = 0; i < path.Count; ++i)
                if (path[i] is Widgets.CollectionContainer collection && collection.ShouldSpeakPage(path.LastOrDefault(), i >= divergence))
                    parts.Add(Host.T("pagination.page", ("page", collection.CurrentPage), ("pages", collection.PageCount)));
            return parts;
        }

        private bool SpeakPath(IReadOnlyList<Widget> path, int divergence)
        {
            var parts = BuildAnnouncement(path, divergence);
            foreach (var node in path)
                if (node is Widgets.CollectionContainer collection && collection.PagingEnabled)
                    collection.LastSpokenPage = collection.CurrentPage;
            foreach (var part in parts)
            {
                Announce(part);
            }
            return parts.Count > 0;
        }

        /// <summary>Announces focus again, optionally including a changed ancestor such as a dialog title.</summary>
        public bool Refocus(Widget ancestor = null)
        {
            if (!Visible(FocusedWidget)) return false;
            int index = ancestor == null ? _currentPath.Count - 1 : _currentPath.IndexOf(ancestor);
            if (index < 0) return false;
            QueueAnnouncement(index);
            return true;
        }

        public bool ReadCurrent(IReadOnlyList<SpeechElement> elements = null)
        {
            var widget = FocusedWidget;
            return Visible(widget) && widget.Announce(elements);
        }

        public bool ReadPath() => SpeakPath(_currentPath, 0);

        internal static string ChordText(InputBinding binding)
        {
            if (binding == null) return Host.T("modsettings.unbound");
            return Host.T("modsettings.chord", ("ctrl", binding.Ctrl ? Host.T("modsettings.ctrl") : ""), ("alt", binding.Alt ? Host.T("modsettings.alt") : ""), ("shift", binding.Shift ? Host.T("modsettings.shift") : ""), ("gui", binding.Gui ? Host.T("modsettings.gui") : ""), ("key", UIManager.KeyName(binding.Key)));
        }

        public static string KeyName(Key key)
        {
            var locKey = "key." + key;
            if (Host.Has(locKey)) return Host.T(locKey);
            // Keys without a localized name follow the user's keyboard layout.
            return Host.KeyName(key) ?? key.ToString();
        }

        // Input dispatch: Enter guard, gestures, focus path from leaf to root, then manager bindings.

        public void CancelEnterKeyOwnership()
        {
            _enterKeyIsDown = false;
            _enterKeyDownOwner = null;
        }

        private void CancelEnterKeyOwnershipOutsidePath(List<Widget> path)
        {
            if (_enterKeyIsDown && !path.Contains(_enterKeyDownOwner)) CancelEnterKeyOwnership();
        }

        private bool PathOwnsEnter(InputEvent e)
        {
            for (int i = _currentPath.Count - 1; i >= 0; i--)
            {
                var widget = _currentPath[i];
                if (widget.IsHidden()) continue;
                if (widget.GetBindings().Any(b => b.Key == e.Key && b.MatchesChord(e))) return true;
            }
            return false;
        }

        /// <summary>
        /// Retain ownership protection for any explicitly release-bound Enter action. Default actions
        /// execute on press, and single-action bindings consume repeats after focus changes.
        /// </summary>
        private bool GuardEnter(InputEvent e)
        {
            if (e.Key != Key.Enter && e.Key != Key.NumpadEnter) return false;
            bool ownsEnter = PathOwnsEnter(e);
            if (e.Phase == InputPhase.Press)
            {
                if (ownsEnter && !_enterKeyIsDown)
                {
                    _enterKeyIsDown = true;
                    _enterKeyDownOwner = FocusedWidget;
                }
            }
            else if (_enterKeyIsDown)
            {
                bool ownsRelease = _enterKeyDownOwner == FocusedWidget;
                CancelEnterKeyOwnership();
                if (!ownsRelease)
                {
                    e.Prevent();
                    return true;
                }
            }
            else if (ownsEnter)
            {
                e.Prevent();
                return true;
            }
            return false;
        }

        private bool HandleGestures(InputEvent e)
        {
            foreach (var binding in _gestures.ToArray())
            {
                if (binding.Matches(e) && e.IsRepeat && !binding.AllowRepeat) { e.Prevent(); return true; }
                if (e.Phase == InputPhase.Press && binding.Phase == InputPhase.Release
                    && binding.MatchesChord(e) && (binding.When == null || binding.When(e))) e.SilenceBeforeAction();
                if (!binding.Matches(e) || (binding.When != null && !binding.When(e))) continue;
                e.SilenceBeforeAction();
                InvokeBinding(binding, e);
                if (e.Prevented) return true;
            }
            return false;
        }

        public bool ProcessKey(Key key, InputPhase phase = InputPhase.Press, bool shift = false,
            bool ctrl = false, bool alt = false, bool gui = false, bool repeat = false)
        {
            var input = new InputEvent { Key = key, Phase = phase, Shift = shift, Ctrl = ctrl, Alt = alt, Gui = gui, IsRepeat = repeat };
            Dispatch(input);
            return input.Prevented;
        }

        public bool ProcessText(string text)
        {
            var input = new CharInputEvent { Text = text };
            DispatchChar(input);
            return input.Prevented;
        }

        public bool Compose(string text) => ImeTargetForFocus()?.Invoke(text) == true;

        public void Dispatch(InputEvent e)
        {
            ValidateInputFocus();
            if (e.Key == Key.NumpadEnter) e.Key = Key.Enter;
            if (FocusedWidget is IKeyCapture capture)
            {
                e.Target = FocusedWidget;
                capture.CaptureInput(e);
                e.Prevent();
                return;
            }
            if (GuardEnter(e) || HandleGestures(e)) return;
            if (TypeToFind.HasQuery && !e.Ctrl && !e.Shift && !e.Alt && !e.Gui
                && (e.Key == Key.Escape || (e.Key == Key.Backspace && !(FocusedWidget is Widgets.EditBox editor && editor.IsEditing))))
            {
                HandleInput(e);
                if (e.Prevented) return;
            }
            var widget = FocusedWidget;
            e.Target = widget;
            while (widget != null)
            {
                var parent = widget.Parent;
                widget.HandleInput(e);
                if (widget.TrapInput) e.Prevent();
                if (e.Prevented) return;
                widget = parent;
            }
            HandleInput(e);
            if (TrapInput) e.Prevent();
        }

        /// <summary>Offers a typed character to the focus path, leaf first, until a handler consumes it.</summary>
        public void DispatchChar(CharInputEvent e)
        {
            ValidateInputFocus();
            for (int i = _currentPath.Count - 1; i >= 0; i--)
            {
                var widget = _currentPath[i];
                if (widget.IsHidden() || !(widget is ICharInputHandler handler)) continue;
                if (handler.OnCharInput(e.Text))
                {
                    e.Prevent();
                    return;
                }
                if (widget.TrapInput) return;
            }
        }

        private void ValidateInputFocus()
        {
            var top = GetTop();
            if (ActiveRoot != top)
            {
                _topRoot = top;
                SetFocus(top);
            }
            else if (!PathValid(_currentPath)) RepairFocus(announce: true);
        }

    }
}
