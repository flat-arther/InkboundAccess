using System.Collections.Generic;
using UnityEngine;

namespace InkboundAccess.Exploration
{
    internal sealed class ScanItem
    {
        public int Id;
        public string Name;
        public string State;
        public string Description;
        internal string HazardKey;
        public string QuestMarker;
        public string PlayerActivity;
        internal string SpokenName => InkboundAccess.Localization.Message.Join("\n",
            InkboundAccess.Localization.Message.Raw(Name), InkboundAccess.Localization.Message.Raw(PlayerActivity),
            InkboundAccess.Localization.Message.Raw(QuestMarker)).Resolve();
        public bool IsZone;
        public bool IsHere;
        public Vector3 Position;
        public readonly List<string> Nodes = new List<string>();
        public float DistanceTo(Vector3 origin) => (float)Spatial.Distance(Position.x - origin.x, Position.z - origin.z);
        public bool In(string key) => key == null || Nodes.Contains(key) || Nodes.Exists(n => ScanTaxonomy.Parent(n) == key);
    }
}
