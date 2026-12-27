using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Buffers;
using InkboundAccess.Combat;
using ShinyShoe;
using ShinyShoe.Ares;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using NodeUI.Widgets;
using UnityEngine;
using UnityEngine.InputSystem;
using InputBinding = NodeUI.InputBinding;

namespace InkboundAccess.Exploration
{
    // Port of the WotR scanner's category/subcategory/item browsing, independent of its Kingmaker adapters.
    internal static class Scanner
    {
        private static readonly ScanSelection Selection = new ScanSelection();
        private static BindingAim _groupAim;
        private static int[] _members;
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
        private static readonly HashSet<int> ValidTargets = new HashSet<int>();
        private static readonly HashSet<int> AuraTargets = new HashSet<int>();
        private static bool IncludesGroups => NodeKey == "targets" || NodeKey == "targets.groups";
        internal static int? SelectedId => WorldModel.Available && _player == NavigationCursor.Player.Handle
            && _stage == NavigationCursor.World.GetWorldGenerationDBRo().GetStageGuid() ? Selection.Selected : null;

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
            Register("ScannerPosition", Key.K, WhereAmI, ctrl: true);
            Register("ScannerMoveToTarget", Key.Home, MoveToTarget, alternate: Key.Slash);
            Register("ScannerTargetPosition", Key.End, () => ReadTargetPosition(), alternate: Key.Quote);
            Register("ScannerAlternateTargetPosition", Key.End, () => ReadTargetPosition(alternateOrigin: true), shift: true, alternate: Key.Quote);
            Register("ScannerDescribeTarget", Key.X, DescribeTarget);
            Register("ScannerBeacon", Key.Semicolon, () => Beacon(false), repeat: false);
            Register("ScannerToggleTracking", Key.Semicolon, () => Beacon(true), shift: true, repeat: false);
            RegisterLoop("ScannerLoopEnemies", "Enemies", Key.Period);
            RegisterLoop("ScannerLoopAllies", "Allies", Key.Comma);
            RegisterLoop("ScannerLoopLoot", "items", Key.M);
            RegisterLoop("ScannerLoopCharacters", "Characters", Key.N);
            RegisterLoop("ScannerLoopTravel", "Travel", Key.V);
            RegisterLoop("ScannerLoopQuestObjectives", "QuestObjectives", Key.C);
            // The action keeps its Players id so saved bindings still apply.
            RegisterReview("Players", Key.Comma, "units.allies");
            RegisterReview("Enemies", Key.Period, "units.enemies");
            RegisterReview("Characters", Key.N, "units.characters");
            RegisterReview("Items", Key.M, "items");
            RegisterReview("Travel", Key.V, "travel");
            RegisterReview("Combat", Key.B, "combat");
        }

        private static void Beacon(bool toggle)
        {
            var item = FocusedTarget();
            string feedback = item == null ? Loc.T("scanner.no_target") : SonarSystem.Beacon(item, toggle);
            if (feedback != null) Announce(feedback);
        }

        private static void RegisterLoop(string id, string category, Key key)
        {
            Register(id, key, () =>
            {
                var profile = SonarSystem.CurrentProfile;
                var mode = category == "items" ? SonarSystem.CycleItemLoops(profile)
                    : SonarSettings.CycleLoop(category, profile);
                Announce(Loc.T("scanner.loop_changed", new {
                    profile = Loc.T("sonar.profile." + profile),
                    category = Loc.T(category == "items" ? "scanner.category.items" : "modsettings.key." + category),
                    state = Loc.T("audio_loop." + mode)
                }));
            }, ctrl: true, shift: true, repeat: false);
        }

        private static void RegisterReview(string group, Key key, string node)
        {
            Register("ScannerReviewNext" + group, key, () => Review(node, 1));
            Register("ScannerReviewPrevious" + group, key, () => Review(node, -1), shift: true);
        }

        private static void Review(string node, int direction)
        {
            ScanTaxonomy.ReviewCategory(node, NavigationCursor.InCombat, out int category, out int child);
            if (node == "travel" && NavigationCursor.InCombat)
            {
                _category = category;
                _subcategory = child;
                BrowseTargets(direction);
                return;
            }
            ClearGroup();
            Rebuild(includeZoneDetails: true);
            _category = category;
            _subcategory = child;
            Filter();
            int index = Selection.Review(Ids, direction);
            if (ModLog.Debugging) Plugin.Log.LogDebug($"[scanner] Selected {Selection.Selected}, index={index}");
            if (Selection.Wrapped) UIManager.Instance?.PlayNavigationWrap();
            Announce(index < 0 ? Loc.T("scanner.empty", new { category = Label }) : ItemLine(Current[index], index));
        }

