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
            new Node("travel", "portals", "choices"),
            new Node("items", "chests", "vestiges", "bindings", "stats", "loot", "healing",
                "orbs", "revival", "pickups", "merchants", "modifications", "services"),
            new Node("combat", "areas", "ground", "blight", "totems"),
            new Node("environment", "destructibles", "mechanisms", "other"),
        };

        public static string Parent(string key)
        {
            int dot = key.IndexOf('.');
            return dot < 0 ? key : key.Substring(0, dot);
        }
    }
}
