namespace InkboundAccess.Exploration
{
    // Placement intent is independent of camera follow and binding control mode.
    internal sealed class CursorAnchor
    {
        internal bool FollowsPlayer { get; private set; } = true;
        internal int? TargetId { get; private set; }

        internal void Reset() { FollowsPlayer = true; TargetId = null; }
        internal void Hold() { FollowsPlayer = false; }
        internal void Place(int? targetId = null) { FollowsPlayer = false; TargetId = targetId; }
        internal void EndAim() { if (TargetId.HasValue) Place(); }
    }
}
