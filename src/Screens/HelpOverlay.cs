using System.Linq;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;

namespace InkboundAccess.Screens
{
    // Shared by Help and the input binding list. Both trap input and keep the unfinished state of the
    // control underneath, which the UI manager returns to when they close.
    internal static class HelpOverlay
    {
        /// <summary>The screen help was opened from, which is never help itself.</summary>
        internal static Widget Owner(UIManager manager) => manager.GetQueue()
            .FirstOrDefault(root => !root.PreservesPreviousFocus && manager.FocusTarget(root, 0) != null);

        internal static void Configure(UIManager manager, Widget root, string label)
        {
            root.Label = new Dynamic<string>(() => Loc.T(label));
            root.TrapInput = true;
            root.PreservesPreviousFocus = true;
            root.Layer = LayerAbove(manager, null);
        }

        internal static void BringToFront(UIManager manager, Widget root) => root.Layer = LayerAbove(manager, root);

        private static float LayerAbove(UIManager manager, Widget root)
        {
            float highest = manager.GetQueue().Where(other => other != root).Select(other => other.GetLayer())
                .DefaultIfEmpty(float.NegativeInfinity).Max();
            return float.IsNegativeInfinity(highest) ? 0 : highest + 1;
        }
    }
}
