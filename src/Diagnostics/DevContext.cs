using System;
using System.Collections.Generic;
using InkboundAccess.Exploration;
using ShinyShoe;

namespace InkboundAccess.Diagnostics
{
    /// <summary>Live query context. Access only inside game-thread dev queries; refresh native references each call.</summary>
    public static class DevContext
    {
        public static ClientApplicationState App => WorldModel.Application;
        // Store scalar IDs and copied facts, not pooled Components or scene-bound Unity objects.
        public static readonly Dictionary<string, object> Values = new Dictionary<string, object>();
        public static Dictionary<string, object> Object(params object[] pairs)
        {
            var result = new Dictionary<string, object>();
            for (int i = 0; i < pairs.Length; i += 2) result[(string)pairs[i]] = pairs[i + 1];
            return result;
        }
    }
}
