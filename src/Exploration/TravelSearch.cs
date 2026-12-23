using System;
using System.Collections.Generic;
using System.Diagnostics;
using FixedPointy;

namespace InkboundAccess.Exploration
{
    // Incremental A*: connects walkable space across native mesh seams and around colliders.
    // Callbacks belong to Advance's short-lived scope; only copied points survive a frame.
    internal sealed class TravelSearch
    {
        private sealed class Node
        {
            internal int X, Y;
            internal float Cost, Estimate;
            internal Node Parent;
            internal bool Closed;
        }
        private readonly FixVec2 _start;
        private readonly List<FixVec2> _goals;
        private readonly Dictionary<long, Node> _nodes = new Dictionary<long, Node>();
        private readonly List<(Node node, float cost, float rank)> _heap = new List<(Node, float, float)>();
        private int _expanded;
        internal readonly List<FixVec2> Result = new List<FixVec2>();
        internal bool Done { get; private set; }
        private const float Step = .25f;

        internal TravelSearch(FixVec2 start, List<FixVec2> goals)
        {
            _start = start; _goals = new List<FixVec2>(goals);
            var first = new Node { Estimate = Estimate(start) };
            _nodes.Add(0, first); Push(first);
        }

        private FixVec2 Point(Node n) => _start + new FixVec2((n.X * Step).ToFix(), (n.Y * Step).ToFix());
        private float Estimate(FixVec2 p)
        {
            float distance = float.MaxValue;
            foreach (var goal in _goals) distance = Math.Min(distance, (goal - p).GetMagnitude().ToFloat());
            return distance;
        }

        private void Push(Node n)
        {
            // Favor useful progress over exhaustively comparing nearly equal detours.
            // Every accepted edge is still checked for surface and body clearance.
            var entry = (node: n, cost: n.Cost, rank: n.Cost + n.Estimate * 1.1f);
            int index = _heap.Count; _heap.Add(entry);
            while (index > 0)
            {
                int parent = (index - 1) / 2;
                if (_heap[parent].rank <= entry.rank) break;
                _heap[index] = _heap[parent]; index = parent;
            }
            _heap[index] = entry;
        }

        private Node Pop()
        {
            while (_heap.Count > 0)
            {
                var top = _heap[0]; var last = _heap[_heap.Count - 1]; _heap.RemoveAt(_heap.Count - 1);
                if (_heap.Count > 0)
                {
                    int index = 0;
                    while (index * 2 + 1 < _heap.Count)
                    {
                        int child = index * 2 + 1;
                        if (child + 1 < _heap.Count && _heap[child + 1].rank < _heap[child].rank) child++;
                        if (last.rank <= _heap[child].rank) break;
                        _heap[index] = _heap[child]; index = child;
                    }
                    _heap[index] = last;
                }
                if (!top.node.Closed && top.cost == top.node.Cost) return top.node;
            }
            return null;
        }

        internal void Advance(Func<FixVec2, bool> free, Func<FixVec2, FixVec2, bool> link, int budget = 64)
        {
            if (Done) return;
            var clock = Stopwatch.StartNew();
            for (int work = 0; work < budget; work++)
            {
                if (work > 0 && clock.ElapsedMilliseconds >= 4) return;
                var node = Pop();
                if (node == null || ++_expanded > 20000) { Done = true; return; }
                node.Closed = true;
                var p = Point(node);
                FixVec2 nearest = default;
                float nearestDistance = float.MaxValue;
                foreach (var goal in _goals)
                {
                    float distance = (goal - p).GetMagnitude().ToFloat();
                    if (distance < nearestDistance) { nearest = goal; nearestDistance = distance; }
                    if (distance <= .75f && free(goal) && link(p, goal))
                    {
                        Finish(node, goal); return;
                    }
                }
                // Once around an obstacle, use the clear remaining corridor instead of
                // walking the search grid all the way to a distant destination.
                if (_expanded % 16 == 0 && nearestDistance > .75f && nearestDistance < float.MaxValue
                    && free(nearest) && link(p, nearest))
                { Finish(node, nearest); return; }
                for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++)
                {
                    if (x == 0 && y == 0) continue;
                    int nx = node.X + x, ny = node.Y + y;
                    long key = ((long)nx << 32) | (uint)ny;
                    float cost = node.Cost + (x != 0 && y != 0 ? Step * 1.414214f : Step);
                    if (_nodes.TryGetValue(key, out var next) && (next.Closed || next.Cost <= cost)) continue;
                    var candidate = _start + new FixVec2((nx * Step).ToFix(), (ny * Step).ToFix());
                    if (!free(candidate) || !link(p, candidate)) continue;
                    if (next == null)
                    {
                        next = new Node { X = nx, Y = ny, Estimate = Estimate(candidate) };
                        _nodes.Add(key, next);
                    }
                    next.Cost = cost; next.Parent = node; Push(next);
                }
            }
        }

        private void Finish(Node node, FixVec2 goal)
        {
            Result.Add(goal);
            for (var n = node; n != null; n = n.Parent) Result.Add(Point(n));
            Result.Reverse(); Done = true;
        }
    }
}
