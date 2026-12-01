using System;
using System.Collections.Generic;

namespace InkboundAccess.Tutorials
{
    // Tutorials outside the guided lessons, each shown once, and the order of all tutorials in Help.
    internal static class TutorialCatalog
    {
        internal static readonly string[] Popups =
        {
            "panels", "tables", "reviewbuffers", "aimingmodes", "areaattacks", "hazardaudio",
            "groundhazards", "crit", "vestiges", "stats", "fish", "multiplayer",
            "managingitems", "managingtrinkets", "trackingquests", "tabs", "pings"
        };

        /// <summary>Every tutorial in Help, by group.</summary>
        internal static readonly KeyValuePair<string, string[]>[] HelpGroups =
        {
            Group("prologue", "Walk", "FindNpc", "ApproachNpc", "FindExit", "CombatIntro", "Movement", "FindEnemy",
                "Equipment", "Aim", "Will", "EndTurn", "WatchHealth", "CollectOrb", "FinishCombat"),
            Group("combat", "aimingmodes", "areaattacks", "hazardaudio", "groundhazards", "crit"),
            Group("screens", "panels", "tabs", "tables", "reviewbuffers", "managingitems", "vestiges", "fish", "stats",
                "managingtrinkets", "trackingquests"),
            Group("multiplayer", "multiplayer", "pings"),
        };

        private static KeyValuePair<string, string[]> Group(string key, params string[] ids) =>
            new KeyValuePair<string, string[]>(key, ids);

        internal static bool IsPopup(string id) => Array.IndexOf(Popups, id) >= 0;

        /// <summary>Control tips the player triggers directly. They can appear during the first fight.</summary>
        internal static bool IsTip(string id) => id == "reviewbuffers" || id == "aimingmodes";

        /// <summary>Choose the next pending tutorial. Ground hazards come first: the player is standing in one.</summary>
        internal static string Next(ICollection<string> pending, bool concepts)
        {
            if (concepts && pending.Contains("groundhazards")) return "groundhazards";
            foreach (string id in pending)
                if (concepts || IsTip(id)) return id;
            return null;
        }

        // Acknowledgements from earlier versions that taught the same thing. New IDs never appear on the
        // left, so acknowledging one new tutorial cannot mark another as read on the next load.
        private static readonly Dictionary<string, string[]> Legacy = new Dictionary<string, string[]>
        {
            ["attackareas"] = new[] { "areaattacks", "hazardaudio" },
            ["creepingblight"] = new[] { "groundhazards" },
            ["groundeffects"] = new[] { "groundhazards" },
            ["blight"] = new[] { "groundhazards" },
            ["playerstats"] = new[] { "stats" },
            ["statupgrades"] = new[] { "stats" },
            ["screen.stats"] = new[] { "stats" },
            ["screen.upgradedraft.passives"] = new[] { "stats" },
            ["screen.upgradedraft.vestiges"] = new[] { "vestiges" },
            ["screen.logbook.Leaderboard"] = new[] { "tables" },
            ["screen.logbook.Milestones"] = new[] { "tables" },
            ["screen.logbook.VictoryBoard"] = new[] { "tables" },
        };

        /// <summary>Carry old acknowledgements over. Old keys stay, and repeating this changes nothing.</summary>
        internal static void MigrateSeen(ISet<string> seen)
        {
            foreach (var entry in Legacy)
                if (seen.Contains(entry.Key)) seen.UnionWith(entry.Value);
            // Every old screen tutorial taught panel navigation.
            foreach (string key in seen)
                if (key.StartsWith("screen.", StringComparison.Ordinal)) { seen.Add("panels"); break; }
        }

        /// <summary>Current tutorials for a stored pending key. Removed tutorials return nothing.</summary>
        internal static IEnumerable<string> MigratePending(string key)
        {
            // Entries for older hazard tutorials are dropped: the player may not have stood in the hazard.
            if (key == "attackareas" || key == "blight") return Legacy[key];
            return IsPopup(key) ? new[] { key } : new string[0];
        }
    }
}
