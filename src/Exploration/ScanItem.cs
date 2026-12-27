using System.Collections.Generic;
using UnityEngine;

namespace InkboundAccess.Exploration
{
    internal sealed class ScanItem
    {
        // Point objects without a footprint still count as under the cursor within this tolerance.
        internal const float PointContactRadius = .35f;

        public int Id;
        public string Name;
        public string State;
        public string Description;
        internal string HazardKey;
        internal string LootCue;
        public string QuestMarker;
        public string PlayerActivity;
        internal string SpokenName => InkboundAccess.Localization.Message.Join("\n",
            InkboundAccess.Localization.Message.Raw(Name), InkboundAccess.Localization.Message.Raw(PlayerActivity),
            InkboundAccess.Localization.Message.Raw(QuestMarker)).Resolve();
        internal PassageDestination.AudioEnds? PassageAudio;
        public bool IsZone;
        internal FixedPointy.Fix? PickupRadius;
        public bool IsPickup => PickupRadius.HasValue;
        // Pickup zones are inspectable ground. Only solid objects and room zones need an approach.
        internal ScanItem TravelTarget => IsPickup ? null : this;
        public bool IsHere;
        /// <summary>The object's anchor (centre). Cursor placement and walking target this point.</summary>
        public Vector3 Position;
        /// <summary>Outline relative to <see cref="Position"/>; null for points and pre-resolved zone edges.</summary>
        internal ScanFootprint Footprint;
        public readonly List<string> Nodes = new List<string>();

        /// <summary>The closest part of the object to <paramref name="origin"/> (the origin itself when inside).</summary>
        public Vector3 NearestPoint(Vector3 origin)
        {
            if (Footprint == null) return Position;
            var local = Footprint.Nearest(new Vector2(origin.x - Position.x, origin.z - Position.z));
            return new Vector3(Position.x + local.x, Position.y, Position.z + local.y);
        }

        /// <summary>Distance to the nearest edge of the object; zero when the origin is inside it.</summary>
        public float DistanceTo(Vector3 origin)
        {
            var nearest = NearestPoint(origin);
            return (float)Spatial.Distance(nearest.x - origin.x, nearest.z - origin.z);
        }

        /// <summary>Whether a point lies on the object: inside its outline, or near a point object.</summary>
        internal bool Contains(Vector3 point)
            => (float)Spatial.Distance(Position.x - point.x, Position.z - point.z) <= PointContactRadius
            || (Footprint != null && DistanceTo(point) <= 1e-4f);

        public bool In(string key) => ScanTaxonomy.Includes(Nodes, key, isPlayer: false);
    }
}