        private static void ClearGroup()
        {
            _groupAim = null;
            _members = null;
        }

        private static bool SameAim => NavigationCursor.Aiming && NavigationCursor.InCombat
            && _groupAim?.Matches(WorldModel.Application.Targeting, NavigationCursor.World, checkPointer: false) == true;

        // The parent list contains individual units followed by groups. Groups keep
        // their member identities separately so they never masquerade as entity IDs.
        private static void BrowseTargets(int direction)
        {
            int singles = NodeKey == "targets" ? Current.Count : 0;
            var groups = NavigationCursor.Aiming ? BindingGroup.Find() : new List<BindingGroup>();
            int total = singles + groups.Count;
            int previous = singles > 0 && Selection.Selected.HasValue ? Ids.IndexOf(Selection.Selected.Value) : -1;
            if (SameAim)
            {
                int match = groups.FindIndex(g => g.Members.SequenceEqual(_members));
                if (match >= 0) previous = singles + match;
            }
            Selection.Reset();
            ClearGroup();
            string header = direction == 0 ? Loc.T("scanner.list", new { category = Label, count = total }) : null;
            if (total == 0) { Announce(header ?? Loc.T("scanner.empty", new { category = Label })); return; }
            int index = previous < 0 ? (direction < 0 ? total - 1 : 0) : previous + direction;
            if (index < 0 || index >= total) UIManager.Instance?.PlayNavigationWrap();
            index = (index + total) % total;
            if (index < singles)
            {
                Selection.SelectAt(Ids, index);
                Announce(Message.Join("\n", Message.MaybeRaw(header), Message.MaybeRaw(ItemLine(Current[index], index, total))).Resolve());
                return;
            }
            var group = groups[index - singles];
            _members = group.Members;
            _groupAim = new BindingAim(WorldModel.Application.Targeting, NavigationCursor.World);
            var count = _members.Length == 1 ? Loc.T("scanner.group_single") : Loc.T("scanner.group", new { count = _members.Length });
            var parts = new List<Message> { Message.MaybeRaw(header), Message.Raw(count) };
            foreach (int id in _members)
                parts.Add(Message.Raw(UnitNames.Get(new EntityHandle(id), NavigationCursor.World, WorldModel.Application.AssetLibrary)));
            parts.Add(Message.Raw(PositionReadout.Describe(group.Pointer - NavigationCursor.CastingOrigin)));
            parts.Add(Message.Raw(Loc.T("scanner.item_index", new { index = index + 1, count = total })));
            Announce(Message.Join("\n", parts.ToArray()).Resolve());
        }

