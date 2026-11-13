using System;
using System.Collections.Generic;

namespace InkboundAccess.Tutorials
{
    // Each screen has one tutorial; Concept identifies shared acquisition knowledge.
    internal static class FirstUseTutorials
    {
        internal sealed class Plan
        {
            internal readonly string Concept, Layout;
            internal Plan(string concept, string layout) { Concept = concept; Layout = layout; }
        }

        private static readonly Dictionary<string, Plan> Plans = new Dictionary<string, Plan>
        {
            ["upgradedraft"] = new Plan(null, "screen.upgradedraft"),
            ["upgradedraft.vestiges"] = new Plan("vestiges", "screen.upgradedraft.vestiges"),
            ["upgradedraft.augments"] = new Plan("augments", "screen.upgradedraft.augments"),
            ["upgradedraft.ascensions"] = new Plan("ascensions", "screen.upgradedraft.ascensions"),
            ["upgradedraft.bindings"] = new Plan("learningbindings", "screen.upgradedraft.bindings"),
            ["upgradedraft.passives"] = new Plan("statupgrades", "screen.upgradedraft.passives"),
            ["upgradedraft.items"] = new Plan("itemrewards", "screen.upgradedraft.items"),
            ["stats"] = new Plan("playerstats", "screen.stats"),
            ["logbook"] = new Plan("logbook", "screen.logbook"),
            ["logbook:Quests"] = new Plan(null, "screen.logbook.Quests"),
            ["logbook:Season"] = new Plan(null, "screen.logbook.Season"),
            ["logbook:Milestones"] = new Plan(null, "screen.logbook.Milestones"),
            ["logbook:Collection"] = new Plan(null, "screen.logbook.Collection"),
            ["logbook:VictoryBoard"] = new Plan(null, "screen.logbook.VictoryBoard"),
            ["logbook:Leaderboard"] = new Plan(null, "screen.logbook.Leaderboard"),
            ["logbook:Superlatives"] = new Plan(null, "screen.logbook.Superlatives"),
            ["store"] = new Plan("cosmetics", "screen.store"),
            ["run-config"] = new Plan("runrules", "screen.run-config"),
            ["trinkets"] = new Plan("trinkets", "screen.trinkets"),
            ["classselect"] = new Plan("aspects", "screen.classselect"),
            ["appearance"] = new Plan("appearance", "screen.appearance"),
            ["modsettings"] = new Plan("accessibilitysettings", "screen.modsettings"),
            ["equipment"] = new Plan("equipmentbasics", "screen.equipment"),
            ["equipmentswap.extractor"] = new Plan("extraction", "screen.equipmentswap.extractor"),
            ["endrun"] = new Plan("runresults", "screen.endrun"),
        };

        internal static IEnumerable<string> Screens => Plans.Keys;
        internal static Plan Get(string screen) => screen != null && Plans.TryGetValue(screen, out var plan) ? plan : null;
        internal static string Next(string screen, Func<string, bool> acknowledged)
        {
            var plan = Get(screen);
            if (plan == null) return null;
            return !acknowledged(plan.Layout) ? plan.Layout : null;
        }

        internal static string ConceptFor(string layout)
        {
            foreach (var plan in Plans.Values)
                if (plan.Layout == layout) return plan.Concept;
            return null;
        }

        internal static bool ScreenConcept(string key)
        {
            foreach (var plan in Plans.Values)
                if (plan.Concept == key) return true;
            return false;
        }
    }
}
