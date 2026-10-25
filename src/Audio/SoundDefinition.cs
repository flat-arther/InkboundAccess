namespace InkboundAccess.Audio
{
    /// <summary>Name and Description are keys in the mod's ui localization table; Gain is in dB.</summary>
    public sealed class SoundDefinition
    {
        public string Id { get; }
        public string Tag { get; }
        public string File { get; }
        public string Name { get; }
        public string Description { get; }
        public float Gain { get; }

        public SoundDefinition(string id, string tag, string file, string name, string description, float gain = 0)
        {
            Id = id;
            Tag = tag;
            File = file;
            Name = name;
            Description = description;
            Gain = gain;
        }
    }
}
