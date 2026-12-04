namespace InkboundAccess.Combat
{
    // Copied arena/player/round identities only. Synchronization establishes a silent baseline.
    // Readiness gates both hazard feedback and the incoming forecast on the real player phase.
    internal sealed class TurnAnnouncementState
    {
        private string _player, _ready, _enemy, _completion;
        private bool _ended;

        internal void Seed(string identity, bool player, bool enemy, bool ended, bool starting = false)
        {
            _player = player || starting ? identity : null;
            _ready = player ? identity : null;
            _enemy = enemy ? identity : null;
            _completion = identity; _ended = ended;
        }

        internal bool PlayerTurnReady(string identity) => identity != null && _player == identity && _ready == identity;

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
