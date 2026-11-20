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
            internal string Name, Result;
        }

        private Dictionary<int, Target> _previous;
        internal void Reset() => _previous = null;

        internal string Read(IList<Target> targets, bool repeat)
            => Message.Join("\n", Entries(targets, repeat).Select(text => Message.Raw(text)).ToArray()).Resolve();

        internal IReadOnlyList<string> Entries(IList<Target> targets, bool repeat)
        {
            var lines = new List<Message>();
            if (!repeat && _previous != null)
            {
                var ids = new HashSet<int>(targets.Select(t => t.Id));
                var names = _previous.Values.Where(t => !ids.Contains(t.Id)).Select(t => Message.Raw(t.Name)).ToArray();
                if (names.Length > 0)
                {
                    var list = names.Length < 2 ? Message.Join("", names) : Message.Localized(Loc.Table,
                        names.Length == 2 ? "log.list_pair" : "log.list_last", new
                        { head = Message.Join(", ", names.Take(names.Length - 1).ToArray()), tail = names.Last() });
                    lines.Add(Message.Localized(Loc.Table, "preview.out", new { names = list }));
                }
            }
            var changed = targets.Where(t => repeat || _previous == null
                || !_previous.TryGetValue(t.Id, out var old) || old.Name != t.Name || old.Result != t.Result);
            foreach (var group in changed.GroupBy(t => new { t.Result,
                Entered = !repeat && _previous != null && !_previous.ContainsKey(t.Id) })
                .OrderByDescending(group => group.Key.Entered))
            {
                var names = group.Select(t => Message.Raw(t.Name)).ToArray();
                var list = names.Length < 2 ? Message.Join("", names) : Message.Localized(Loc.Table,
                    names.Length == 2 ? "log.list_pair" : "log.list_last", new
                    { head = Message.Join(", ", names.Take(names.Length - 1).ToArray()), tail = names.Last() });
                lines.Add(Message.Localized(Loc.Table, group.Key.Entered ? "preview.in" : "preview.result",
                    new { names = list, result = group.Key.Result }));
            }
            if (targets.Count == 0 && (repeat || _previous == null))
                lines.Add(Message.Localized(Loc.Table, "binding.no_targets"));
            _previous = targets.ToDictionary(t => t.Id,
                t => new Target { Id = t.Id, Name = t.Name, Result = t.Result });
            return lines.Select(line => line.Resolve()).ToArray();
        }
    }
}
