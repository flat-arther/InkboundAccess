using System;
using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Localization;

namespace InkboundAccess.Combat
{
    // One enemy-buffer entry: results name each target once; geometry is useful for areas only.
    internal static class EnemyAttackReadout
    {
        internal static string Build(bool direct, string target, IList<PreviewReadout.Target> results,
            string geometry, string timing, string attackName, string description)
        {
            var parts = new List<string>();
            string dimensions = null;
            if (!direct && !string.IsNullOrWhiteSpace(geometry))
            {
                int separator = geometry.IndexOf('\n');
                parts.Add(separator < 0 ? geometry : geometry.Substring(0, separator));
                if (separator >= 0) dimensions = geometry.Substring(separator + 1);
            }
            if (results.Count > 0)
            {
                var targets = results.Select(result => new PreviewReadout.Target { Id = result.Id,
                    Name = direct ? Loc.T("intent.attacking", new { name = result.Name }) : result.Name,
                    Result = result.Result }).ToArray();
                parts.Add(new PreviewReadout().Read(targets, true));
            }
            else
            {
                if (direct && !string.IsNullOrWhiteSpace(target)) parts.Add(Loc.T("intent.attacking", new { name = target }));
                parts.Add(Loc.T("buffers.affects_none"));
            }
            parts.Add(dimensions);
            parts.Add(timing);
            var genericNames = new[] { Loc.T("incoming.attack"), Loc.T("buffers.attack_direct"), Loc.T("buffers.attack_area") };
            if (!string.IsNullOrWhiteSpace(attackName) && !genericNames.Concat(new[] { parts.FirstOrDefault() })
                .Any(text => string.Equals(text?.Trim(), attackName.Trim(), StringComparison.OrdinalIgnoreCase)))
                parts.Add(attackName);
            // Preserve native mechanics last; omit exact repeated text, including a repeated name.
            if (!string.IsNullOrWhiteSpace(description) && !parts.Concat(genericNames).Concat(results.Select(result => result.Result))
                .Concat(new[] { geometry }).Any(part => string.Equals(part?.Trim(), description.Trim(), StringComparison.OrdinalIgnoreCase)))
                parts.Add(description);
            return Message.Join("\n", parts.Select(text => Message.Raw(text)).ToArray()).Resolve();
        }
    }
}
