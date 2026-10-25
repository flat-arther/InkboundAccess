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
        public Vector3 Position;
        public readonly List<string> Nodes = new List<string>();
        public float DistanceTo(Vector3 origin) => (float)Spatial.Distance(Position.x - origin.x, Position.z - origin.z);
        public bool In(string key) => key == null || Nodes.Contains(key) || Nodes.Exists(n => ScanTaxonomy.Parent(n) == key);
    }
}