using System;
using System.Collections.Generic;
using System.Linq;

namespace InkboundAccess.Buffers
{
    /// <summary>Port of Dos2Access's live review navigation. All callbacks run on the caller's thread.</summary>
    public sealed class BufferCollection
    {
        private sealed class Source : IDisposable
        {
            internal BufferCollection Owner;
            internal Func<IEnumerable<ReviewBuffer>> Collect;
            internal int Priority;
            internal BufferSlot Slot;
            internal Func<string, bool> MayContainKey;
            public void Dispose() => Owner._sources.Remove(this);
        }

        private readonly List<Source> _sources = new List<Source>();
        private readonly Action<Exception> _reportError;
        private readonly Func<string, string> _filterLine;
        private string _key;
        private int _line;
        // Non-history automatic selections leave their first entry pending for review.
        private bool _autoSelected;
        private sealed class Position { internal int Index; internal string LineKey; }
        private readonly Dictionary<string, Position> _positions = new Dictionary<string, Position>();

        // Metadata and text snapshots belong to one operation only. Neither game
        // references nor availability/text are retained between gestures.
        private sealed class Entry
        {
            internal ReviewBuffer Buffer;
            internal Source Source;
            internal string[] Lines, LineKeys;
        }

        private sealed class Catalog
        {
            private readonly BufferCollection _owner;
            private readonly Source[] _sources;
            private readonly Dictionary<Source, Entry[]> _entries = new Dictionary<Source, Entry[]>();
            private readonly Dictionary<string, Entry> _selected = new Dictionary<string, Entry>();

            internal Catalog(BufferCollection owner) { _owner = owner; _sources = owner._sources.ToArray(); }

            private Entry[] Entries(Source source)
            {
                if (_entries.TryGetValue(source, out var entries)) return entries;
                try
                {
                    // Commit only complete source enumeration; a failed iterator
                    // cannot leave a partially available source.
                    var buffers = source.Collect()?.ToArray() ?? Array.Empty<ReviewBuffer>();
                    entries = buffers.Where(buffer => buffer != null).Select(buffer => new Entry {
                        Buffer = buffer, Source = source }).ToArray();
                }
                catch (Exception e) { _owner._reportError?.Invoke(e); entries = Array.Empty<Entry>(); }
                _entries.Add(source, entries);
                return entries;
            }

            private bool MayContain(Source source, string key)
            {
                try { return source.MayContainKey == null || source.MayContainKey(key); }
                catch (Exception e) { _owner._reportError?.Invoke(e); return true; }
            }

            internal Entry Find(string key)
            {
                if (key == null) return null;
                if (!_selected.TryGetValue(key, out var selected))
                {
                    // Resolve duplicate ownership in registration order, regardless
                    // of the requested slot/priority. Unknown providers remain eligible.
                    foreach (var source in _sources)
                    {
                        if (!MayContain(source, key)) continue;
                        selected = Entries(source).FirstOrDefault(entry => entry.Buffer.Key == key && _owner.Read(entry));
                        if (selected != null) break;
                    }
                    _selected.Add(key, selected);
                }
                return selected;
            }

            internal IEnumerable<Entry> Preferred()
                => _sources.OrderBy(source => source.Priority).ThenBy(source => source.Slot).SelectMany(Entries);

            internal IEnumerable<Entry> Slot(BufferSlot slot)
                => _sources.Where(source => source.Slot == slot).SelectMany(Entries);

            internal IEnumerable<Entry> Cycle(Entry current, int direction)
            {
                var sources = _sources.OrderBy(source => source.Slot).ToArray();
                int sourceIndex = Array.IndexOf(sources, current.Source);
                var entries = Entries(current.Source);
                int index = Array.IndexOf(entries, current);
                do
                {
                    index += direction;
                    while (index < 0 || index >= entries.Length)
                    {
                        sourceIndex = (sourceIndex + sources.Length + direction) % sources.Length;
                        entries = Entries(sources[sourceIndex]);
                        index = direction > 0 ? 0 : entries.Length - 1;
                    }
                    yield return entries[index];
                } while (entries[index] != current);
            }
        }

        public BufferCollection(Action<Exception> reportError = null, Func<string, string> filterLine = null)
        {
            _reportError = reportError;
            _filterLine = filterLine ?? (text => text);
        }

        // Slots fix cycle order; registration orders sources within a slot. Priority owns auto-selection.
        // An optional conservative key filter avoids querying unrelated sources.
        // It must accept every key the provider can return; omit it for arbitrary keys.
        public IDisposable Register(Func<IEnumerable<ReviewBuffer>> collect, int priority, BufferSlot slot = BufferSlot.Other,
            Func<string, bool> mayContainKey = null)
        {
            var source = new Source { Owner = this, Collect = collect ?? throw new ArgumentNullException(nameof(collect)),
                Priority = priority, Slot = slot, MayContainKey = mayContainKey };
            _sources.Add(source);
            return source;
        }

        private Catalog Collect() => new Catalog(this);

