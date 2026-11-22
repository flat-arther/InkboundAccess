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

        private List<(ReviewBuffer Buffer, int Priority, string[] Lines, BufferSlot Slot)> Collect()
        {
            var result = new List<(ReviewBuffer Buffer, int Priority, string[] Lines, BufferSlot Slot)>();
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
                            var lines = (buffer.GetLines() ?? Array.Empty<string>()).Select(_filterLine)
                                .Where(text => !string.IsNullOrWhiteSpace(text)).ToArray();
                            if (lines.Length == 0) continue;
                            keys.Add(buffer.Key);
                            result.Add((buffer, source.Priority, lines, source.Slot));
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
            _key = entry.Buffer.Key; _line = 0;
            return new BufferReadout { Label = entry.Buffer.Label, Text = entry.Lines[0], IncludeLabel = true };
        }

        public void Reset() { _key = null; _line = 0; }

        public void AutoSelect(string preferredKey = null)
        {
            var buffers = Collect();
            if (buffers.Count == 0) { Reset(); return; }
            var preferred = buffers.Find(b => b.Buffer.Key == preferredKey).Buffer
                ?? buffers.OrderBy(b => b.Priority).First().Buffer;
            if (_key != preferred.Key) { _key = preferred.Key; _line = 0; }
        }

        // Null means no available buffers. Selection itself never changes UI focus or activates anything.
        public BufferReadout Run(BufferCommand command)
        {
            var buffers = Collect();
            if (buffers.Count == 0) { Reset(); return null; }
            int index = buffers.FindIndex(b => b.Buffer.Key == _key);
            bool entering = index < 0 || command == BufferCommand.Previous || command == BufferCommand.Next;
            if (index < 0)
                index = buffers.FindIndex(b => b.Buffer == buffers.OrderBy(x => x.Priority).First().Buffer);
            else if (command == BufferCommand.Previous || command == BufferCommand.Next)
                index = (index + buffers.Count + (command == BufferCommand.Next ? 1 : -1)) % buffers.Count;

            var buffer = buffers[index].Buffer;
            _key = buffer.Key;
            if (entering) _line = 0;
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
            return new BufferReadout { Label = buffer.Label, Text = lines[_line], IncludeLabel = entering };
        }
    }
}
