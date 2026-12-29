namespace Editors.KitbasherEditor.UvEditor.Topology
{
    /// <summary>
    /// What the mesh data alone can not tell, for one state of a mesh. Session information only, nothing here is written to the mesh and the vertex format is untouched.
    /// <list type="bullet">
    /// <item>Point tags, per channel: physical vertex number to tag, missing means 0. A tag above 0 keeps UV points apart that have the same logical vertex and the same UV
    /// (this is how a split or a stack stays one until the points are moved). A tag below 0 is a weld group: all vertices with that tag and the same UV are one UV point,
    /// whatever logical vertex they belong to.</item>
    /// <item>The logical vertex of every physical vertex, when it is known and must not be inferred again. Split copies keep the logical vertex of the vertex they were copied from.</item>
    /// </list>
    /// </summary>
    public sealed class UvTopologyHints
    {
        private static readonly IReadOnlyDictionary<int, int> s_noTags = new Dictionary<int, int>();

        private readonly IReadOnlyDictionary<int, int>[] _tags;

        public static UvTopologyHints None { get; } = new(s_noTags, s_noTags, null);

        /// <summary>Logical vertex number per physical vertex, or null when it is to be inferred from the mesh. The numbers only group, they do not have to be dense.</summary>
        public IReadOnlyList<int>? LogicalOfPhysical { get; }

        public UvTopologyHints(IReadOnlyDictionary<int, int>? uv0Tags, IReadOnlyDictionary<int, int>? uv1Tags, IReadOnlyList<int>? logicalOfPhysical)
        {
            _tags = [Copy(uv0Tags), Copy(uv1Tags)];
            LogicalOfPhysical = logicalOfPhysical?.ToArray();
        }

        public IReadOnlyDictionary<int, int> TagsOf(UvChannel channel) => _tags[(int)channel];

        public UvTopologyHints WithTags(UvChannel channel, IReadOnlyDictionary<int, int> tags) =>
            channel == UvChannel.Uv0
                ? new UvTopologyHints(tags, _tags[1], LogicalOfPhysical)
                : new UvTopologyHints(_tags[0], tags, LogicalOfPhysical);

        public UvTopologyHints WithLogicalOfPhysical(IReadOnlyList<int>? logicalOfPhysical) => new(_tags[0], _tags[1], logicalOfPhysical);

        /// <summary>A tag number that is not used in the channel yet. The tag above 0 and its negative are both free.</summary>
        public int NextFreeTag(UvChannel channel) => TagsOf(channel).Values.Select(Math.Abs).DefaultIfEmpty(0).Max() + 1;

        private static IReadOnlyDictionary<int, int> Copy(IReadOnlyDictionary<int, int>? tags) =>
            tags == null || tags.Count == 0 ? s_noTags : new Dictionary<int, int>(tags);
    }
}
