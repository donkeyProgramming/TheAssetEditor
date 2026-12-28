using Microsoft.Xna.Framework;

namespace Editors.KitbasherEditor.UvEditor.Topology
{
    /// <summary>
    /// Session topology of one mesh snapshot. A logical vertex groups all physical vertices with bit-identical position.
    /// A UV point (per channel) groups the physical vertices of one logical vertex with bit-identical UV.
    /// Ids are dense and assigned in order of the first physical vertex that creates them, so the same snapshot always gives the same ids.
    /// </summary>
    public sealed class UvTopology
    {
        private readonly int[] _logicalOfPhysical;
        private readonly int[][] _physicalOfLogical;
        private readonly int[][] _cornersOfPhysical;
        private readonly UvChannelTopology[] _channels;

        public UvMeshSnapshot Mesh { get; }
        public int PhysicalCount => Mesh.VertexCount;
        public int LogicalCount => _physicalOfLogical.Length;

        private UvTopology(UvMeshSnapshot mesh, int[] logicalOfPhysical, int[][] physicalOfLogical, int[][] cornersOfPhysical, UvChannelTopology[] channels)
        {
            Mesh = mesh;
            _logicalOfPhysical = logicalOfPhysical;
            _physicalOfLogical = physicalOfLogical;
            _cornersOfPhysical = cornersOfPhysical;
            _channels = channels;
        }

        /// <summary>
        /// <paramref name="pointTags"/> keeps UV points apart that the data alone can not tell apart. Physical vertices of one logical vertex with the same UV
        /// only form one point when they also have the same tag (missing means 0). This is how a split stays a split until the points are moved.
        /// </summary>
        public static UvTopology Build(UvMeshSnapshot mesh, IReadOnlyDictionary<int, int>? pointTags = null)
        {
            ArgumentNullException.ThrowIfNull(mesh);

            var logicalOfPhysical = BuildLogicalVertices(mesh, out var physicalOfLogical);
            var cornersOfPhysical = BuildCornerMap(mesh);
            var channels = new[]
            {
                UvChannelTopology.Build(mesh, UvChannel.Uv0, logicalOfPhysical, physicalOfLogical.Length, cornersOfPhysical, pointTags),
                UvChannelTopology.Build(mesh, UvChannel.Uv1, logicalOfPhysical, physicalOfLogical.Length, cornersOfPhysical, pointTags),
            };

            return new UvTopology(mesh, logicalOfPhysical, physicalOfLogical, cornersOfPhysical, channels);
        }

        public UvChannelTopology Channel(UvChannel channel) => _channels[(int)channel];

        public int LogicalOfPhysical(int physicalVertex) => _logicalOfPhysical[physicalVertex];

        public IReadOnlyList<int> PhysicalOfLogical(int logicalVertex) => _physicalOfLogical[logicalVertex];

        /// <summary>Index buffer slots (triangle * 3 + k) that reference the physical vertex.</summary>
        public IReadOnlyList<int> CornersOfPhysical(int physicalVertex) => _cornersOfPhysical[physicalVertex];

        /// <summary>3D to UV: physical vertices, then their logical vertices, then every UV point of those logical vertices. Out of range ids are ignored. Result is sorted and distinct.</summary>
        public IReadOnlyList<int> PhysicalToUvPoints(IEnumerable<int> physicalVertices, UvChannel channel)
        {
            var logical = MarkLogicalVerticesOfPhysical(physicalVertices);
            var channelTopology = Channel(channel);

            var result = new List<int>();
            for (var logicalVertex = 0; logicalVertex < logical.Length; logicalVertex++)
            {
                if (logical[logicalVertex])
                    result.AddRange(channelTopology.PointsOfLogical(logicalVertex));
            }

            result.Sort();
            return result;
        }

        /// <summary>UV to 3D: UV points, then their logical vertices, then every physical vertex of those logical vertices (so a seam is never torn). Out of range ids are ignored. Result is sorted and distinct.</summary>
        public IReadOnlyList<int> UvPointsToPhysical(IEnumerable<int> uvPoints, UvChannel channel)
        {
            var channelTopology = Channel(channel);
            var logical = new bool[LogicalCount];
            foreach (var point in uvPoints)
            {
                if (point >= 0 && point < channelTopology.PointCount)
                    logical[channelTopology.LogicalOfPoint(point)] = true;
            }

            var result = new List<int>();
            for (var logicalVertex = 0; logicalVertex < logical.Length; logicalVertex++)
            {
                if (logical[logicalVertex])
                    result.AddRange(_physicalOfLogical[logicalVertex]);
            }

            result.Sort();
            return result;
        }

        private bool[] MarkLogicalVerticesOfPhysical(IEnumerable<int> physicalVertices)
        {
            var logical = new bool[LogicalCount];
            foreach (var physical in physicalVertices)
            {
                if (physical >= 0 && physical < _logicalOfPhysical.Length)
                    logical[_logicalOfPhysical[physical]] = true;
            }

            return logical;
        }

