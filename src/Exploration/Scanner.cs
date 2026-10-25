using System;
using System.Collections.Generic;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using UnityEngine;
using UnityEngine.InputSystem;
using InputBinding = InkboundAccess.Input.InputBinding;

namespace InkboundAccess.Exploration
{
    // Port of the WotR scanner's category/subcategory/item browsing, independent of its Kingmaker adapters.
    internal static class Scanner
    {
        private static readonly ScanSelection Selection = new ScanSelection();
        private static readonly List<int> Ids = new List<int>();
        private static List<ScanItem> _items = new List<ScanItem>();
        private static readonly List<ScanItem> Current = new List<ScanItem>();
        private static Widget _widget;
        private static int _category, _subcategory;
        private static bool _wasAvailable;
        private static string _stage;
        private static int _player = -1;
        private static string _announcement;
        private static Vector3 _origin;

        public static void Initialize()
        {
            WorldModel.Initialize();
            _widget = GameViewScreen.View.AddChild(new Widget("scanner")
            {
                Role = "silent",
                Label = new Dynamic<string>(() => _announcement ?? Loc.T("scanner.ready")),
                Hidden = new Dynamic<bool>(() => !WorldModel.Available),
            });
            Register("ScannerNextItem", Key.PageDown, () => Browse(1));
            Register("ScannerPreviousItem", Key.PageUp, () => Browse(-1));
            Register("ScannerNextCategory", Key.PageDown, () => Category(1), ctrl: true);
            Register("ScannerPreviousCategory", Key.PageUp, () => Category(-1), ctrl: true);
            Register("ScannerNextSubcategory", Key.PageDown, () => Subcategory(1), shift: true);
            Register("ScannerPreviousSubcategory", Key.PageUp, () => Subcategory(-1), shift: true);
            Register("ScannerReadTarget", Key.R, () => Browse(0));
            Register("ScannerDescribeTarget", Key.X, Describe);
            Register("ScannerPosition", Key.K, WhereAmI, ctrl: true);
            Register("ScannerMoveToTarget", Key.Home, MoveToTarget);
            Register("ScannerTargetPosition", Key.End, ReadTargetPosition);
        }

        private static void Register(string id, Key key, Action action, bool ctrl = false, bool shift = false)
        {
            ModInput.RegisterGameAction(new InputBinding
            {
                Id = id, Key = key, Ctrl = ctrl, Shift = shift, Description = "scanner.action." + id,
                When = e => WorldModel.Available,
                Action = e =>
                {
                    e.Prevent();
                    try { action(); }
                    catch (Exception error)
                    {
                        Plugin.Log.LogError($"[scanner:{id}] {error}");
                        Announce(Loc.T("scanner.error"));
                    }
                },
            });
        }

        public static void Tick()
        {
            bool available = WorldModel.Available;
            if (_wasAvailable && !available) Reset();
            _wasAvailable = available;
        }

        private static void Reset()
        {
            ScannerMovement.Clear();
            Selection.Reset();
            _category = _subcategory = 0;
            _stage = null;
            _player = -1;
            _announcement = null;
            _items.Clear();
            Current.Clear();
            Ids.Clear();
            WorldModel.Clear();
        }

        private static void Rebuild()
        {
            var app = WorldModel.Application;
            string stage = app.GetWorldClientRo().GetPredictedWorldStateRo().GetWorldGenerationDBRo().GetStageGuid();
            int player = app.GetNetworkRo().LocalEntityHandleInWorld.Handle;
            if (_stage != stage || _player != player) { Reset(); _stage = stage; _player = player; }
            _items = WorldModel.Collect(out _origin);
            _items.Sort((a, b) =>
            {
                int distance = a.DistanceTo(_origin).CompareTo(b.DistanceTo(_origin));
                return distance != 0 ? distance : a.Id.CompareTo(b.Id);
            });
        }

        private static string NodeKey => _category == 0 ? null : _subcategory == 0
            ? ScanTaxonomy.Categories[_category - 1].Key
            : ScanTaxonomy.Categories[_category - 1].Children[_subcategory - 1].Key;
        private static string Label => NodeKey == null ? Loc.T("scanner.everything") : Loc.T("scanner.category." + NodeKey);
        private static bool HasItems(string key) => _items.Exists(item => item.In(key));

