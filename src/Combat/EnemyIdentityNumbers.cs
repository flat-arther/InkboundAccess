using System;
using System.Collections.Generic;

namespace InkboundAccess.Combat
{
    // Entity IDs survive movement, targeting changes and death. Never recycle a number
    // within an encounter, even after its owner disappears.
    internal sealed class EnemyIdentityNumbers
    {
        private readonly Dictionary<int, int> _numbers = new Dictionary<int, int>();
        private readonly Dictionary<string, int> _counts = new Dictionary<string, int>(StringComparer.Ordinal);

        internal int Get(int entity, string name)
        {
            if (_numbers.TryGetValue(entity, out int number)) return number;
            _counts.TryGetValue(name, out number);
            _counts[name] = ++number;
            _numbers[entity] = number;
            return number;
        }

        internal void Clear()
        {
            _numbers.Clear();
            _counts.Clear();
        }
    }
}
