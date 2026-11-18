using FixedPointy;

namespace InkboundAccess.Exploration
{
    // Every completed movement requests inspection. The reader suppresses unchanged spoken facts.
    internal sealed class CursorFeedback
    {
        private FixVec2 _position;
        internal int Revision { get; private set; }
        internal bool PositionReadRequired { get; private set; }

        internal void MoveTo(FixVec2 position, bool force = false, bool positionReadRequired = false)
        {
            if (!force && position == _position) return;
            _position = position;
            PositionReadRequired = positionReadRequired;
            Revision++;
        }

        internal bool IsSettled(bool held) => !held;
    }
}