        private static void Filter()
        {
            Current.Clear();
            Ids.Clear();
            foreach (var item in _items)
                if (item.In(NodeKey)) { Current.Add(item); Ids.Add(item.Id); }
        }

        private static void Browse(int direction)
        {
            Rebuild();
            Filter();
            int index = Selection.Browse(Ids, direction);
            Announce(index < 0 ? Loc.T("scanner.empty", new { category = Label }) : ItemLine(Current[index], index));
        }

        private static void Category(int direction)
        {
            Rebuild();
            int count = ScanTaxonomy.Categories.Length + 1;
            do { _category = (_category + direction + count) % count; }
            while (_category != 0 && !HasItems(ScanTaxonomy.Categories[_category - 1].Key));
            _subcategory = 0;
            Selection.Reset();
            AnnounceList();
        }

        private static void Subcategory(int direction)
        {
            Rebuild();
            if (_category == 0 || ScanTaxonomy.Categories[_category - 1].Children.Count == 0)
            { Announce(Loc.T("scanner.no_subcategories")); return; }
            var children = ScanTaxonomy.Categories[_category - 1].Children;
            int count = children.Count + 1;
            do { _subcategory = (_subcategory + direction + count) % count; }
            while (_subcategory != 0 && !HasItems(children[_subcategory - 1].Key));
            Selection.Reset();
            AnnounceList();
        }

        private static void AnnounceList()
        {
            Filter();
            int index = Selection.Browse(Ids, 0);
            string text = Loc.T("scanner.list", new { category = Label, count = Current.Count });
            if (index >= 0) text = Loc.T("scanner.join", new { first = text, second = ItemLine(Current[index], index) });
            Announce(text);
        }

        private static string ItemLine(ScanItem item, int index)
        {
            string text = Loc.T("scanner.item", new
            {
                name = item.Name,
                distance = Spatial.Meters(item.DistanceTo(_origin)),
                direction = Spatial.Direction(item.Position.x - _origin.x, item.Position.z - _origin.z),
                index = index + 1, count = Current.Count,
            });
            return string.IsNullOrEmpty(item.State) ? text : Loc.T("scanner.join", new { first = text, second = item.State });
        }

        private static void Describe()
        {
            Rebuild(); Filter();
            int index = Selection.Browse(Ids, 0);
            Announce(index < 0 ? Loc.T("scanner.empty", new { category = Label })
                : string.IsNullOrEmpty(Current[index].Description) ? Loc.T("scanner.no_description") : Current[index].Description);
        }

        private static void WhereAmI()
        {
            Rebuild();
            Announce(Loc.T("scanner.position", new
            {
                eastWest = Spatial.Meters(Math.Abs(_origin.x)),
                eastWestDirection = Loc.T(_origin.x < 0 ? "scanner.direction.west" : "scanner.direction.east"),
                northSouth = Spatial.Meters(Math.Abs(_origin.z)),
                northSouthDirection = Loc.T(_origin.z < 0 ? "scanner.direction.south" : "scanner.direction.north"),
            }));
        }

        // Action keys must not silently pick a replacement when the focused object disappears.
        private static ScanItem FocusedTarget()
        {
            int? selected = Selection.Selected;
            Rebuild();
            if (!selected.HasValue || Selection.Selected != selected) return null;
            return _items.Find(item => item.Id == selected.Value);
        }

        private static void MoveToTarget()
        {
            var target = FocusedTarget();
            if (target == null) { Announce(Loc.T("scanner.no_target")); return; }
            NavigationCursor.ScannerTarget(target);
        }

        private static void ReadTargetPosition()
        {
            var target = FocusedTarget();
            Announce(target == null ? Loc.T("scanner.no_target") : Loc.T("scanner.target_position", new
            {
                direction = Spatial.Direction(target.Position.x - _origin.x, target.Position.z - _origin.z),
                distance = Spatial.Meters(target.DistanceTo(_origin)),
            }));
        }

        private static void Announce(string text)
        {
            _announcement = text;
            _widget.Focus(announce: false);
            _widget.Announce(interrupt: true);
        }
    }
}
