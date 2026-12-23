using System;
using System.Linq;
using InkboundAccess.Events;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Screens
{
    internal static class EventLogScreen
    {
        private static Panel _root;
        private static ListWidget _events;
        private static int _revision = -1;
        private static int _settingsRevision = -1;
        internal static readonly EventViewFilters ViewFilters = new EventViewFilters();

        internal static void Initialize()
        {
            UIManager.Instance.BindGesture(new InputBinding
            {
                Id = "Events.Open", Key = Key.L, Ctrl = true, Description = "log.open",
                Action = e => { e.Prevent(); if (!e.IsRepeat) { if (_root?.Manager != null) Close(); else Open(); } },
            });
        }

        internal static void Open()
        {
            if (_root?.Manager != null) return;
            GameEventLog.FlushCurrency();
            var manager = UIManager.Instance;
            _root = new Panel("events") { Label = new Dynamic<string>(() => Loc.T("log.title")),
                Layer = (manager.GetQueue().Select(w => w.GetLayer()).DefaultIfEmpty(0).Max()) + 1 };
            _events = _root.Add(new ListWidget("events:list") { Label = new Dynamic<string>(() => Loc.T("log.entries")),
                WrapAround = false, ConsumeNavigationAtBoundary = true });
            var filters = _root.Add(new ListWidget("events:filters") { Label = new Dynamic<string>(() => Loc.T("log.filters")) });
            _events.QuickNav(Key.E);
            filters.QuickNav(Key.F);
            foreach (var type in EventTypes.All)
            {
                var category = type;
                filters.Add(new Checkbox("events:filter:" + category) {
                    Label = new Dynamic<string>(() => Loc.T("log.filter." + category)),
                    ValueGetter = () => ViewFilters.Shows(category),
                    ValueSetter = value => { ViewFilters.Set(category, value); ScreenLifecycle.Schedule(Tick); }
                });
            }
            foreach (var participant in EventTypes.Participants)
            {
                var person = participant;
                filters.Add(new Checkbox("events:filter:" + person) {
                    Label = new Dynamic<string>(() => Loc.T("log.filter." + person)),
                    ValueGetter = () => ViewFilters.Shows(person),
                    ValueSetter = value => { ViewFilters.Set(person, value); ScreenLifecycle.Schedule(Tick); }
                });
            }
            _root.Bind(new InputBinding { Id = "Close", Key = Key.Escape, Phase = InputPhase.Press, AllowRepeat = false,
                Description = "log.close", Action = e => { e.Prevent(); Close(); } });
            Refresh();
            _events.DefaultIndex = Math.Max(0, _events.Children.Count - 1);
            manager.Add(_root);
        }

        private static void Close()
        {
            var manager = UIManager.Instance;
            if (_root == null) return;
            manager.Remove(_root.Id, destroy: true);
            _root = null; _events = null;
        }

        internal static void Tick()
        {
            if (_root?.Manager == null) return;
            if (_revision != GameEventLog.Journal.Revision || _settingsRevision != ViewFilters.Revision)
                UIManager.Instance.Batch(Refresh, announce: false);
        }

        private static void Refresh()
        {
            var manager = UIManager.Instance;
            var focus = manager?.CaptureFocus(_events);
            _revision = GameEventLog.Journal.Revision;
            _settingsRevision = ViewFilters.Revision;
            var entries = GameEventLog.Journal.Entries.Where(ViewFilters.Matches).ToArray();
            var keep = entries.Select(e => "events:entry:" + e.Id).ToHashSet();
            if (entries.Length == 0) keep.Add("events:empty");
            foreach (var child in _events.GetChildren()) if (!keep.Contains(child.Id)) _events.Remove(child, destroy: true);
            for (int index = 0; index < entries.Length; index++)
            {
                var entry = entries[index];
                string id = "events:entry:" + entry.Id;
                var row = _events.Children.FirstOrDefault(c => c.Id == id);
                if (row == null) row = _events.Add(new StaticText(id)
                {
                    Label = new Dynamic<string>(() => entry.Review(GameEventLog.PanelDetails.Value))
                });
                if (row.IndexInParent != index) _events.ReorderChild(row, index);
            }
            if (entries.Length == 0 && !_events.Children.Any())
                _events.Add(new StaticText("events:empty") { Label = new Dynamic<string>(() => Loc.T("log.empty")) });
            if (focus != null) manager.RestoreFocus(_events, focus, announce: false);
        }
    }
}
