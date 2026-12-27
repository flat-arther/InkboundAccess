using System;
using System.Collections.Generic;

namespace InkboundAccess.Tutorials
{
    // Tutorials outside the guided lessons, each shown once, and the order of all tutorials in Help.
    internal static class TutorialCatalog
    {
        internal const string Welcome = "welcome";

        internal static readonly string[] Popups =
        {
            "reviewbuffers", "aimingmodes", "areaattacks", "hazardaudio",
            "groundhazards", "crit", "vestiges", "stats", "fish", "multiplayer",
            "managingitems", "managingtrinkets", "trackingquests", "pings",
            "appearance", "progression", "victoryboard"
        };

        // Spoken inline with selection, never queued as dialogs.
        internal static readonly string[] Shapes =
        {
            "aimfixed", "aimvariable", "aimshard", "aimpast", "aimcone", "aimshot",
            "aimchain", "aimcharge", "aimcircle", "aimself", "aimring", "aimshardaura", "aimgap"
        };

        /// <summary>Every tutorial in Help, by group.</summary>
        internal static readonly KeyValuePair<string, string[]>[] HelpGroups =
        {
            Group("prologue", "Walk", "FindNpc", "ApproachNpc", "FindExit", "CombatIntro", "Movement", "FindEnemy",
                "Equipment", "Aim", "Will", "EndTurn", "WatchHealth", "CollectOrb", "FinishCombat"),
            Group("combat", "aimingmodes", "areaattacks", "hazardaudio", "groundhazards", "crit"),
            Group("screens", "tabs", "tables", "reviewbuffers", "managingitems", "vestiges", "fish", "stats",
                "managingtrinkets", "appearance", "trackingquests", "progression", "victoryboard"),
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

    }
}
