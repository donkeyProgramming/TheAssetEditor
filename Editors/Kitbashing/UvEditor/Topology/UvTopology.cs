using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework;

namespace Editors.KitbasherEditor.UvEditor.Topology
{
    /// <summary>
    /// Session topology of one mesh snapshot.
    /// <para>A logical vertex is a set of physical vertices that stand for the same vertex of the 3D shape. It is not read from the position alone: without
    /// <see cref="UvTopologyHints.LogicalOfPhysical"/> two physical vertices are one logical vertex when they have bit-identical position, normal and skinning (bone indices and
    /// weights) and the triangles of both run along the same edge (the same pair of positions). That is what a UV seam looks like. Tangent and binormal are not compared.
    /// Cases that can not be told apart from the data: shells that overlap exactly (same positions, normals and edges) look like a seam and are one logical vertex;
    /// shells that only touch in a corner, shells with different normals at the same position and vertices that no triangle uses stay independent. Nothing of this is stored
    /// in the mesh, so after closing and reopening the identity is inferred again.</para>
    /// <para>A UV point (per channel) groups physical vertices with bit-identical UV that belong to the same logical vertex and have the same tag. A weld group (tag below 0)
    /// ignores the logical vertex, so one point can stand for several logical vertices (many to many). A logical vertex has several points when it is on a UV seam.</para>
    /// Ids are dense and assigned in order of the first physical vertex that creates them, so the same snapshot and hints always give the same ids.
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

        /// <summary>The hints that describe exactly this topology: the tags that were used and the logical vertex of every physical vertex, whether given or inferred.</summary>
        public UvTopologyHints Hints { get; }

        private UvTopology(UvMeshSnapshot mesh, UvTopologyHints hints, int[] logicalOfPhysical, int[][] physicalOfLogical, int[][] cornersOfPhysical, UvChannelTopology[] channels)
        {
            Mesh = mesh;
            Hints = hints;
            _logicalOfPhysical = logicalOfPhysical;
            _physicalOfLogical = physicalOfLogical;
            _cornersOfPhysical = cornersOfPhysical;
            _channels = channels;
        }

        /// <summary>
        /// <paramref name="hints"/> carries what the data alone can not tell: which UV points are kept apart or welded (tags), and which physical vertices are the same
        /// logical vertex (so a split copy stays the logical vertex it was copied from). Without hints everything is inferred from the mesh.
        /// Throws <see cref="ArgumentException"/> when the logical vertices in the hints do not fit the mesh.
        /// </summary>
        public static UvTopology Build(UvMeshSnapshot mesh, UvTopologyHints? hints = null)
        {
            ArgumentNullException.ThrowIfNull(mesh);
            hints ??= UvTopologyHints.None;

            var logicalOfPhysical = hints.LogicalOfPhysical != null
                ? DenseLogicalVertices(mesh, hints.LogicalOfPhysical, out var physicalOfLogical)
                : InferLogicalVertices(mesh, out physicalOfLogical);
            var cornersOfPhysical = BuildCornerMap(mesh);
            var channels = new[]
            {
                UvChannelTopology.Build(mesh, UvChannel.Uv0, logicalOfPhysical, physicalOfLogical.Length, cornersOfPhysical, hints.TagsOf(UvChannel.Uv0)),
                UvChannelTopology.Build(mesh, UvChannel.Uv1, logicalOfPhysical, physicalOfLogical.Length, cornersOfPhysical, hints.TagsOf(UvChannel.Uv1)),
            };

            return new UvTopology(mesh, hints.WithLogicalOfPhysical(logicalOfPhysical), logicalOfPhysical, physicalOfLogical, cornersOfPhysical, channels);
        }

        public UvChannelTopology Channel(UvChannel channel) => _channels[(int)channel];

        public int LogicalOfPhysical(int physicalVertex) => _logicalOfPhysical[physicalVertex];

