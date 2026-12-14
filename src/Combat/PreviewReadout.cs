using System.Collections.Generic;
using System.Linq;
using InkboundAccess.Localization;

namespace InkboundAccess.Combat
{
    // A completed preview is a snapshot, not a stream of combat events. Compare complete
    // spoken results by stable entity ID; group only changes from this one snapshot.
    internal sealed class PreviewReadout
    {
        internal sealed class Target
        {
            internal int Id;
            internal int Priority;
            internal float Distance;
            internal string Name, Result;
            internal string Key;
            internal bool Membership = true;
            internal string Identity => Key ?? Id.ToString(System.Globalization.CultureInfo.InvariantCulture);

            internal void SetBindingOrder(bool primary, bool direct, bool friendly, bool immune, float distance)
            {
                Priority = primary ? 0 : immune ? 3 : friendly ? 2 : direct ? 0 : 1;
                Distance = primary ? -1 : distance;
            }
        }

        private Dictionary<string, Target> _previous;
        private readonly HashSet<int> _named = new HashSet<int>();
        /// <summary>Units the latest readout gave a result for. Unchanged targets and departures are not included.</summary>
        internal ICollection<int> Named => _named;
        internal void Reset() => _previous = null;

        internal string Read(IList<Target> targets, bool repeat)
            => Message.Join("\n", Entries(targets, repeat).Select(text => Message.Raw(text)).ToArray()).Resolve();

        internal IReadOnlyList<string> Entries(IList<Target> targets, bool repeat)
        {
            var lines = new List<Message>();
            _named.Clear();
            if (!repeat && _previous != null)
            {
                var ids = new HashSet<string>(targets.Select(t => t.Identity));
                var names = _previous.Values.Where(t => t.Membership && !ids.Contains(t.Identity)).Select(t => Message.Raw(t.Name)).ToArray();
                if (names.Length > 0)
                {
                    var list = names.Length < 2 ? Message.Join("", names) : Message.Localized(Loc.Table,
                        names.Length == 2 ? "log.list_pair" : "log.list_last", new
                        { head = Message.Join(", ", names.Take(names.Length - 1).ToArray()), tail = names.Last() });
                    lines.Add(Message.Localized(Loc.Table, "preview.out", new { names = list }));
                }
            }
            var changed = targets.Where(t => repeat || _previous == null
                || !_previous.TryGetValue(t.Identity, out var old) || old.Name != t.Name || old.Result != t.Result);
            foreach (var group in changed.OrderBy(t => t.Distance).GroupBy(t => new { t.Result, t.Priority,
                Entered = t.Membership && !repeat && _previous != null && !_previous.ContainsKey(t.Identity) })
                .OrderByDescending(group => group.Key.Entered)
                .ThenBy(group => group.Key.Priority))
            {
                _named.UnionWith(group.Select(t => t.Id));
                var names = group.Select(t => Message.Raw(t.Name)).ToArray();
                var list = names.Length < 2 ? Message.Join("", names) : Message.Localized(Loc.Table,
                    names.Length == 2 ? "log.list_pair" : "log.list_last", new
                    { head = Message.Join(", ", names.Take(names.Length - 1).ToArray()), tail = names.Last() });
                lines.Add(Message.Localized(Loc.Table, group.Key.Entered ? "preview.in" : "preview.result",
                    new { names = list, result = group.Key.Result }));
            }
            if (targets.Count == 0 && (repeat || _previous == null))
                lines.Add(Message.Localized(Loc.Table, "binding.no_targets"));
            _previous = targets.ToDictionary(t => t.Identity,
                t => new Target { Id = t.Id, Name = t.Name, Result = t.Result, Priority = t.Priority,
                    Key = t.Key, Membership = t.Membership });
            return lines.Select(line => line.Resolve()).ToArray();
        }
    }
}
