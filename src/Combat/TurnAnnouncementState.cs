namespace InkboundAccess.Combat
{
    // Copied arena/player/round identities only. Synchronization establishes a silent baseline.
    // The forecast sees the queued phase. Audio waits for delivery and the initial input unlock.
    internal sealed class TurnAnnouncementState
    {
        private string _player, _ready, _enemy, _completion;
        private string _delivered, _actionable;
        private bool _ended;

        internal void Seed(string identity, bool player, bool enemy, bool ended, bool starting = false)
        {
            _player = player || starting ? identity : null;
            _ready = player ? identity : null;
            DeliverPlayerPhase(_ready);
            _enemy = enemy ? identity : null;
            _completion = identity; _ended = ended;
        }

        internal bool PlayerTurnReady(string identity) => identity != null && _player == identity && _ready == identity;

        internal void DeliverPlayerPhase(string identity)
        {
            _delivered = identity;
            _actionable = null;
        }

        internal bool HazardReady(string identity, bool inputUnlocked)
        {
            if (!PlayerTurnReady(identity) || _delivered != identity) return false;
            // Later binding animations must not restart the bed or replay entry cues.
            if (inputUnlocked) _actionable = identity;
            return _actionable == identity;
        }

        internal bool StartPlayer(string identity)
        {
            if (identity == null || _player == identity) return false;
            _player = identity; return true;
        }

        internal bool Player(string identity)
        {
            _ready = identity;
            // Fallback for a resumed stream that did not include the setup phase.
            return StartPlayer(identity);
        }

        internal bool Enemy(string identity)
        {
            if (identity == null || _enemy == identity) return false;
            _enemy = identity; return true;
        }

        internal bool Completed(string identity, bool ended)
        {
            if (identity == null || (_completion == identity && _ended == ended)) return false;
            _completion = identity; _ended = ended; return true;
        }
    }
}