        private static int[] BuildLogicalVertices(UvMeshSnapshot mesh, out int[][] physicalOfLogical)
        {
            var vertices = mesh.Vertices;
            var logicalOfPhysical = new int[vertices.Length];
            var lookup = new Dictionary<(int X, int Y, int Z), int>(vertices.Length);
            var members = new List<List<int>>();

            for (var i = 0; i < vertices.Length; i++)
            {
                var position = vertices[i].Position;
                var key = (BitConverter.SingleToInt32Bits(position.X), BitConverter.SingleToInt32Bits(position.Y), BitConverter.SingleToInt32Bits(position.Z));
                if (!lookup.TryGetValue(key, out var logical))
                {
                    logical = members.Count;
                    lookup.Add(key, logical);
                    members.Add([]);
                }

                members[logical].Add(i);
                logicalOfPhysical[i] = logical;
            }

            physicalOfLogical = members.Select(x => x.ToArray()).ToArray();
            return logicalOfPhysical;
        }

        private static int[][] BuildCornerMap(UvMeshSnapshot mesh)
        {
            var counts = new int[mesh.VertexCount];
            foreach (var index in mesh.Indices)
                counts[index]++;

            var corners = new int[mesh.VertexCount][];
            for (var i = 0; i < corners.Length; i++)
                corners[i] = new int[counts[i]];

            var fill = new int[mesh.VertexCount];
            for (var corner = 0; corner < mesh.Indices.Length; corner++)
            {
                var vertex = mesh.Indices[corner];
                corners[vertex][fill[vertex]++] = corner;
            }

            return corners;
        }
    }

    /// <summary>UV points of one channel.</summary>
    public sealed class UvChannelTopology
    {
        private readonly int[] _pointOfPhysical;
        private readonly int[][] _physicalOfPoint;
        private readonly int[] _logicalOfPoint;
        private readonly int[][] _pointsOfLogical;
        private readonly Vector2[] _positionOfPoint;
        private readonly int[][] _cornersOfPoint;

        public UvChannel Channel { get; }
        public int PointCount => _physicalOfPoint.Length;

        /// <summary>Logical vertices that have more than one UV point in this channel.</summary>
        public int SeamCount { get; }

        private UvChannelTopology(UvChannel channel, int[] pointOfPhysical, int[][] physicalOfPoint, int[] logicalOfPoint, int[][] pointsOfLogical, Vector2[] positionOfPoint, int[][] cornersOfPoint)
        {
            Channel = channel;
            _pointOfPhysical = pointOfPhysical;
            _physicalOfPoint = physicalOfPoint;
            _logicalOfPoint = logicalOfPoint;
            _pointsOfLogical = pointsOfLogical;
            _positionOfPoint = positionOfPoint;
            _cornersOfPoint = cornersOfPoint;
            SeamCount = pointsOfLogical.Count(x => x.Length > 1);
        }

        public int PointOfPhysical(int physicalVertex) => _pointOfPhysical[physicalVertex];
        public IReadOnlyList<int> PhysicalOfPoint(int point) => _physicalOfPoint[point];
        public int LogicalOfPoint(int point) => _logicalOfPoint[point];
        public IReadOnlyList<int> PointsOfLogical(int logicalVertex) => _pointsOfLogical[logicalVertex];
        public Vector2 PositionOfPoint(int point) => _positionOfPoint[point];

        /// <summary>Index buffer slots that reference any physical vertex of the point.</summary>
        public IReadOnlyList<int> CornersOfPoint(int point) => _cornersOfPoint[point];

        internal static UvChannelTopology Build(UvMeshSnapshot mesh, UvChannel channel, int[] logicalOfPhysical, int logicalCount, int[][] cornersOfPhysical, IReadOnlyDictionary<int, int>? pointTags)
        {
            var pointOfPhysical = new int[mesh.VertexCount];
            var lookup = new Dictionary<(int Logical, int U, int V, int Tag), int>(mesh.VertexCount);
            var members = new List<List<int>>();
            var logicalOfPoint = new List<int>();
            var positionOfPoint = new List<Vector2>();
            var pointsOfLogical = new List<int>[logicalCount];

            for (var i = 0; i < mesh.VertexCount; i++)
            {
                var uv = mesh.GetUv(i, channel);
                var logical = logicalOfPhysical[i];
                var tag = 0;
                pointTags?.TryGetValue(i, out tag);
                var key = (logical, BitConverter.SingleToInt32Bits(uv.X), BitConverter.SingleToInt32Bits(uv.Y), tag);
                if (!lookup.TryGetValue(key, out var point))
                {
                    point = members.Count;
                    lookup.Add(key, point);
                    members.Add([]);
                    logicalOfPoint.Add(logical);
                    positionOfPoint.Add(uv);
                    (pointsOfLogical[logical] ??= []).Add(point);
                }

                members[point].Add(i);
                pointOfPhysical[i] = point;
            }

            var physicalOfPoint = members.Select(x => x.ToArray()).ToArray();
            var cornersOfPoint = physicalOfPoint
                .Select(physical => physical.SelectMany(vertex => cornersOfPhysical[vertex]).Order().ToArray())
                .ToArray();

            return new UvChannelTopology(
                channel,
                pointOfPhysical,
                physicalOfPoint,
                logicalOfPoint.ToArray(),
                pointsOfLogical.Select(x => x?.ToArray() ?? []).ToArray(),
                positionOfPoint.ToArray(),
                cornersOfPoint);
        }
    }
}