        private bool Read(Entry entry)
        {
            if (entry.Lines == null)
            {
                try
                {
                    var rawLines = entry.Buffer.GetLines() ?? Array.Empty<string>();
                    var rawKeys = entry.Buffer.GetLineKeys?.Invoke();
                    var lines = new List<string>(rawLines.Count);
                    var lineKeys = new List<string>(rawLines.Count);
                    for (int i = 0; i < rawLines.Count; i++)
                    {
                        string text = _filterLine(rawLines[i]);
                        if (string.IsNullOrWhiteSpace(text)) continue;
                        lines.Add(text);
                        lineKeys.Add(rawKeys != null && i < rawKeys.Count ? rawKeys[i] : null);
                    }
                    entry.Lines = lines.ToArray();
                    entry.LineKeys = lineKeys.ToArray();
                }
                catch (Exception e) { _reportError?.Invoke(e); entry.Lines = Array.Empty<string>(); }
            }
            return entry.Lines.Length > 0;
        }

        private Entry Preferred(Catalog catalog, string key = null)
        {
            return catalog.Find(key) ?? catalog.Preferred().FirstOrDefault(entry => catalog.Find(entry.Buffer.Key) == entry);
        }

        // Number-row order: 1..9, 0, minus, equals. Missing fixed slots never shift to another source.
        public BufferReadout SelectShortcut(int shortcut)
        {
            var entry = FindShortcut(shortcut);
            if (entry == null) return null;
            _key = entry.Buffer.Key; _line = StartingPosition(entry.Buffer, entry.LineKeys); _autoSelected = false;
            Remember(entry.Buffer, entry.LineKeys);
            return new BufferReadout { Label = entry.Buffer.Label, Text = entry.Lines[_line], IncludeLabel = true };
        }

        /// <summary>Whether there is something to read, without changing the selection.</summary>
        public bool HasShortcut(int shortcut) => FindShortcut(shortcut) != null;
        public bool HasAny() => Preferred(Collect()) != null;

        private Entry FindShortcut(int shortcut)
        {
            if (shortcut < 0 || shortcut > 11) throw new ArgumentOutOfRangeException(nameof(shortcut));
            var slot = shortcut < 3 ? (BufferSlot)shortcut : shortcut == 9 ? BufferSlot.Run
                : shortcut == 10 ? BufferSlot.Chat : shortcut == 11 ? BufferSlot.Events : BufferSlot.Other;
            var catalog = Collect();
            return catalog.Slot(slot).Where(item => catalog.Find(item.Buffer.Key) == item)
                .Skip(slot == BufferSlot.Other ? shortcut - 3 : 0).FirstOrDefault();
        }

        private void ClearSelection() { _key = null; _line = 0; _autoSelected = false; }
        public void Reset() { ClearSelection(); _positions.Clear(); }

        private int StartingPosition(ReviewBuffer buffer, string[] lineKeys)
        {
            int position = buffer.DefaultPosition < 0 ? lineKeys.Length + buffer.DefaultPosition : buffer.DefaultPosition;
            if (buffer.RememberPosition && _positions.TryGetValue(buffer.Key, out var remembered))
            {
                int found = remembered.LineKey == null ? -1 : Array.IndexOf(lineKeys, remembered.LineKey);
                position = found >= 0 ? found : remembered.Index;
            }
            return Math.Max(0, Math.Min(position, lineKeys.Length - 1));
        }

        private void Remember(ReviewBuffer buffer, string[] lineKeys)
        {
            if (!buffer.RememberPosition || (buffer.GetLineKeys != null && string.IsNullOrEmpty(lineKeys[_line]))) return;
            _positions[buffer.Key] = new Position { Index = _line, LineKey = lineKeys[_line] };
        }

        public void AutoSelect(string preferredKey = null)
        {
            var buffers = Collect();
            var preferred = Preferred(buffers, preferredKey);
            if (preferred == null) { ClearSelection(); return; }
            if (_key != preferred.Buffer.Key || !preferred.Buffer.RememberPosition)
            { _key = preferred.Buffer.Key; _line = StartingPosition(preferred.Buffer, preferred.LineKeys); }
            _autoSelected = !preferred.Buffer.RememberPosition;
        }

        // Null means no available buffers. Selection itself never changes UI focus or activates anything.
        public BufferReadout Run(BufferCommand command)
        {
            var buffers = Collect();
            var selected = buffers.Find(_key);
            bool entering = selected == null || command == BufferCommand.Previous || command == BufferCommand.Next;
            if (selected == null)
            {
                selected = Preferred(buffers);
                if (selected == null) { ClearSelection(); return null; }
            }
            else if (command == BufferCommand.Previous || command == BufferCommand.Next)
            {
                int direction = command == BufferCommand.Next ? 1 : -1;
                selected = buffers.Cycle(selected, direction).First(entry => buffers.Find(entry.Buffer.Key) == entry);
            }

            var buffer = selected.Buffer;
            _key = buffer.Key;
            if (entering || buffer.RememberPosition) _line = StartingPosition(buffer, selected.LineKeys);
            var lines = selected.Lines;
            if (!entering)
            {
                _line = Math.Max(0, Math.Min(_line, lines.Length - 1));
                switch (command)
                {
                    case BufferCommand.PreviousLine: if (!_autoSelected) _line--; break;
                    case BufferCommand.NextLine: if (!_autoSelected) _line++; break;
                    case BufferCommand.FirstLine: _line = 0; break;
                    case BufferCommand.LastLine: _line = lines.Length - 1; break;
                }
            }
            _line = Math.Max(0, Math.Min(_line, lines.Length - 1));
            Remember(buffer, selected.LineKeys);
            _autoSelected = false;
            return new BufferReadout { Label = buffer.Label, Text = lines[_line], IncludeLabel = entering };
        }
    }
}