        /// <summary>
        /// True when both group the physical vertices the same way: the same logical vertices, and in both channels the same UV points. Tag numbers do not matter, only what they
        /// group, so an operation that only gives the points other tags (a stack of points that were already apart) is not a change of the topology.
        /// </summary>
        public bool HasSameStructureAs(UvTopology other)
        {
            ArgumentNullException.ThrowIfNull(other);
            if (PhysicalCount != other.PhysicalCount || LogicalCount != other.LogicalCount)
                return false;

            for (var vertex = 0; vertex < PhysicalCount; vertex++)
            {
                if (_logicalOfPhysical[vertex] != other._logicalOfPhysical[vertex])
                    return false;
            }

            foreach (var channel in new[] { UvChannel.Uv0, UvChannel.Uv1 })
            {
                var mine = Channel(channel);
                var theirs = other.Channel(channel);
                if (mine.PointCount != theirs.PointCount)
                    return false;

                for (var vertex = 0; vertex < PhysicalCount; vertex++)
                {
                    if (mine.PointOfPhysical(vertex) != theirs.PointOfPhysical(vertex))
                        return false;
                }
            }

            return true;
        }

        public IReadOnlyList<int> PhysicalOfLogical(int logicalVertex) => _physicalOfLogical[logicalVertex];

        /// <summary>Index buffer slots (triangle * 3 + k) that reference the physical vertex.</summary>
        public IReadOnlyList<int> CornersOfPhysical(int physicalVertex) => _cornersOfPhysical[physicalVertex];

        /// <summary>3D to UV: physical vertices, then their logical vertices, then every UV point of those logical vertices, welded points included. Out of range ids are ignored. Result is sorted and distinct.</summary>
        public IReadOnlyList<int> PhysicalToUvPoints(IEnumerable<int> physicalVertices, UvChannel channel)
        {
            var logical = MarkLogicalVerticesOfPhysical(physicalVertices);
            var channelTopology = Channel(channel);

            var result = new SortedSet<int>();
            for (var logicalVertex = 0; logicalVertex < logical.Length; logicalVertex++)
            {
                if (logical[logicalVertex])
                    result.UnionWith(channelTopology.PointsOfLogical(logicalVertex));
            }

            return result.ToList();
        }

