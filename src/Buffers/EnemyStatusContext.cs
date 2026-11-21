using System;
using ShinyShoe;

namespace InkboundAccess.Buffers
{
    // Counter Stance's native description omits the attacker context on its damage
    // placeholder, so it measures damage against the Razorshade itself. Correct this
    // audited action only: other status descriptions can intentionally damage their host.
    internal sealed class EnemyStatusContext : ILocalizationParameterContext
    {
        private readonly ILocalizationParameterContext _native;
        internal EnemyStatusContext(ILocalizationParameterContext native) { _native = native; }

        private static string Parameter(string parameter)
        {
            return parameter.Equals("action.6PwlkAGM.damage", StringComparison.OrdinalIgnoreCase)
                ? parameter + ".context.attacker" : parameter;
        }

        public bool TryGetLocalizationParameterReplacementText(string parameter, out string value)
            => _native.TryGetLocalizationParameterReplacementText(Parameter(parameter), out value);

        public bool TryGetLocalizationParameterPluralAmount(string parameter, out int amount)
            => _native.TryGetLocalizationParameterPluralAmount(Parameter(parameter), out amount);
    }
}
