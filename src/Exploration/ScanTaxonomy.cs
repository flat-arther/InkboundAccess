using System.Collections.Generic;

namespace InkboundAccess.Exploration
{
    // Adapted from wotr-access ScanTaxonomy: a canonical two-level tree with implicit All entries.
    internal static class ScanTaxonomy
    {
        internal sealed class Node
        {
            public readonly string Key;
            public readonly List<Node> Children = new List<Node>();
            public Node(string key, params string[] children)
            {
                Key = key;
                foreach (string child in children) Children.Add(new Node(key + "." + child));
            }
        }

        public static readonly Node[] Categories =
        {
            new Node("units", "characters", "allies", "enemies"),
            new Node("travel", "portals", "choices", "passages"),
            new Node("items", "chests", "vestiges", "bindings", "stats", "loot", "healing",
                "orbs", "revival", "pickups", "merchants", "modifications", "services"),
            new Node("combat", "areas", "anchor", "ground", "blight", "telegraphs", "team", "auras", "spawns"),
            new Node("environment", "destructibles", "rooms", "other"),
            new Node("quests"),
            new Node("targets", "single", "groups"),
        };

        internal static int CategoryCount(bool inCombat) => Categories.Length + (inCombat ? 1 : 0);
        internal static int NormalizeCategory(int category, bool inCombat) =>
            category >= CategoryCount(inCombat) || (inCombat && CategoryKey(category) == "travel") ? 0 : category;
        internal static string CategoryKey(int category) => category == 0 ? null : Categories[category - 1].Key;

        internal static bool Includes(List<string> nodes, string key, bool isPlayer)
        {
            if (isPlayer && key != "units.allies") return false;
            return key == null || nodes.Contains(key) || nodes.Exists(n => Parent(n) == key);
        }

        internal static void ReviewCategory(string node, bool inCombat, out int category, out int subcategory)
        {
            if (inCombat && node == "units.characters") node = "targets.single";
            if (inCombat && node == "travel") node = "targets.groups";
            string parent = Parent(node);
            category = System.Array.FindIndex(Categories, entry => entry.Key == parent) + 1;
            subcategory = category == 0 ? 0 : Categories[category - 1].Children.FindIndex(child => child.Key == node) + 1;
        }

        public static string Parent(string key)
        {
            int dot = key.IndexOf('.');
            return dot < 0 ? key : key.Substring(0, dot);
        }
    }
}
