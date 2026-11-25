namespace InkboundAccess.Events
{
    // Currency collection has its own quiet clock. Quest/combat readouts do not
    // restart it, and a continuous reward stream is bounded to two seconds.
    internal sealed class CurrencyBurst
    {
        private float _first, _last;
        internal void Gain(float now, bool alreadyPending)
        {
            if (!alreadyPending) _first = now;
            _last = now;
        }
        internal bool Due(float now) => now - _last >= .5f || now - _first >= 2f;
    }
}
