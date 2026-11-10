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

        // Cycle order follows registration; lower priority wins automatic selection.
        public IDisposable Register(Func<IEnumerable<ReviewBuffer>> collect, int priority)
        {
            var source = new Source { Owner = this, Collect = collect ?? throw new ArgumentNullException(nameof(collect)), Priority = priority };
            _sources.Add(source);
            return source;
        }

        private List<(ReviewBuffer Buffer, int Priority, string[] Lines)> Collect()
        {
            var result = new List<(ReviewBuffer, int, string[])>();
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
                            result.Add((buffer, source.Priority, lines));
                        }
                        catch (Exception e) { _reportError?.Invoke(e); }
                    }
                }
                catch (Exception e) { _reportError?.Invoke(e); }
            }
            return result;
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
