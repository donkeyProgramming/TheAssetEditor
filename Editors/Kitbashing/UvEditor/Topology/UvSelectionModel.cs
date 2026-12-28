namespace Editors.KitbasherEditor.UvEditor.Topology
{
    public enum UvSelectMode
    {
        /// <summary>The new points become the whole selection.</summary>
        Replace,
        /// <summary>The new points are added.</summary>
        Add,
        /// <summary>Each new point is removed when it is selected and added when it is not.</summary>
        Toggle,
    }

    /// <summary>
    /// The UV points selected in the active channel, and the mapping to and from the 3D vertex selection (see <see cref="UvTopology"/>).
    /// Switching channel keeps the selection by way of the logical vertices, so the same corners of the mesh stay selected.
    /// </summary>
    public sealed class UvSelectionModel
    {
        private readonly UvTopology _topology;
        private readonly HashSet<int> _points = [];

        public UvChannel Channel { get; private set; }
        public int Count => _points.Count;

        public UvSelectionModel(UvTopology topology, UvChannel channel)
        {
            _topology = topology ?? throw new ArgumentNullException(nameof(topology));
            Channel = channel;
        }

        public bool IsSelected(int point) => _points.Contains(point);

        /// <summary>The selected points, sorted.</summary>
        public IReadOnlyList<int> Points() => _points.Order().ToList();

        /// <summary>Out of range ids are ignored. Returns whether the selection changed.</summary>
        public bool Apply(IEnumerable<int> points, UvSelectMode mode)
        {
            var count = _topology.Channel(Channel).PointCount;
            var valid = points.Where(point => point >= 0 && point < count).ToHashSet();
            var next = new HashSet<int>(_points);

            switch (mode)
            {
                case UvSelectMode.Replace:
                    next = valid;
                    break;
                case UvSelectMode.Add:
                    next.UnionWith(valid);
                    break;
                case UvSelectMode.Toggle:
                    foreach (var point in valid)
                    {
                        if (!next.Remove(point))
                            next.Add(point);
                    }
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(mode));
            }

            return Replace(next);
        }

        public bool Clear() => Replace([]);

        /// <summary>3D to UV: every UV point of the logical vertices of the physical vertices.</summary>
        public bool SetFromPhysical(IEnumerable<int> physicalVertices) =>
            Replace(_topology.PhysicalToUvPoints(physicalVertices, Channel).ToHashSet());

        /// <summary>UV to 3D: every physical vertex of the logical vertices of the selected points.</summary>
        public IReadOnlyList<int> ToPhysical() => _topology.UvPointsToPhysical(_points, Channel);

        /// <summary>The physical vertices of the selected points only, not of their logical vertices. Sorted.</summary>
        public IReadOnlyList<int> ToPhysicalExact()
        {
            var channel = _topology.Channel(Channel);
            return _points.SelectMany(point => channel.PhysicalOfPoint(point)).Order().ToList();
        }

        /// <summary>Selects the points that hold the physical vertices, and nothing else. Out of range ids are ignored.</summary>
        public bool SetFromPhysicalExact(IEnumerable<int> physicalVertices)
        {
            var channel = _topology.Channel(Channel);
            return Replace(physicalVertices.Where(vertex => vertex >= 0 && vertex < _topology.PhysicalCount).Select(channel.PointOfPhysical).ToHashSet());
        }

        /// <summary>Keeps the selection through the logical vertices. Returns whether the set of points changed.</summary>
        public bool SetChannel(UvChannel channel)
        {
            if (channel == Channel)
                return false;

            var logical = _points.SelectMany(point => _topology.Channel(Channel).LogicalsOfPoint(point)).Distinct().ToList();
            Channel = channel;
            var next = logical.SelectMany(vertex => _topology.Channel(channel).PointsOfLogical(vertex)).ToHashSet();
            _points.Clear();
            _points.UnionWith(next);
            return true;
        }

        private bool Replace(HashSet<int> next)
        {
            if (_points.SetEquals(next))
                return false;

            _points.Clear();
            _points.UnionWith(next);
            return true;
        }
    }
}
