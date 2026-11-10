using System;

namespace InkboundAccess.Exploration
{
    // Pure movement policy. Room IDs are native non-bridge chunks; -1 means unknown/connector.
    internal sealed class CursorLeash
    {
        private double _playerX, _playerZ;
        private int _room = -1, _combat = -1;

        internal void Reset(double x, double z, int room, int combat)
        { _playerX = x; _playerZ = z; _room = room; _combat = combat; }

        internal bool Update(double playerX, double playerZ, int room, int cursorRoom, int combat,
            bool teleport, bool protectedPlacement, double radius, ref double x, ref double z)
        {
            bool moved = playerX != _playerX || playerZ != _playerZ;
            bool enteringCombat = combat >= 0 && combat != _combat;
            bool changedRoom = room >= 0 && _room >= 0 && room != _room;
            _playerX = playerX; _playerZ = playerZ; _combat = combat;
            if (room >= 0) _room = room;
            if (teleport || enteringCombat)
            { x = playerX; z = playerZ; return true; }
            if (!moved || protectedPlacement) return false;
            if (changedRoom)
            {
                if (cursorRoom == room) return false;
                x = playerX; z = playerZ; return true;
            }
            double dx = x - playerX, dz = z - playerZ;
            double distance = Math.Sqrt(dx * dx + dz * dz);
            if (distance <= radius) return false;
            x = playerX + dx * radius / distance;
            z = playerZ + dz * radius / distance;
            return true;
        }
    }
}