        /// <summary>UV to 3D: UV points, then every logical vertex they stand for (several for a welded point), then every physical vertex of those logical vertices (so a seam is never torn). Out of range ids are ignored. Result is sorted and distinct.</summary>
        public IReadOnlyList<int> UvPointsToPhysical(IEnumerable<int> uvPoints, UvChannel channel)
        {
            var channelTopology = Channel(channel);
            var logical = new bool[LogicalCount];
            foreach (var point in uvPoints)
            {
                if (point < 0 || point >= channelTopology.PointCount)
                    continue;

                foreach (var logicalVertex in channelTopology.LogicalsOfPoint(point))
                    logical[logicalVertex] = true;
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

        /// <summary>Takes the logical vertices as given and only makes the numbers dense, in order of the first physical vertex.</summary>
        private static int[] DenseLogicalVertices(UvMeshSnapshot mesh, IReadOnlyList<int> given, out int[][] physicalOfLogical)
        {
            if (given.Count != mesh.VertexCount)
                throw new ArgumentException($"The logical vertices are for {given.Count} vertices, the mesh has {mesh.VertexCount}.");

            var dense = new Dictionary<int, int>();
            var logicalOfPhysical = new int[given.Count];
            var members = new List<List<int>>();
            for (var i = 0; i < given.Count; i++)
            {
                if (!dense.TryGetValue(given[i], out var logical))
                {
                    logical = members.Count;
                    dense.Add(given[i], logical);
                    members.Add([]);
                }

                members[logical].Add(i);
                logicalOfPhysical[i] = logical;
            }

            physicalOfLogical = members.Select(x => x.ToArray()).ToArray();
            return logicalOfPhysical;
        }

        /// <summary>See the class remarks for the rule. Union-find over the physical vertices, so the result does not depend on the order of the triangles.</summary>
        private static int[] InferLogicalVertices(UvMeshSnapshot mesh, out int[][] physicalOfLogical)
        {
            var vertices = mesh.Vertices;
            var count = vertices.Length;

            // Vertices that have the same position, normal and skinning are candidates for one logical vertex
            var positions = new Dictionary<(int, int, int), int>(count);
            var positionOf = new int[count];
            var attributeGroups = new Dictionary<VertexIdentity, int>(count);
            var groupOf = new int[count];
            for (var i = 0; i < count; i++)
            {
                var position = vertices[i].Position;
                var positionKey = (Bits(position.X), Bits(position.Y), Bits(position.Z));
                if (!positions.TryGetValue(positionKey, out var positionId))
                    positions.Add(positionKey, positionId = positions.Count);

                positionOf[i] = positionId;
                var identity = new VertexIdentity(positionId, vertices[i]);
                if (!attributeGroups.TryGetValue(identity, out var group))
                    attributeGroups.Add(identity, group = attributeGroups.Count);

                groupOf[i] = group;
            }

            // A candidate pair is joined when a triangle edge of each runs to the same position
            var parent = new int[count];
            for (var i = 0; i < count; i++)
                parent[i] = i;

            var firstOfEdge = new Dictionary<(int Group, int Neighbour), int>(mesh.Indices.Length);
            var indices = mesh.Indices;
            for (var corner = 0; corner + 2 < indices.Length; corner += 3)
            {
                for (var k = 0; k < 3; k++)
                {
                    var vertex = indices[corner + k];
                    JoinOnEdge(vertex, indices[corner + (k + 1) % 3]);
                    JoinOnEdge(vertex, indices[corner + (k + 2) % 3]);
                }
            }

            var dense = new Dictionary<int, int>();
            var logicalOfPhysical = new int[count];
            var members = new List<List<int>>();
            for (var i = 0; i < count; i++)
            {
                var root = Find(i);
                if (!dense.TryGetValue(root, out var logical))
                {
                    logical = members.Count;
                    dense.Add(root, logical);
                    members.Add([]);
                }

                members[logical].Add(i);
                logicalOfPhysical[i] = logical;
            }

            physicalOfLogical = members.Select(x => x.ToArray()).ToArray();
            return logicalOfPhysical;

            void JoinOnEdge(int vertex, int neighbour)
            {
                var key = (groupOf[vertex], positionOf[neighbour]);
                if (!firstOfEdge.TryGetValue(key, out var first))
                {
                    firstOfEdge.Add(key, vertex);
                    return;
                }

                var a = Find(first);
                var b = Find(vertex);
                if (a != b)
                    parent[Math.Max(a, b)] = Math.Min(a, b);
            }

            int Find(int vertex)
            {
                while (parent[vertex] != vertex)
                {
                    parent[vertex] = parent[parent[vertex]];
                    vertex = parent[vertex];
                }

                return vertex;
            }
        }

        private static int Bits(float value) => BitConverter.SingleToInt32Bits(value);

        /// <summary>Position (as an id of the exact bit pattern), normal and skinning of a vertex, compared bit by bit.</summary>
        private readonly record struct VertexIdentity(int Position, int Nx, int Ny, int Nz, int I0, int I1, int I2, int I3, int W0, int W1, int W2, int W3)
        {
            public VertexIdentity(int position, VertexPositionNormalTextureCustom vertex) : this(
                position,
                Bits(vertex.Normal.X), Bits(vertex.Normal.Y), Bits(vertex.Normal.Z),
                Bits(vertex.BlendIndices.X), Bits(vertex.BlendIndices.Y), Bits(vertex.BlendIndices.Z), Bits(vertex.BlendIndices.W),
                Bits(vertex.BlendWeights.X), Bits(vertex.BlendWeights.Y), Bits(vertex.BlendWeights.Z), Bits(vertex.BlendWeights.W))
            {
            }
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

    /// <summary>
    /// UV points of one channel. A point stands for one or more logical vertices (more than one only for a weld group, see <see cref="UvTopologyHints"/>),
    /// and a logical vertex has more than one point when it is on a UV seam.
    /// </summary>
    public sealed class UvChannelTopology
    {
        private readonly int[] _pointOfPhysical;
        private readonly int[][] _physicalOfPoint;
        private readonly int[][] _logicalsOfPoint;
        private readonly int[][] _pointsOfLogical;
        private readonly Vector2[] _positionOfPoint;
        private readonly int[][] _cornersOfPoint;

        public UvChannel Channel { get; }
        public int PointCount => _physicalOfPoint.Length;

        /// <summary>Logical vertices that have more than one UV point in this channel.</summary>
        public int SeamCount { get; }

        private UvChannelTopology(UvChannel channel, int[] pointOfPhysical, int[][] physicalOfPoint, int[][] logicalsOfPoint, int[][] pointsOfLogical, Vector2[] positionOfPoint, int[][] cornersOfPoint)
        {
            Channel = channel;
            _pointOfPhysical = pointOfPhysical;
            _physicalOfPoint = physicalOfPoint;
            _logicalsOfPoint = logicalsOfPoint;
            _pointsOfLogical = pointsOfLogical;
            _positionOfPoint = positionOfPoint;
            _cornersOfPoint = cornersOfPoint;
            SeamCount = pointsOfLogical.Count(x => x.Length > 1);
        }

        public int PointOfPhysical(int physicalVertex) => _pointOfPhysical[physicalVertex];
        public IReadOnlyList<int> PhysicalOfPoint(int point) => _physicalOfPoint[point];

        /// <summary>The logical vertices the point stands for, sorted. One for an ordinary point, several for a welded one.</summary>
        public IReadOnlyList<int> LogicalsOfPoint(int point) => _logicalsOfPoint[point];

        /// <summary>The points that stand for the logical vertex (welded points included), sorted.</summary>
        public IReadOnlyList<int> PointsOfLogical(int logicalVertex) => _pointsOfLogical[logicalVertex];
        public Vector2 PositionOfPoint(int point) => _positionOfPoint[point];

        /// <summary>Index buffer slots that reference any physical vertex of the point.</summary>
        public IReadOnlyList<int> CornersOfPoint(int point) => _cornersOfPoint[point];

        internal static UvChannelTopology Build(UvMeshSnapshot mesh, UvChannel channel, int[] logicalOfPhysical, int logicalCount, int[][] cornersOfPhysical, IReadOnlyDictionary<int, int> pointTags)
        {
            var pointOfPhysical = new int[mesh.VertexCount];
            var lookup = new Dictionary<(int Logical, int U, int V, int Tag), int>(mesh.VertexCount);
            var members = new List<List<int>>();
            var positionOfPoint = new List<Vector2>();

            for (var i = 0; i < mesh.VertexCount; i++)
            {
                var uv = mesh.GetUv(i, channel);
                pointTags.TryGetValue(i, out var tag);

                // A weld group is one point whatever the logical vertex is
                var logical = tag < 0 ? -1 : logicalOfPhysical[i];
                var key = (logical, BitConverter.SingleToInt32Bits(uv.X), BitConverter.SingleToInt32Bits(uv.Y), tag);
                if (!lookup.TryGetValue(key, out var point))
                {
                    point = members.Count;
                    lookup.Add(key, point);
                    members.Add([]);
                    positionOfPoint.Add(uv);
                }

                members[point].Add(i);
                pointOfPhysical[i] = point;
            }

            var physicalOfPoint = members.Select(x => x.ToArray()).ToArray();
            var logicalsOfPoint = physicalOfPoint
                .Select(physical => physical.Select(vertex => logicalOfPhysical[vertex]).Distinct().Order().ToArray())
                .ToArray();

            var pointsOfLogical = new List<int>[logicalCount];
            for (var point = 0; point < logicalsOfPoint.Length; point++)
            {
                foreach (var logical in logicalsOfPoint[point])
                    (pointsOfLogical[logical] ??= []).Add(point);
            }

            var cornersOfPoint = physicalOfPoint
                .Select(physical => physical.SelectMany(vertex => cornersOfPhysical[vertex]).Order().ToArray())
                .ToArray();

            return new UvChannelTopology(
                channel,
                pointOfPhysical,
                physicalOfPoint,
                logicalsOfPoint,
                pointsOfLogical.Select(x => x?.ToArray() ?? []).ToArray(),
                positionOfPoint.ToArray(),
                cornersOfPoint);
        }
    }
}
