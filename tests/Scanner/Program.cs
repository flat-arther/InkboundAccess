using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using InkboundAccess.Exploration;

// Exercise production spatial/selection code without loading Unity or the game process.
namespace InkboundAccess.Localization
{
    internal static class Loc
    {
        private static readonly Dictionary<string, string> Strings = JsonSerializer.Deserialize<Dictionary<string, string>>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ui.json")));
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
        var motion = new CursorMotion();
        motion.Advance(1, 0, .02);
        Equal(true, motion.X > 0 && motion.X < .08, "cursor responds within 20 ms with smoothed motion");
        double stopped = motion.X;
        motion.Advance(0, 0, 1);
        Equal(stopped, motion.X, "release stops immediately without lerp drift");
        var finalPositions = new List<double>();
        foreach (int fps in new[] { 30, 60, 144 })
        {
            var axis = new CursorMotion();
            var diagonal = new CursorMotion();
            for (int i = 0; i < fps * 2; i++)
            {
                axis.Advance(1, 0, 1.0 / fps);
                diagonal.Advance(1, 1, 1.0 / fps);
            }
            finalPositions.Add(axis.X);
            Equal(true, Math.Abs(axis.X - Math.Sqrt(diagonal.X * diagonal.X + diagonal.Z * diagonal.Z)) < 1e-9,
                "diagonal speed equals cardinal speed at " + fps + " fps");
        }
        Equal(true, Math.Abs(finalPositions[0] - finalPositions[2]) < 1e-9, "same cursor trajectory at 30 and 144 fps");
        // Both endpoints miss a tiny object, but the segment crosses it, including a grazing pass.
        Equal(true, CursorMotion.CircleEntry(0, 0, .5, 0, .25, .009, .01, out var fraction), "sweep detects narrow object between endpoints");
        Equal(true, fraction > 0 && fraction < 1, "swept crossing lies inside travelled segment");
        Equal(false, CursorMotion.CircleEntry(0, 0, .5, 0, .25, .02, .01, out fraction), "sweep does not announce nearby non-overlapping object");
        Equal(false, CursorMotion.CircleEntry(0, 0, .5, 0, .7, 0, .01, out fraction), "sweep does not extend beyond endpoint");
        Equal(true, CursorMotion.CircleEntry(0, 0, .5, 0, 0, 0, .01, out fraction), "sweep handles starting inside object");
        motion.Reset(12.5, -3);
        Equal(12.5, motion.X, "scanner/reset placement discards old interpolation target");
        Equal(-3.0, motion.Z, "reset preserves exact requested world position");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        var compass = new[] { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };
        for (int i = 0; i < compass.Length; i++)
        {
            double angle = i * Math.PI / 4;
            Equal(compass[i], Spatial.Direction(Math.Sin(angle) * 5, Math.Cos(angle) * 5), "compass octant " + i);
        }
        Equal("here", Spatial.Direction(0, 0), "same position");
        Equal("here", Spatial.Direction(0.02, -0.02), "near-coincident positions");
        Equal(5.0, Spatial.Distance(3, 4), "3-4-5 meters");
        Equal(0.5, Spatial.Distance(0.3, -0.4), "fractional meters");
        Equal("0.5 meters", Spatial.Meters(0.5), "retain half-meter distance");
        Equal("less than 0.1 meters", Spatial.Meters(0.049), "positive nearby distance must not read zero");
        Equal("1.0 meters", Spatial.Meters(1), "meters have no WotR feet conversion");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        Equal("0,5 meters", Spatial.Meters(0.5), "locale decimal formatting");

        var selection = new ScanSelection();
        var ids = new List<int> { 10, 20, 30 };
        Equal(0, selection.Browse(ids, 1), "first key reads nearest");
        Equal(1, selection.Browse(ids, 1), "next object");
        Equal(20, selection.Selected.Value, "target selected");
        ids = new List<int> { 30, 10, 20 };
        Equal(2, selection.Browse(ids, 0), "read after distance re-sort");
        Equal(20, selection.Selected.Value, "identity preserved through re-sort");
        Equal(0, selection.Browse(ids, 1), "forward wraps");
        Equal(2, selection.Browse(ids, -1), "backward wraps");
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

        Equal("units", ScanTaxonomy.Categories[0].Key, "Units is the character category root");
        Equal(3, ScanTaxonomy.Categories[0].Children.Count, "Units has three subcategories");
        Equal("units.characters", ScanTaxonomy.Categories[0].Children[0].Key, "Characters is under Units");
        Equal("units.players", ScanTaxonomy.Categories[0].Children[1].Key, "Players is under Units");
        Equal("units.enemies", ScanTaxonomy.Categories[0].Children[2].Key, "Enemies is under Units");
        Equal(false, Array.Exists(ScanTaxonomy.Categories, c => c.Key == "npcs"), "Characters is not a separate root");
        Equal(5, ScanTaxonomy.Categories.Length, "five main categories");
        Equal("travel", ScanTaxonomy.Categories[1].Key, "travel follows units");
        Equal("items", ScanTaxonomy.Categories[2].Key, "items and services follow travel");
        Equal("combat", ScanTaxonomy.Categories[3].Key, "combat and hazards precede environment");
        Equal("environment", ScanTaxonomy.Categories[4].Key, "environment last");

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
        Console.WriteLine("Passed " + _checks + " checks (cursor motion/sweeps, directions, meters, selection, taxonomy/localization).");
    }
}