        private static void Register(string id, Key key, Action action, bool ctrl = false, bool shift = false, Key alternate = Key.None, bool repeat = true)
        {
            ModInput.RegisterGameAction(new InputBinding
            {
                Id = id, Key = key, AllowRepeat = repeat, AlternateKey = alternate, Ctrl = ctrl, Shift = shift, Description = "scanner.action." + id,
                When = e => WorldModel.Available,
                Action = e =>
                {
                    e.Prevent();
                    try
                    {
                        action();
                        (UIManager.Instance.Attachment as InkboundAccess.Buffers.ReviewBuffers)?.SelectScanner();
                    }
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
            if (available) NormalizeCategory();
        }

        private static void NormalizeCategory()
        {
            if (_members != null && !NavigationCursor.Aiming) ClearGroup();
            int category = ScanTaxonomy.NormalizeCategory(_category, NavigationCursor.InCombat);
            if (_category != category) { Selection.Reset(); ClearGroup(); _category = category; _subcategory = 0; }
        }

        private static void Reset()
        {
            ClearGroup();
            ScannerMovement.Clear();
            Selection.Reset();
            _category = _subcategory = 0;
            _stage = null;
            _player = -1;
            _announcement = null;
            _items.Clear();
            Current.Clear();
            Ids.Clear();
            ValidTargets.Clear();
            AuraTargets.Clear();
            WorldModel.Clear();
        }

        private static void Rebuild(bool includeZoneDetails = false, bool alternateOrigin = false)
        {
            var app = WorldModel.Application;
            string stage = app.GetWorldClientRo().GetPredictedWorldStateRo().GetWorldGenerationDBRo().GetStageGuid();
            int player = app.GetNetworkRo().LocalEntityHandleInWorld.Handle;
            if (_stage != stage || _player != player) { Reset(); _stage = stage; _player = player; }
            bool aiming = NavigationCursor.Aiming;
            NormalizeCategory();
            _items = WorldModel.Collect(out _origin, includeTelegraphs: true, includeLocal: true,
                comparisonOrigin: NavigationCursor.ScannerOrigin(alternateOrigin), includeZoneDetails: includeZoneDetails);
            ValidTargets.Clear();
            AuraTargets.Clear();
            if (aiming)
                foreach (var item in _items)
                {
                    if (item.Id < 0) continue;
                    var reach = BindingTargets.CanAimAt(new EntityHandle(item.Id));
                    if (reach == BindingTargets.Reach.None) continue;
                    ValidTargets.Add(item.Id);
                    if (reach == BindingTargets.Reach.AuraOnly) AuraTargets.Add(item.Id);
                }
            else
                foreach (var item in _items)
                    if (item.In("units.enemies")) ValidTargets.Add(item.Id);
            _items.Sort((a, b) =>
            {
                int distance = a.DistanceTo(_origin).CompareTo(b.DistanceTo(_origin));
                return distance != 0 ? distance : a.Id.CompareTo(b.Id);
            });
        }

        private static string NodeKey => _subcategory == 0 ? ScanTaxonomy.CategoryKey(_category)
            : ScanTaxonomy.Categories[_category - 1].Children[_subcategory - 1].Key;
        internal static string CurrentNode => NodeKey;
        private static string Label => NodeKey == null ? Loc.T("scanner.everything") : Loc.T("scanner.category." + NodeKey);
        private static bool Matches(ScanItem item, string key) => key == "targets" || key == "targets.single"
            ? ValidTargets.Contains(item.Id)
            : ScanTaxonomy.Includes(item.Nodes, key, item.Id == _player);

        private static bool HasItems(string key) => ScanTaxonomy.Parent(key) == "targets" || _items.Exists(item => Matches(item, key));

        private static void Filter()
        {
            Current.Clear();
            Ids.Clear();
            string key = NodeKey;
            foreach (var item in _items)
                if (Matches(item, key))
                { Current.Add(item); Ids.Add(item.Id); }
        }

        private static void Browse(int direction)
        {
            if (NodeKey == "targets.groups") { BrowseTargets(direction); return; }
            Rebuild(includeZoneDetails: true);
            Filter();
            if (IncludesGroups) { BrowseTargets(direction); return; }
            ClearGroup();
            int index = Selection.Browse(Ids, direction);
            if (ModLog.Debugging) Plugin.Log.LogDebug($"[scanner] Selected {Selection.Selected}, index={index}");
            if (Selection.Wrapped) UIManager.Instance?.PlayNavigationWrap();
            Announce(index < 0 ? Loc.T("scanner.empty", new { category = Label }) : ItemLine(Current[index], index));
        }

        private static void Category(int direction)
        {
            ClearGroup();
            Rebuild(includeZoneDetails: true);
            int count = ScanTaxonomy.CategoryCount(NavigationCursor.InCombat);
            bool wrapped = false;
            do { _category = Step(_category, direction, count, ref wrapped); }
            while (_category != 0 && !HasItems(ScanTaxonomy.CategoryKey(_category)));
            if (wrapped) UIManager.Instance?.PlayNavigationWrap();
            _subcategory = 0;
            Selection.Reset();
            AnnounceList();
        }

        private static void Subcategory(int direction)
        {
            ClearGroup();
            Rebuild(includeZoneDetails: true);
            if (_category == 0 || ScanTaxonomy.Categories[_category - 1].Children.Count == 0)
            { Announce(Loc.T("scanner.no_subcategories")); return; }
            var children = ScanTaxonomy.Categories[_category - 1].Children;
            int count = children.Count + 1;
            bool wrapped = false;
            do { _subcategory = Step(_subcategory, direction, count, ref wrapped); }
            while (_subcategory != 0 && !HasItems(children[_subcategory - 1].Key));
            if (wrapped) UIManager.Instance?.PlayNavigationWrap();
            Selection.Reset();
            AnnounceList();
        }

        private static int Step(int index, int direction, int count, ref bool wrapped)
        {
            int next = index + direction;
            wrapped |= next < 0 || next >= count;
            return (next + count) % count;
        }

        private static void AnnounceList()
        {
            Filter();
            if (IncludesGroups) { BrowseTargets(0); return; }
            int index = Selection.Browse(Ids, 0);
            string text = Loc.T("scanner.list", new { category = Label, count = Current.Count });
            if (index >= 0) text = Message.Join("\n", Message.Raw(text), Message.Raw(ItemLine(Current[index], index))).Resolve();
            Announce(text);
        }

        private static string ItemLine(ScanItem item, int index, int? total = null)
        {
            string position = Loc.T("scanner.item_index", new { index = index + 1, count = total ?? Current.Count });
            // Units only reached by a moved totem's aura are tagged: the cast does nothing to them.
            string aura = ScanTaxonomy.CategoryKey(_category) == "targets" && AuraTargets.Contains(item.Id) ? Loc.T("scanner.in_aura") : null;
            string text = Message.Join("\n", Message.Raw(item.SpokenName), Message.MaybeRaw(aura), Message.Raw(TargetPosition(item)),
                Message.Raw(Describe(item)), Message.Raw(position)).Resolve();
            SonarSystem.Review(item);
            if (NavigationCursor.FollowScanner)
            {
                NavigationCursor.ScannerTarget(item, text, position);
                return null;
            }
            return text;
        }

        private static string Describe(ScanItem target)
        {
            var details = new List<string>();
            var world = NavigationCursor.World;
            var handle = new EntityHandle(target.Id);
            var units = world.GetUnitCombatDBRo();
            if (!target.IsZone && world.GetEntityDBRo().GetEntityType(handle, false) == EntityType.Unit)
            {
                GameBufferSources.AddHealth(handle, world, details, false);
                GameBufferSources.AddStatuses(handle, world, details, !string.IsNullOrEmpty(units.GetPlayerId(handle)),
                    detailed: false);
                GameBufferSources.AddBossPhases(handle, world, details, upcomingOnly: true);
                if (!NavigationCursor.Aiming) details.Add(IncomingThreats.Compact(target.Id));
            }
            bool powerOrb = target.In("items.orbs");
            if (powerOrb) details.Add(target.State);
            details.Add(target.Description);
            if (!powerOrb) details.Add(target.State);
            return Message.Join("\n", details.Select(text => Message.Raw(text)).ToArray()).Resolve();
        }

        private static void WhereAmI()
        {
            Rebuild();
            var position = NavigationCursor.PlayerPosition.FixVec2ToVector3();
            Announce(Loc.T("scanner.position", new
            {
                eastWest = Spatial.Meters(Math.Abs(position.x)),
                eastWestDirection = Loc.T(position.x < 0 ? "scanner.direction.west" : "scanner.direction.east"),
                northSouth = Spatial.Meters(Math.Abs(position.z)),
                northSouthDirection = Loc.T(position.z < 0 ? "scanner.direction.south" : "scanner.direction.north"),
            }));
        }

        // Action keys must not silently pick a replacement when the focused object disappears.
        private static ScanItem FocusedTarget(bool alternateOrigin = false)
        {
            int? selected = Selection.Selected;
            Rebuild(alternateOrigin: alternateOrigin);
            if (!selected.HasValue || Selection.Selected != selected) return null;
            if (ScanTaxonomy.CategoryKey(_category) == "targets" && !ValidTargets.Contains(selected.Value)) return null;
            return _items.Find(item => item.Id == selected.Value);
        }

        private static void MoveToTarget()
        {
            if (_members != null)
            {
                var group = SameAim ? BindingGroup.Find().Find(g => g.Members.SequenceEqual(_members)) : null;
                if (group == null) { ClearGroup(); Announce(Loc.T("scanner.group_gone")); return; }
                NavigationCursor.Place(group.Pointer);
                NavigationCursor.FocusForReview();
                BindingPreview.RequestRead();
                return;
            }
            var target = FocusedTarget();
            if (target == null) { Announce(Loc.T("scanner.no_target")); return; }
            NavigationCursor.ScannerTarget(target);
        }

        private static void ReadTargetPosition(bool alternateOrigin = false)
        {
            var target = FocusedTarget(alternateOrigin);
            Announce(target == null ? Loc.T("scanner.no_target") : TargetPosition(target));
        }

        private static void DescribeTarget()
        {
            var target = FocusedTarget();
            Announce(target == null ? Loc.T("scanner.no_target")
                : WorldDescriptions.For(target) ?? Loc.T("world_description.none"));
        }

        // Measured to the nearest edge of the object, matching the scanner's distance order.
        private static string TargetPosition(ScanItem target)
        {
            if (target.IsHere) return Loc.T("scanner.here");
            var nearest = target.NearestPoint(_origin);
            return PositionReadout.Describe(nearest.x - _origin.x, nearest.z - _origin.z);
        }

        private static void Announce(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            _announcement = text;
            _widget.Focus(announce: false);
            _widget.Announce();
        }
    }
}
