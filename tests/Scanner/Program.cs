using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using InkboundAccess.Exploration;

// Exercise production spatial/selection code without loading Unity or the game process.
namespace InkboundAccess.Localization
{
    internal static class Loc
    {
        private static readonly Dictionary<string, string> Strings = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "locale"), "*.json")
            .SelectMany(path => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        public static string T(string key, object args = null)
        {
            string text = Strings[key];
            if (args != null)
                foreach (var prop in args.GetType().GetProperties())
                    text = text.Replace("{" + prop.Name + "}", Convert.ToString(prop.GetValue(args), CultureInfo.CurrentCulture));
            return text;
        }
    }
}

internal static class Program
{
    private static int _checks;
    private static void Equal<T>(T expected, T actual, string scenario)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception(scenario + ": expected " + expected + ", got " + actual);
        _checks++;
    }
    public static void Main()
    {
        CheckInteractableLifecycle();
        foreach (var (east, north) in new[] { (0, 1), (0, -1), (1, 0), (-1, 0) })
        {
            var min = new ZoneBoundary.Point(10, 17);
            var max = new ZoneBoundary.Point(14, 29);
            var start = new ZoneBoundary.Point(12 - east * 2, 23 - north * 6);
            var end = new ZoneBoundary.Point(12 + east * 2, 23 + north * 6);
            var first = new PassageDestination.AudioEnds(min, max, east, north, false, false, false);
            var second = new PassageDestination.AudioEnds(min, max, east, north, false, true, true);
            Equal(start, first.Start.Value, "Source room hears centered bridge entrance");
            Equal(false, first.End.HasValue, "Source room excludes far end");
            Equal(end, second.End.Value, "Destination room hears its own entrance");
            Equal(false, second.Start.HasValue, "Destination room excludes far end");
            Equal(start, first.Beacon, "Room beacon matches source entrance");
            Equal(end, second.Beacon, "Return beacon matches destination entrance");
            foreach (bool back in new[] { false, true })
            {
                var crossing = new PassageDestination.AudioEnds(min, max, east, north, true, false, back);
                Equal(start, crossing.Start.Value, "Crossing retains source end");
                Equal(end, crossing.End.Value, "Crossing retains destination end");
                Equal(back ? start : end, crossing.Beacon, "Single beacon follows the named room");
            }
        }
        Equal(1, PassageDestination.RoomNumber(0), "first run room is one-based");
        Equal(13, PassageDestination.RoomNumber(12), "native numbering survives stage changes and old room pruning");
        Equal(0, PassageDestination.RoomNumber(-1), "missing native room is not assigned a number");
        Equal(2, PassageDestination.Resolve(1, 2, 1, null), "open entrance from source leads forward");
        Equal(1, PassageDestination.Resolve(1, 2, 2, null), "same entrance from new room leads back");
        Equal(0, PassageDestination.Resolve(1, 2, 3, null), "older nonadjacent entrance has no destination here");
        Equal(0, PassageDestination.Resolve(2, 3, 1, null), "later nonadjacent entrance has no destination here");
        Equal(2, PassageDestination.Resolve(1, 2, 0, -.1), "source half of bridge points forward");
        Equal(1, PassageDestination.Resolve(1, 2, 0, .1), "destination half of bridge points back");
        Equal(0, PassageDestination.Resolve(1, 2, 0, null), "unknown side does not invent a destination");
        Equal(0, PassageDestination.Resolve(0, 2, 1, null), "missing source does not invent room zero");
        Equal(0, PassageDestination.Resolve(2, 0, 2, null), "pruned destination is not reused");
        Equal(14, PassageDestination.Resolve(13, 14, 13, null), "room thirteen's forward passage leads to fourteen");
        Equal(13, PassageDestination.Resolve(13, 14, 14, null), "room fourteen's return passage leads to thirteen");
        Equal(0, PassageDestination.Resolve(12, 13, 14, null), "room fourteen excludes older passage");
        Equal(100, PassageDestination.Owner(150, new[] { 100, 200, 300 }), "old marker keeps its spawn room despite overlapping bounds");
        Equal(200, PassageDestination.Owner(250, new[] { 300, 100, 200 }), "spawn ownership does not depend on enumeration order");
        Equal(-1, PassageDestination.Owner(50, new[] { 100, 200 }), "pruned marker has no owner");
        CheckCursorLeash();
        CheckCursorAnchor();
        CheckPolarMotion();
        CheckZoneBoundaries();
        foreach (bool fine in new[] { false, true })
        {
            float step = fine ? .1f : .5f;
            var gridOffsets = new[] { (0f, step), (0f, -step), (-step, 0f), (step, 0f) };
            for (int direction = 0; direction < gridOffsets.Length; direction++)
            {
                CursorMotion.GridOffset(direction, fine, out float x, out float z);
                Equal(gridOffsets[direction], (x, z), $"grid direction {direction} advances by {step} m");
            }
        }
        // Both endpoints miss a tiny object, but the segment crosses it, including a grazing pass.
        Equal(true, CursorMotion.CircleEntry(0, 0, .5, 0, .25, .009, .01, out var fraction), "sweep detects narrow object between endpoints");
        Equal(true, fraction > 0 && fraction < 1, "swept crossing lies inside travelled segment");
        Equal(false, CursorMotion.CircleEntry(0, 0, .5, 0, .25, .02, .01, out fraction), "sweep does not announce nearby non-overlapping object");
        Equal(false, CursorMotion.CircleEntry(0, 0, .5, 0, .7, 0, .01, out fraction), "sweep does not extend beyond endpoint");
        Equal(true, CursorMotion.CircleEntry(0, 0, .5, 0, 0, 0, .01, out fraction), "sweep handles starting inside object");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        var compass = new[] { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };
        var shortened = new[] { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        for (int i = 0; i < compass.Length; i++)
        {
            double angle = i * Math.PI / 4;
            Equal(compass[i], Spatial.Direction(Math.Sin(angle) * 5, Math.Cos(angle) * 5), "compass octant " + i);
            Equal(shortened[i], Spatial.Direction(Math.Sin(angle) * 5, Math.Cos(angle) * 5, true), "shortened compass octant " + i);
        }
        Equal("here", Spatial.Direction(0, 0), "same position");
        Equal("here", Spatial.Direction(0.02, -0.02), "near-coincident positions");
        Equal(5.0, Spatial.Distance(3, 4), "3-4-5 meters");
        Equal(0.5, Spatial.Distance(0.3, -0.4), "fractional meters");
        Equal("0.5 meters", Spatial.Meters(0.5), "retain half-meter distance");
        Equal("less than 0.1 meters", Spatial.Meters(0.049), "positive nearby distance must not read zero");
        Equal("1.0 meters", Spatial.Meters(1), "meters have no WotR feet conversion");
        const bool coordinates = true;
        Equal("2, 3", Spatial.RelativePosition(2, 3, coordinates, false), "east then north, without trailing zeros");
        Equal("-3, 2", Spatial.RelativePosition(-3, 2, coordinates, true), "west is negative");
        Equal("3, -1.2", Spatial.RelativePosition(3, -1.24, coordinates, true), "south is negative and retains tenths");
        Equal("-4, 0", Spatial.RelativePosition(-4, -.04, coordinates, true), "render the rounded axis as zero");
        Equal("0, 0.1", Spatial.RelativePosition(0, .05, coordinates, true), "round a half-tenth away from zero");
        Equal("here", Spatial.RelativePosition(.04, -.04, coordinates, true), "both axes round to zero");
        Equal("5.0 meters NE", Spatial.RelativePosition(3, 4, coordinates: false, shortened: true), "short compass readout");
        Equal("5.0 meters northeast", Spatial.RelativePosition(3, 4, coordinates: false, shortened: false), "full compass readout");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        Equal("0,5 meters", Spatial.Meters(0.5), "locale decimal formatting");
        Equal("-4, 5,3", Spatial.RelativePosition(-4, 5.34, coordinates, true), "locale decimal formatting for coordinates");

        var selection = new ScanSelection();
        var ids = new List<int> { 10, 20, 30 };
        Equal(0, selection.Browse(ids, 1), "first key reads nearest");
        Equal(1, selection.Browse(ids, 1), "next object");
        Equal(20, selection.Selected.Value, "target selected");
        ids = new List<int> { 30, 10, 20 };
        Equal(2, selection.Browse(ids, 0), "read after distance re-sort");
        Equal(20, selection.Selected.Value, "identity preserved through re-sort");
        Equal(0, selection.Browse(ids, 1), "forward wraps");
        Equal(true, selection.Wrapped, "forward wrap reported");
        Equal(2, selection.Browse(ids, -1), "backward wraps");
        Equal(true, selection.Wrapped, "backward wrap reported");
        Equal(2, selection.Browse(ids, 0), "reread");
        Equal(false, selection.Wrapped, "reread does not wrap");
        ids.Remove(20);
        Equal(1, selection.Browse(ids, 1), "removed target selects successor without skipping");
        Equal(10, selection.Selected.Value, "replacement target");
        ids.Clear();
        Equal(-1, selection.Browse(ids, 1), "empty list");
        Equal(false, selection.Selected.HasValue, "empty clears identity");
        ids.Add(40);
        Equal(0, selection.Browse(ids, -1), "first object after empty list");
        selection.Reset();
        Equal(false, selection.Selected.HasValue, "area/category reset");

        ids = new List<int> { 10, 20, 30 };
        Equal(2, selection.Review(ids, -1), "backward review enters at farthest");
        Equal(false, selection.Wrapped, "review entry does not wrap");
        Equal(1, selection.Review(ids, -1), "backward review continues from selection");
        Equal(2, selection.Review(ids, 1), "forward review continues from selection");
        Equal(0, selection.Review(ids, 1), "review wraps forward");
        Equal(0, selection.Review(new List<int> { 40, 50 }, 1), "different group starts at nearest");
        Equal(2, selection.Review(ids, -1), "different group backward starts at farthest");
        Equal(2, selection.Browse(ids, 0), "read retains reviewed selection");
        Equal(0, selection.Browse(ids, 1), "normal browsing continues after review");
        Equal(-1, selection.Review(new List<int>(), -1), "empty review clears selection");
        Equal(false, selection.Selected.HasValue, "empty review clears identity");

        Equal("units", ScanTaxonomy.Categories[0].Key, "Units is the character category root");
        var allyNodes = new List<string> { "units.allies" };
        Equal(false, ScanTaxonomy.Includes(allyNodes, "units", true), "Player alone cannot make Units browsable");
        Equal(false, ScanTaxonomy.Includes(allyNodes, null, true), "All excludes the local player");
        Equal(true, ScanTaxonomy.Includes(allyNodes, "units.allies", true), "Direct Allies review includes the player");
        Equal(true, ScanTaxonomy.Includes(allyNodes, "units", false), "A teammate makes Units browsable");
        Equal(true, ScanTaxonomy.Includes(new List<string> { "units.enemies" }, "units", false), "An enemy makes Units browsable");
        var progressRead = new InkboundAccess.Screens.QuestProgress(3, 5, false, false, true);
        Equal(null, progressRead.StatusKey, "partial objective has no status, like the native HUD");
        Equal(3, progressRead.Current, "partial progress stays current");
        Equal(true, progressRead.ShowCount, "visible native progress is readable");
        progressRead = new InkboundAccess.Screens.QuestProgress(9, 5, false, false, true);
        Equal("quests.complete", progressRead.StatusKey, "over-complete objective is complete");
        Equal(5, progressRead.Current, "reported progress is capped at native requirement");
        Equal(false, new InkboundAccess.Screens.QuestProgress(3, 5, false, true, true).ShowCount, "hidden objectives do not leak counts");
        Equal(false, new InkboundAccess.Screens.QuestProgress(3, 5, false, false, false).ShowCount, "native hidden counts remain hidden");
        progressRead = new InkboundAccess.Screens.QuestProgress(5, 5, true, false, true);
        Equal("quests.blocked", progressRead.StatusKey, "completion blocker wins even after reaching count");
        Equal(false, progressRead.ShowCount, "blocked HUD line suppresses progress count");
        Equal("quests.complete", new InkboundAccess.Screens.QuestProgress(0, 0, false, false, false).StatusKey, "zero requirement follows native completion comparison");
        Equal(3, ScanTaxonomy.Categories[0].Children.Count, "Units has three subcategories");
        Equal("units.characters", ScanTaxonomy.Categories[0].Children[0].Key, "Characters is under Units");
        Equal("units.allies", ScanTaxonomy.Categories[0].Children[1].Key, "Allies is under Units");
        Equal("units.enemies", ScanTaxonomy.Categories[0].Children[2].Key, "Enemies is under Units");
        Equal(false, Array.Exists(ScanTaxonomy.Categories, c => c.Key == "npcs"), "Characters is not a separate root");
        Equal(6, ScanTaxonomy.Categories.Length, "six main categories");
        Equal("travel", ScanTaxonomy.Categories[1].Key, "travel follows units");
        Equal(false, ScanTaxonomy.Categories[1].Children.Exists(c => c.Key.EndsWith(".rooms")), "travel excludes rooms");
        Equal(true, ScanTaxonomy.Categories[1].Children.Exists(c => c.Key == "travel.passages"), "travel includes passages");
        Equal(true, ScanTaxonomy.Categories[4].Children.Exists(c => c.Key == "environment.rooms"), "environment includes rooms");
        Equal("items", ScanTaxonomy.Categories[2].Key, "items and services follow travel");
        Equal("combat", ScanTaxonomy.Categories[3].Key, "combat and hazards precede environment");
        Equal("environment", ScanTaxonomy.Categories[4].Key, "environment follows combat");
        Equal("quests", ScanTaxonomy.Categories[5].Key, "quest interactions follows environment");
        Equal(7, ScanTaxonomy.CategoryCount(false), "exploration has Everything and six categories");
        Equal(8, ScanTaxonomy.CategoryCount(true), "aiming adds a category even without eligible units");
        int validCategory = ScanTaxonomy.ValidTargetsCategory;
        ScanTaxonomy.ReviewCategory("units.characters", true, out int reviewCategory, out int reviewChild);
        Equal(validCategory, reviewCategory, "character review switches to valid targets while aiming");
        Equal(0, reviewChild, "valid target review clears the previous subcategory");
        ScanTaxonomy.ReviewCategory("units.characters", false, out reviewCategory, out reviewChild);
        Equal("units.characters", ScanTaxonomy.Categories[reviewCategory - 1].Children[reviewChild - 1].Key, "character review outside aiming");
        ScanTaxonomy.ReviewCategory("units.enemies", true, out reviewCategory, out reviewChild);
        Equal("units.enemies", ScanTaxonomy.Categories[reviewCategory - 1].Children[reviewChild - 1].Key, "enemy review remains available while aiming");
        Equal("validTargets", ScanTaxonomy.CategoryKey(validCategory), "aiming category is after quest interactions");
        for (int flags = 0; flags < 64; flags++)
        {
            var expected = QuestMarkerKind.None;
            for (int bit = 0; bit < 6; bit++)
                if ((flags & (1 << bit)) != 0) { expected = (QuestMarkerKind)(bit + 1); break; }
            Equal(expected, QuestMarkerPriority.Select((flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0,
                (flags & 8) != 0, (flags & 16) != 0, (flags & 32) != 0), "native marker precedence combination " + flags);
        }
        foreach (QuestMarkerKind kind in Enum.GetValues(typeof(QuestMarkerKind)))
            if (kind != QuestMarkerKind.None)
                Equal(false, string.IsNullOrWhiteSpace(InkboundAccess.Localization.Loc.T("quests.marker." + kind)), "marker localization " + kind);
        Equal("Valid targets", InkboundAccess.Localization.Loc.T("scanner.category.validTargets"), "dynamic category has localized label");
        Equal(validCategory, ScanTaxonomy.NormalizeCategory(validCategory, true), "empty valid category remains while aiming");
        Equal(0, ScanTaxonomy.NormalizeCategory(validCategory, false), "leaving aim returns removed category to Everything");
        Equal(1, ScanTaxonomy.NormalizeCategory(1, false), "leaving aim preserves ordinary category");
        Equal((string)null, ScanTaxonomy.CategoryKey(0), "Everything has no category filter");

        var leaves = new HashSet<string>();
        foreach (var category in ScanTaxonomy.Categories)
        {
            InkboundAccess.Localization.Loc.T("scanner.category." + category.Key);
            foreach (var child in category.Children)
            {
                leaves.Add(child.Key);
                Equal(category.Key, ScanTaxonomy.Parent(child.Key), "subcategory parent");
                InkboundAccess.Localization.Loc.T("scanner.category." + child.Key);
            }
        }
        var authored = JsonSerializer.Deserialize<Dictionary<string, string>>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "scanner-interactables.json")));
        foreach (var category in new HashSet<string>(authored.Values))
            Equal(true, leaves.Contains(category), "authored interactables remain reachable: " + category);
        Console.WriteLine("Passed " + _checks + " checks (interaction lifecycle, cursor motion/sweeps, directions, meters, selection, taxonomy/localization, quest progress and marker priority).");
    }

    private static void CheckInteractableLifecycle()
    {
        Equal(true, InteractableLifecycle.IsSpent("NPC_Deco_FSM", "HiddenState", false), "completed Listen is excluded");
        Equal(false, InteractableLifecycle.IsSpent("NPC_Deco_FSM", "NpcDialogState", true), "active lore dialogue remains available");
        Equal(false, InteractableLifecycle.IsSpent("NPC_Standard_FSM", "IdleState", false), "unavailable reusable NPC is retained");
        Equal(true, InteractableLifecycle.IsSpent("Potion_Interactable_FSM", "DisabledState", false), "claimed potion supply is excluded");
        Equal(false, InteractableLifecycle.IsSpent("Potion_Interactable_FSM", "ActivatedState", true), "activated potion supply is still usable");
        Equal(true, InteractableLifecycle.IsSpent("Destructible_FSM", "DestroyedState", false), "broken object is excluded despite retained collision");
        Equal(false, InteractableLifecycle.IsSpent("Destructible_FSM", "IntactState", true), "restored intact breakable returns");
        foreach (string machine in new[] { "ItemDraft_Instanced_FSM", "ChestOpen_Instanced_FSM", "SpawnLoot_Instanced_PREnable_FSM",
            "AbilityDraft_Free_FSM", "AbilityDraft_Costed_FSM", "AbilityUpgradeDraft_Free_FSM",
            "AbilityAscensionDraft_Costed_FSM", "InventoryModification_FSM" })
            Equal(true, InteractableLifecycle.IsSpent(machine, "ActivatedState", false), "completed reward/service excluded: " + machine);
        Equal(false, InteractableLifecycle.IsSpent("AbilityDraft_Costed_FSM", "PurchasedState", true), "purchased unfinished tuner stays");
        Equal(false, InteractableLifecycle.IsSpent("AbilityAscensionDraft_Free_FSM", "DisabledState", false), "temporarily disabled ascension stays");
        Equal(false, InteractableLifecycle.IsSpent("InventoryModification_FSM", "IdleState", true), "cancelled extractor stays usable");
        Equal(false, InteractableLifecycle.IsSpent("InventoryModification_UnlimitedUses_FSM", "IdleState", true), "repeatable service stays");
        Equal(true, InteractableLifecycle.IsSpent("Vault_Shared_ItemGatedTake_FSM", "OpenedState", false), "consumed gated vault excluded");
        Equal(false, InteractableLifecycle.IsSpent("Vault_Shared_ItemGatedTake_FSM", "LockedState", true), "locked vault stays discoverable");
        Equal(true, InteractableLifecycle.IsSpent("InkOrb_Shared_PRGated_FSM", "OpenedState", false), "opened fading vault excluded");
        Equal(false, InteractableLifecycle.IsSpent("ChunkChoice_FSM", "OpenedState", false), "opened travel passage retained");
        Equal(true, InteractableLifecycle.IsSpent("CombatStart_FSM", "OpenedState", false), "accepted Begin Combat marker excluded");
        Equal(true, InteractableLifecycle.IsSpent("CombatStart_FSM", "InactiveState", false), "unavailable Begin Combat marker excluded");
        Equal(false, InteractableLifecycle.IsSpent("CombatStart_FSM", "IdleState", true), "unstarted or restored Begin Combat marker retained");
        Equal(false, InteractableLifecycle.IsSpent("CombatStart_FSM", "TargetedState", true), "usable targeted combat marker retained");
        Equal(false, InteractableLifecycle.IsSpent("CombatStart_FSM", "OpenedState", true), "native reusable combat marker takes precedence");
        Equal(false, InteractableLifecycle.IsSpent("Unknown_FSM", "ActivatedState", false), "unknown lifecycle not guessed");
        Equal(false, InteractableLifecycle.IsSpent(null, null, false), "missing lifecycle not guessed");
        Equal(false, InteractableLifecycle.IsSpent("InventoryModification_UnlimitedUses_FSM", "ActivatedState", true), "native usable state takes precedence");
    }

    private static void CheckZoneBoundaries()
    {
        var center = new ZoneBoundary.Point(10, 20);
        Equal(true, ZoneBoundary.InCircle(center, center, 5), "circle center is here despite distant edge");
        Equal(true, ZoneBoundary.InCircle(new ZoneBoundary.Point(10, 25), center, 5), "circle boundary is here");
        Equal(false, ZoneBoundary.InCircle(new ZoneBoundary.Point(10, 25.01), center, 5), "outside circle is not here");
        Equal(false, ZoneBoundary.InRing(center, center, 3, 8), "ring hole is not here");
        Equal(true, ZoneBoundary.InRing(new ZoneBoundary.Point(10, 24), center, 3, 8), "inside ring is here");
        Equal(true, ZoneBoundary.InRing(new ZoneBoundary.Point(10, 23), center, 3, 8), "ring inner boundary is here");
        Equal(false, ZoneBoundary.InRing(new ZoneBoundary.Point(10, 29), center, 3, 8), "outside ring is not here");
        CheckPoint(10, 25, ZoneBoundary.Circle(new ZoneBoundary.Point(10, 30), center, 5), "circle outside");
        CheckPoint(10, 25, ZoneBoundary.Circle(new ZoneBoundary.Point(10, 21), center, 5), "circle inside goes to boundary");
        CheckPoint(10, 25, ZoneBoundary.Circle(center, center, 5), "circle center has deterministic nearest edge");
        CheckPoint(10, 25, ZoneBoundary.Circle(new ZoneBoundary.Point(10, 25), center, 5), "already on circle edge");
        CheckPoint(10, 23, ZoneBoundary.Ring(new ZoneBoundary.Point(10, 24), center, 3, 8), "ring inside picks inner edge");
        CheckPoint(10, 28, ZoneBoundary.Ring(new ZoneBoundary.Point(10, 27), center, 3, 8), "ring inside picks outer edge");
        CheckPoint(10, 23, ZoneBoundary.Ring(new ZoneBoundary.Point(10, 21), center, 3, 8), "ring hole picks inner edge");
        var start = new ZoneBoundary.Point(0, 0); var end = new ZoneBoundary.Point(10, 0);
        Equal(true, ZoneBoundary.InRectangle(new ZoneBoundary.Point(5, 1), start, end, 4), "rectangle inside is here");
        Equal(false, ZoneBoundary.InRectangle(new ZoneBoundary.Point(11, 0), start, end, 4), "rectangle past cap is not here");
        Equal(false, ZoneBoundary.InRectangle(new ZoneBoundary.Point(5, 2.01), start, end, 4), "rectangle past side is not here");
        CheckPoint(5, 2, ZoneBoundary.Rectangle(new ZoneBoundary.Point(5, 9), start, end, 4), "rectangle side");
        CheckPoint(10, 2, ZoneBoundary.Rectangle(new ZoneBoundary.Point(12, 4), start, end, 4), "rectangle corner");
        CheckPoint(0, 0, ZoneBoundary.Rectangle(new ZoneBoundary.Point(1, 0), start, end, 4), "rectangle inside nearest end cap");
        CheckPoint(5, 2, ZoneBoundary.Rectangle(new ZoneBoundary.Point(5, 1), start, end, 4), "rectangle inside nearest side");
        CheckPoint(5, 5, ZoneBoundary.Rectangle(new ZoneBoundary.Point(8, 2), start,
            new ZoneBoundary.Point(10, 10), 0), "rotated degenerate rectangle");
        var facing = new ZoneBoundary.Point(1, 0);
        Equal(true, ZoneBoundary.InSector(new ZoneBoundary.Point(3, 1), start, facing, 2, 5, 90), "cone inside is here");
        Equal(false, ZoneBoundary.InSector(new ZoneBoundary.Point(1, 0), start, facing, 2, 5, 90), "cone inner hole is not here");
        Equal(false, ZoneBoundary.InSector(new ZoneBoundary.Point(1, 3), start, facing, 0, 5, 90), "outside cone angle is not here");
        Equal(false, ZoneBoundary.InSector(new ZoneBoundary.Point(6, 0), start, facing, 0, 5, 90), "past cone arc is not here");
        Equal(true, ZoneBoundary.InSector(new ZoneBoundary.Point(-3, 0), start, facing, 0, 5, 360), "full circle contains behind caster");
        Equal("here", InkboundAccess.Localization.Loc.T("scanner.here"), "here is a standalone position field");
        Equal("8 meters northeast", InkboundAccess.Localization.Loc.T("scanner.target_position",
            new { distance = "8 meters", direction = "northeast" }), "position reads distance before direction");
        Equal("2 of 3", InkboundAccess.Localization.Loc.T("scanner.item_index",
            new { index = 2, count = 3 }), "list position is separate from the label and distance");
        CheckPoint(5, 0, ZoneBoundary.Sector(new ZoneBoundary.Point(7, 0), start, facing, 0, 5, 90), "cone outer arc");
        CheckPoint(2, 2, ZoneBoundary.Sector(new ZoneBoundary.Point(1, 3), start, facing, 0, 5, 90), "cone side outside");
        CheckPoint(1.5, 1.5, ZoneBoundary.Sector(new ZoneBoundary.Point(2, 1), start, facing, 0, 5, 90), "cone inside nearest side");
        CheckPoint(2, 0, ZoneBoundary.Sector(new ZoneBoundary.Point(1, 0), start, facing, 2, 5, 90), "cone minimum range hole");
        CheckPoint(5 / Math.Sqrt(2), 5 / Math.Sqrt(2), ZoneBoundary.Sector(new ZoneBoundary.Point(0, 8), start,
            facing, 0, 5, 90), "cone outside past arc endpoint");
        CheckPoint(-5, 0, ZoneBoundary.Sector(new ZoneBoundary.Point(-4, 0), start, facing, 0, 5, 360), "full circle cone has no radial seam");
        CheckPoint(-5, 0, ZoneBoundary.Sector(new ZoneBoundary.Point(-7, 0), start,
            new ZoneBoundary.Point(-1, 0), 0, 5, 90), "cone heading wraps at pi");
    }

    private static void CheckPoint(double x, double z, ZoneBoundary.Point actual, string scenario)
    {
        Equal(true, Math.Abs(x - actual.X) < 1e-8 && Math.Abs(z - actual.Z) < 1e-8,
            scenario + " (got " + actual.X + ", " + actual.Z + ")");
    }

    private static void CheckCursorAnchor()
    {
        var anchor = new CursorAnchor();
        Equal(true, anchor.FollowsPlayer, "unused cursor follows character");
        anchor.Hold();
        Equal(false, anchor.FollowsPlayer, "starting aim freezes its ground point");
        anchor.Place(42);
        Equal((int?)42, anchor.TargetId, "explicit unit placement attaches by stable identity");
        anchor.Hold();
        Equal((int?)42, anchor.TargetId, "changing binding preserves selected unit");
        anchor.Place();
        Equal(false, anchor.TargetId.HasValue, "manual adjustment releases unit tracking");
        Equal(false, anchor.FollowsPlayer, "manual adjustment stays placed when walking");
        anchor.Place(42);
        anchor.EndAim();
        Equal(false, anchor.TargetId.HasValue, "ending aim releases target");
        Equal(false, anchor.FollowsPlayer, "ending aim retains last world position");
        anchor.Reset();
        Equal(true, anchor.FollowsPlayer, "recenter resumes character following");
        Equal(false, anchor.TargetId.HasValue, "recenter clears target identity");
    }

    private static void CheckCursorLeash()
    {
        var leash = new CursorLeash();
        double x = 30, z = 0;
        leash.Reset(0, 0, 1, -1);
        Equal(false, leash.Update(0, 0, 1, 1, -1, false, false, 12, ref x, ref z), "manual distant placement stays while player stationary");
        Equal(true, leash.Update(1, 0, 1, 1, -1, false, false, 12, ref x, ref z), "walking engages leash");
        Equal(13.0, x, "leash preserves bearing at twelve meters");
        Equal(false, leash.Update(2, 0, 1, 1, -1, false, false, 12, ref x, ref z), "near cursor stays fixed");
        x = 40;
        Equal(false, leash.Update(3, 0, 1, 1, -1, false, true, 12, ref x, ref z), "aim/travel protects deliberate destination");
        Equal(40.0, x, "protected destination unchanged");
        Equal(false, leash.Update(3, 0, 1, 1, -1, false, false, 12, ref x, ref z), "ending protection alone does not move cursor");
        Equal(true, leash.Update(4, 0, 1, 1, -1, false, false, 12, ref x, ref z), "next walk resumes leash");
        Equal(16.0, x, "resumed leash position");
        x = 9; z = 12;
        leash.Reset(0, 0, 1, -1);
        leash.Update(1, 0, 1, 1, -1, false, false, 12, ref x, ref z);
        Equal(true, Math.Abs(Math.Sqrt((x - 1) * (x - 1) + z * z) - 12) < 1e-9, "diagonal leash uses radial distance");
        x = 0; z = 0;
        leash.Reset(10, 0, 1, -1);
        Equal(false, leash.Update(11, 0, -1, 1, -1, false, false, 12, ref x, ref z), "bridge does not count as new room");
        Equal(true, leash.Update(12, 0, 2, 1, -1, false, false, 12, ref x, ref z), "entering another room returns old-room cursor");
        Equal(12.0, x, "room reset lands at player");
        x = 40;
        leash.Reset(10, 0, 1, -1);
        Equal(false, leash.Update(12, 0, 2, 2, -1, false, false, 12, ref x, ref z), "cursor already in entered room is preserved");
        leash.Reset(10, 0, 1, -1);
        Equal(false, leash.Update(12, 0, 2, 1, -1, false, true, 12, ref x, ref z), "travel protects placement across rooms");
        Equal(true, leash.Update(12, 0, 2, 1, 36, false, true, 12, ref x, ref z), "combat entry overrides placement protection");
        Equal(12.0, x, "combat starts cursor at player");
        x = 20;
        Equal(false, leash.Update(12, 0, 2, 2, 36, false, false, 12, ref x, ref z), "same combat does not repeatedly reset cursor");
        Equal(true, leash.Update(12, 0, 2, 2, 36, true, true, 12, ref x, ref z), "native teleport overrides aiming/travel even without displacement");
        Equal(12.0, x, "teleport reset lands at player");
    }

    private static void CheckPolarMotion()
    {
        Func<PolarCursorMotion, double> radius = p => Math.Sqrt(p.X * p.X + p.Z * p.Z);
        var polar = new PolarCursorMotion();
        polar.Reset(0, 5);
        for (int i = 0; i < 3; i++) polar.Step(1, 0, 0, 0, CursorStep.Normal);
        Equal(true, Math.Abs(polar.X - 5) < 1e-9 && Math.Abs(polar.Z) < 1e-9, "three turns face east");
        Equal(true, Math.Abs(radius(polar) - 5) < 1e-9, "turning preserves radius");
        polar.Step(0, 1, 0, 0, CursorStep.Normal);
        Equal(true, Math.Abs(polar.X - 6) < 1e-9, "normal outward step is one metre");
        polar.Step(0, -1, 0, 0, CursorStep.Fine);
        Equal(true, Math.Abs(polar.X - 5.5) < 1e-9, "fine inward step is 0.5 metres");
        polar.Step(-1, 0, 0, 0, CursorStep.Fine);
        Equal(true, Math.Abs(polar.Heading * 180 / Math.PI - 85) < 1e-9, "fine turn is five degrees");
        polar.Step(1, 0, 0, 0, CursorStep.Precise);
        Equal(true, Math.Abs(polar.Heading * 180 / Math.PI - 86) < 1e-9 && Math.Abs(radius(polar) - 5.5) < 1e-9,
            "precise turn is one degree and preserves radius");
        polar.Step(0, 1, 0, 0, CursorStep.Precise);
        Equal(true, Math.Abs(radius(polar) - 5.6) < 1e-9 && Math.Abs(polar.Heading * 180 / Math.PI - 86) < 1e-9,
            "precise outward step is 0.1 metres and preserves bearing");
        polar.Step(0, -1, 0, 0, CursorStep.Precise);
        polar.Step(-1, 0, 0, 0, CursorStep.Precise);
        Equal(true, Math.Abs(radius(polar) - 5.5) < 1e-9 && Math.Abs(polar.Heading * 180 / Math.PI - 85) < 1e-9,
            "precise steps reverse exactly");
        for (int i = 0; i < 10; i++) polar.Step(0, -1, 0, 0, CursorStep.Normal);
        Equal(0.0, radius(polar), "inward steps never cross the caster");
        double remembered = polar.Heading;
        polar.Step(0, 1, 0, 0, CursorStep.Normal);
        Equal(true, Math.Abs(polar.Heading - remembered) < 1e-9 && Math.Abs(radius(polar) - 1) < 1e-9, "outward from caster retains bearing");
        polar.Step(0, -1, 0, 0, CursorStep.Normal);
        Equal(true, polar.Step(1, 0, 0, 0, CursorStep.Normal), "turning at zero radius signals speech change");
        remembered = polar.Heading;
        polar.Step(0, 1, 0, 0, CursorStep.Normal);
        Equal(true, Math.Abs(polar.Heading - remembered) < 1e-9, "outward step uses turn made at caster");
        for (int i = 0; i < 48; i++) polar.Step(-1, 0, 0, 0, CursorStep.Normal);
        Equal(true, polar.Heading >= -Math.PI && polar.Heading <= Math.PI, "multiple revolutions retain normalized bearing");
        polar.Reset(10, 35);
        polar.Constrain(10, 20, 2, 6);
        Equal(26.0, polar.Z, "distant placement clamps around offset casting origin");
        for (int i = 0; i < 100; i++) polar.Step(0, 1, 10, 20, CursorStep.Normal, 2, 6);
        Equal(26.0, polar.Z, "outward steps stop at placement limit");
        for (int i = 0; i < 100; i++) polar.Step(0, -1, 10, 20, CursorStep.Normal, 2, 6);
        Equal(22.0, polar.Z, "inward steps respect minimum placement distance");
        polar.Reset(5, 0);
        polar.Constrain(0, 0, 0, 6);
        polar.RelativeDirection(0, 1, out double walkX, out double walkZ);
        Equal(true, Math.Abs(walkX - 1) < 1e-9 && Math.Abs(walkZ) < 1e-9, "forward follows east-facing aim");
        polar.RelativeDirection(1, 0, out walkX, out walkZ);
        Equal(true, Math.Abs(walkX) < 1e-9 && Math.Abs(walkZ + 1) < 1e-9, "right strafes south from east-facing aim");
        polar.RelativeDirection(0, -1, out walkX, out walkZ);
        Equal(true, Math.Abs(walkX + 1) < 1e-9 && Math.Abs(walkZ) < 1e-9, "backward opposes aim");
        polar.Reset(0, 0);
        polar.Constrain(0, 0, 0, 6);
        polar.RelativeDirection(-1, 0, out walkX, out walkZ);
        Equal(true, Math.Abs(walkX) < 1e-9 && Math.Abs(walkZ - 1) < 1e-9, "zero radius remembers facing");
        double gridX = 10, gridZ = 20;
        CursorMotion.ClampRadius(ref gridX, ref gridZ, 10, 20, 2, 6, Math.PI / 2);
        Equal(true, Math.Abs(gridX - 12) < 1e-9 && Math.Abs(gridZ - 20) < 1e-9,
            "minimum range placement at origin follows remembered facing");
        gridX = 10; gridZ = 25;
        for (int i = 0; i < 80; i++)
        {
            CursorMotion.GridOffset(3, false, out float x, out float z);
            gridX += x; gridZ += z;
            CursorMotion.ClampRadius(ref gridX, ref gridZ, 10, 20, 0, 6, 0);
            if (Math.Sqrt(Math.Pow(gridX - 10, 2) + Math.Pow(gridZ - 20, 2)) > 6.000001)
                throw new Exception("Grid aiming escaped placement radius during held movement");
        }
        Equal(true, Math.Abs(Math.Sqrt(Math.Pow(gridX - 10, 2) + Math.Pow(gridZ - 20, 2)) - 6) < 1e-9,
            "repeated grid steps stay at the ability limit");
        gridX = 100; gridZ = -80;
        CursorMotion.ClampRadius(ref gridX, ref gridZ, 10, 20, 0, 6, 0);
        Equal(true, Math.Sqrt(Math.Pow(gridX - 10, 2) + Math.Pow(gridZ - 20, 2)) <= 6.000001,
            "scanner placement clamps distant aim before publishing position");
        Equal(false, CursorMotion.ClampRadius(ref gridX, ref gridZ, 10, 20, 0, double.PositiveInfinity, 0),
            "native unlimited targeting remains unrestricted");
    }
}

