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
            public void Dispose() => Owner._sources.Remove(this);
        }

        private readonly List<Source> _sources = new List<Source>();
        private readonly Action<Exception> _reportError;
        private readonly Func<string, string> _filterLine;
        private string _key;
        private int _line;
        private sealed class Position { internal int Index; internal string LineKey; }
        private readonly Dictionary<string, Position> _positions = new Dictionary<string, Position>();

        public BufferCollection(Action<Exception> reportError = null, Func<string, string> filterLine = null)
        {
            _reportError = reportError;
            _filterLine = filterLine ?? (text => text);
        }

        // Slots fix cycle order; registration orders sources within a slot. Priority owns auto-selection.
        public IDisposable Register(Func<IEnumerable<ReviewBuffer>> collect, int priority, BufferSlot slot = BufferSlot.Other)
        {
            var source = new Source { Owner = this, Collect = collect ?? throw new ArgumentNullException(nameof(collect)), Priority = priority, Slot = slot };
            _sources.Add(source);
            return source;
        }

        private List<(ReviewBuffer Buffer, int Priority, string[] Lines, string[] LineKeys, BufferSlot Slot)> Collect()
        {
            var result = new List<(ReviewBuffer Buffer, int Priority, string[] Lines, string[] LineKeys, BufferSlot Slot)>();
            var keys = new HashSet<string>();
            foreach (var source in _sources.ToArray())
            {
                try
                {
                    // Materialize before committing: a failed iterator cannot leave a partial source.
                    var buffers = source.Collect()?.ToArray();
                    if (buffers == null) continue;
                    foreach (var buffer in buffers)
                    {
                        if (buffer == null || keys.Contains(buffer.Key)) continue;
                        try
                        {
                            // Snapshot once per collection: selection and speech use the same live content.
                            var rawLines = buffer.GetLines() ?? Array.Empty<string>();
                            var rawKeys = buffer.GetLineKeys?.Invoke();
                            var content = rawLines.Select((text, index) => new {
                                Text = _filterLine(text), Key = rawKeys != null && index < rawKeys.Count ? rawKeys[index] : null,
                            }).Where(line => !string.IsNullOrWhiteSpace(line.Text)).ToArray();
                            var lines = content.Select(line => line.Text).ToArray();
                            if (lines.Length == 0) continue;
                            keys.Add(buffer.Key);
                            result.Add((buffer, source.Priority, lines, content.Select(line => line.Key).ToArray(), source.Slot));
                        }
                        catch (Exception e) { _reportError?.Invoke(e); }
                    }
                }
                catch (Exception e) { _reportError?.Invoke(e); }
            }
            return result.OrderBy(entry => entry.Slot).ToList();
        }

        // Number-row order: 1..9, 0, minus, equals. Missing fixed slots never shift to another source.
        public BufferReadout SelectShortcut(int shortcut)
        {
            if (shortcut < 0 || shortcut > 11) throw new ArgumentOutOfRangeException(nameof(shortcut));
            var slot = shortcut < 3 ? (BufferSlot)shortcut : shortcut == 9 ? BufferSlot.Run
                : shortcut == 10 ? BufferSlot.Chat : shortcut == 11 ? BufferSlot.Events : BufferSlot.Other;
            var entry = Collect().Where(item => item.Slot == slot).Skip(slot == BufferSlot.Other ? shortcut - 3 : 0).FirstOrDefault();
            if (entry.Buffer == null) return null;
            _key = entry.Buffer.Key; _line = StartingPosition(entry.Buffer, entry.LineKeys);
            Remember(entry.Buffer, entry.LineKeys);
            return new BufferReadout { Label = entry.Buffer.Label, Text = entry.Lines[_line], IncludeLabel = true };
        }

        private void ClearSelection() { _key = null; _line = 0; }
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
            if (buffers.Count == 0) { ClearSelection(); return; }
            var preferred = buffers.Find(b => b.Buffer.Key == preferredKey);
            if (preferred.Buffer == null) preferred = buffers.OrderBy(b => b.Priority).First();
            if (_key != preferred.Buffer.Key)
            { _key = preferred.Buffer.Key; _line = StartingPosition(preferred.Buffer, preferred.LineKeys); }
        }

        // Null means no available buffers. Selection itself never changes UI focus or activates anything.
        public BufferReadout Run(BufferCommand command)
        {
            var buffers = Collect();
            if (buffers.Count == 0) { ClearSelection(); return null; }
            int index = buffers.FindIndex(b => b.Buffer.Key == _key);
            bool entering = index < 0 || command == BufferCommand.Previous || command == BufferCommand.Next;
            if (index < 0)
                index = buffers.FindIndex(b => b.Buffer == buffers.OrderBy(x => x.Priority).First().Buffer);
            else if (command == BufferCommand.Previous || command == BufferCommand.Next)
                index = (index + buffers.Count + (command == BufferCommand.Next ? 1 : -1)) % buffers.Count;

            var buffer = buffers[index].Buffer;
            _key = buffer.Key;
            if (entering || buffer.RememberPosition) _line = StartingPosition(buffer, buffers[index].LineKeys);
            var lines = buffers[index].Lines;
            if (!entering)
            {
                _line = Math.Max(0, Math.Min(_line, lines.Length - 1));
                switch (command)
                {
                    case BufferCommand.PreviousLine: _line--; break;
                    case BufferCommand.NextLine: _line++; break;
                    case BufferCommand.FirstLine: _line = 0; break;
                    case BufferCommand.LastLine: _line = lines.Length - 1; break;
                }
            }
            _line = Math.Max(0, Math.Min(_line, lines.Length - 1));
            Remember(buffer, buffers[index].LineKeys);
            return new BufferReadout { Label = buffer.Label, Text = lines[_line], IncludeLabel = entering };
        }
    }
}
