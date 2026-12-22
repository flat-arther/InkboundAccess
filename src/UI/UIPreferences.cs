using System;
using System.Collections.Generic;
using BepInEx.Configuration;

namespace InkboundAccess.UI
{
    /// <summary>Player preferences are additional gates; screen-specific speech defaults remain intact.</summary>
    internal static class UIPreferences
    {
        internal static readonly string[] Roles = { "button", "checkbox", "dropdown", "slider", "edit", "edit_readonly",
            "tree", "tree_item", "list", "horizontal_list", "menu_item", "submenu", "panel", "dialog", "tab_control",
            "tab", "tab_page", "grid", "table", "table_cell", "text" };
        internal static readonly Dictionary<SpeechElement, ConfigEntry<bool>> Announcements = new Dictionary<SpeechElement, ConfigEntry<bool>>();
        internal static readonly Dictionary<SpeechElement, Dictionary<string, ConfigEntry<bool>>> PerRole = new Dictionary<SpeechElement, Dictionary<string, ConfigEntry<bool>>>();
        internal static ConfigEntry<bool> FocusTabs, TreeLevelEdges, SimpleTrees, TreeCounts;
        private const int DefaultReviewLength = 120;
        private static ConfigEntry<int> _reviewLength;
        internal static int ReviewLength => _reviewLength?.Value ?? DefaultReviewLength;

        internal static void Initialize(ConfigFile config)
        {
            foreach (var element in new[] { SpeechElement.Description, SpeechElement.Position, SpeechElement.Shortcut, SpeechElement.Role })
            {
                string section = "UI " + element;
                Announcements[element] = config.Bind(section, "Enabled", true, "Include this element in UI announcements.");
                if (element != SpeechElement.Role) continue;
                var roles = PerRole[element] = new Dictionary<string, ConfigEntry<bool>>();
                foreach (string role in Roles) roles[role] = config.Bind(section, role, true, "Include this element for this control role.");
            }
            FocusTabs = config.Bind("UI navigation", "FocusTabStripOnFirstEntry", false, "Focus tabs before page contents on initial entry.");
            TreeLevelEdges = config.Bind("UI navigation", "TreeHomeEndCurrentDepth", true, "Home/End stay at the current tree level.");
            SimpleTrees = config.Bind("UI navigation", "SimplifyTreeNavigation", false, "Right expands and enters in one step; Left returns and collapses the parent.");
            TreeCounts = config.Bind("UI navigation", "SpeakTreeItemCount", true, "Include child counts in expanded tree rows.");
            _reviewLength = config.Bind("UI navigation", "TokenSplitLength", DefaultReviewLength,
                new ConfigDescription("Target character count for Interface review sections and read-only text lines.",
                    new AcceptableValueRange<int>(20, 1000)));
        }

        internal static bool Allows(SpeechElement element, string role)
        {
            if (!Announcements.TryGetValue(element, out var enabled)) return true;
            return enabled.Value && (!PerRole.TryGetValue(element, out var roles) || !roles.TryGetValue(role ?? "", out var value) || value.Value);
        }
    }
}
