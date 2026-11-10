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
            new Node("units", "characters", "players", "enemies"),
            new Node("travel", "portals", "choices", "rooms", "passages"),
            new Node("items", "chests", "vestiges", "bindings", "stats", "loot", "healing",
                "orbs", "revival", "pickups", "merchants", "modifications", "services"),
            new Node("combat", "areas", "anchor", "ground", "blight", "totems", "telegraphs", "team", "auras", "spawns"),
            new Node("environment", "destructibles", "mechanisms", "other"),
            new Node("quests"),
        };

        internal static int ValidTargetsCategory => Categories.Length + 1;
        internal static int CategoryCount(bool aiming) => Categories.Length + 1 + (aiming ? 1 : 0);
        internal static int NormalizeCategory(int category, bool aiming) => category >= CategoryCount(aiming) ? 0 : category;
        internal static string CategoryKey(int category) => category == 0 ? null
            : category == ValidTargetsCategory ? "validTargets" : Categories[category - 1].Key;

        public static string Parent(string key)
        {
            int dot = key.IndexOf('.');
            return dot < 0 ? key : key.Substring(0, dot);
        }
    }
}
