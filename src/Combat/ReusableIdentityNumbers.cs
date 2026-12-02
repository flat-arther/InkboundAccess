using System;
using System.Collections.Generic;

namespace InkboundAccess.Combat
{
    // Objects keep their number while they exist. A newly seen object takes the lowest number
    // not held by a present object of the same name, so a name left alone reads plain again.
    internal sealed class ReusableIdentityNumbers
    {
        private struct Holder
        {
            internal string Name;
            internal int Number;
        }

        private readonly Dictionary<int, Holder> _holders = new Dictionary<int, Holder>();
        private readonly HashSet<int> _used = new HashSet<int>();
        private readonly List<int> _gone = new List<int>();

        internal int Get(int entity, string name, Func<int, bool> present)
        {
            if (_holders.TryGetValue(entity, out var held) && string.Equals(held.Name, name, StringComparison.Ordinal))
                return held.Number;
            _used.Clear();
            _gone.Clear();
            foreach (var pair in _holders)
            {
                if (pair.Key == entity || !string.Equals(pair.Value.Name, name, StringComparison.Ordinal)) continue;
                if (present(pair.Key)) _used.Add(pair.Value.Number);
                else _gone.Add(pair.Key);
            }
            foreach (int gone in _gone) _holders.Remove(gone);
            int number = 1;
            while (_used.Contains(number)) number++;
            _holders[entity] = new Holder { Name = name, Number = number };
            return number;
        }

        internal void Clear() => _holders.Clear();
    }
}
