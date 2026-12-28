using Editors.KitbasherEditor.UvEditor.Topology;
using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework;
using Shared.GameFormats.RigidModel;

namespace Editors.KitbasherEditor.UvEditor.Operations
{
    public enum UvOperationError
    {
        None,
        NothingSelected,
        InvalidValue,
        /// <summary>The selected corners belong to whole UV points only, so there is nothing to detach.</summary>
        NothingToSplit,
        /// <summary>The split would need more vertices than an index buffer can address.</summary>
        VertexLimitExceeded,
        /// <summary>Stack and weld need at least two distinct UV points.</summary>
        NotEnoughPoints,
        /// <summary>A stack or weld request names a UV point twice or one that does not exist in the topology (a stale id).</summary>
        InvalidPoint,
    }

    /// <summary>The new arrays of an operation, or the reason it was refused. An operation never changes its input.</summary>
    public sealed class UvOperationResult
    {
        public VertexPositionNormalTextureCustom[]? Vertices { get; }
        public ushort[]? Indices { get; }
        public UvOperationError Error { get; }
        public bool Succeeded => Error == UvOperationError.None;

        /// <summary>
        /// The physical vertices the operation is about. For a split these are the vertices of the detached side (new copies and the vertices that were moved over),
        /// for a stack or weld the vertices of every involved point.
        /// </summary>
        public IReadOnlyList<int> AffectedVertices { get; }

        /// <summary>The logical vertices of <see cref="AffectedVertices"/>, sorted. Their identity does not change in any operation.</summary>
        public IReadOnlyList<int> AffectedLogicalVertices { get; }

        /// <summary>
        /// The tags and logical vertices that go with <see cref="Vertices"/> and <see cref="Indices"/>. The caller keeps them with the new mesh state (see <see cref="UvTopologyMemory"/>)
        /// and gives them to <see cref="UvTopology.Build"/> when it builds the topology of that state, otherwise a split would be forgotten and a weld lost.
        /// </summary>
        public UvTopologyHints? Hints { get; }

        private UvOperationResult(VertexPositionNormalTextureCustom[]? vertices, ushort[]? indices, UvOperationError error, IReadOnlyList<int> affected, IReadOnlyList<int> affectedLogical, UvTopologyHints? hints)
        {
            Vertices = vertices;
            Indices = indices;
            Error = error;
            AffectedVertices = affected;
            AffectedLogicalVertices = affectedLogical;
            Hints = hints;
        }

        public static UvOperationResult Success(VertexPositionNormalTextureCustom[] vertices, ushort[] indices, UvTopologyHints hints, IReadOnlyList<int>? affected = null, IReadOnlyList<int>? affectedLogical = null) =>
            new(vertices, indices, UvOperationError.None, affected ?? [], affectedLogical ?? [], hints);

        public static UvOperationResult Failure(UvOperationError error) => new(null, null, error, [], [], null);
    }

    /// <summary>The UV operations as pure functions from the topology of a snapshot to new vertex and index arrays.</summary>
    public static class UvOperations
    {
        /// <summary>
        /// Applies <paramref name="transform"/> to the selected UV points of one channel. Every physical vertex of a point is transformed, nothing else changes:
        /// not the other channel, not other points of the same logical vertex, not any other attribute.
        /// The transform has to be given in absolute UV coordinates (pivot included), so it always starts from the baseline snapshot.
        /// </summary>
        public static UvOperationResult Transform(UvTopology topology, UvChannel channel, IEnumerable<int> points, UvAffine transform)
        {
            ArgumentNullException.ThrowIfNull(topology);
            ArgumentNullException.ThrowIfNull(points);

            if (!transform.IsFinite)
                return UvOperationResult.Failure(UvOperationError.InvalidValue);

            var channelTopology = topology.Channel(channel);
            var selected = points.Where(point => point >= 0 && point < channelTopology.PointCount).ToHashSet();
            if (selected.Count == 0)
                return UvOperationResult.Failure(UvOperationError.NothingSelected);

            var vertices = (VertexPositionNormalTextureCustom[])topology.Mesh.Vertices.Clone();
            foreach (var point in selected)
            {
                foreach (var physical in channelTopology.PhysicalOfPoint(point))
                {
                    var moved = transform.Apply(UvMeshSnapshot.GetUv(vertices[physical], channel));
                    if (!IsFinite(moved))
                        return UvOperationResult.Failure(UvOperationError.InvalidValue);

                    SetUv(ref vertices[physical], channel, moved);
                }
            }

            return UvOperationResult.Success(vertices, (ushort[])topology.Mesh.Indices.Clone(), topology.Hints);
        }

        /// <summary>The corners (index buffer slots) of every triangle whose three corners all belong to selected UV points. This is what "split the selection off" means.</summary>
        public static IReadOnlyList<int> CornersOfSelectedFaces(UvTopology topology, UvChannel channel, IEnumerable<int> points)
        {
            ArgumentNullException.ThrowIfNull(topology);
            ArgumentNullException.ThrowIfNull(points);

            var channelTopology = topology.Channel(channel);
            var selected = points.Where(point => point >= 0 && point < channelTopology.PointCount).ToHashSet();
            var indices = topology.Mesh.Indices;
            var corners = new List<int>();
            for (var corner = 0; corner + 2 < indices.Length; corner += 3)
            {
                if (selected.Contains(channelTopology.PointOfPhysical(indices[corner]))
                    && selected.Contains(channelTopology.PointOfPhysical(indices[corner + 1]))
                    && selected.Contains(channelTopology.PointOfPhysical(indices[corner + 2])))
                {
                    corners.AddRange([corner, corner + 1, corner + 2]);
                }
            }

            return corners;
        }

        /// <summary>
        /// Detaches the selected corners from the UV points they share with other corners. For every physical vertex that is used by selected and by other
        /// corners, a full copy (all attributes, both UV channels) is appended and only the selected corners are redirected to it. 3D geometry does not change.
        /// Points whose corners are all selected are left alone. Refused when no corner is selected, when there is nothing to detach, or when the new
        /// vertex count would pass <see cref="RmvMesh.MaxVertexCount"/>, in which case nothing is built.
        /// </summary>
        public static UvOperationResult Split(UvTopology topology, UvChannel channel, IEnumerable<int> corners)
        {
            ArgumentNullException.ThrowIfNull(topology);
            ArgumentNullException.ThrowIfNull(corners);

            var mesh = topology.Mesh;
            var selected = corners.Where(corner => corner >= 0 && corner < mesh.CornerCount).ToHashSet();
            if (selected.Count == 0)
                return UvOperationResult.Failure(UvOperationError.NothingSelected);

            var channelTopology = topology.Channel(channel);
            var selectedOfPhysical = selected
                .GroupBy(corner => (int)mesh.Indices[corner])
                .ToDictionary(group => group.Key, group => group.Order().ToList());

            var copies = new List<int>();
            var movedOver = new List<int>();
            foreach (var point in selectedOfPhysical.Keys.Select(channelTopology.PointOfPhysical).Distinct().Order())
            {
                if (channelTopology.CornersOfPoint(point).All(selected.Contains))
                    continue;

                foreach (var physical in channelTopology.PhysicalOfPoint(point))
                {
                    if (!selectedOfPhysical.TryGetValue(physical, out var used))
                        continue;

                    if (topology.CornersOfPhysical(physical).Count == used.Count)
                        movedOver.Add(physical);
                    else
                        copies.Add(physical);
                }
            }

            if (copies.Count == 0)
                return UvOperationResult.Failure(UvOperationError.NothingToSplit);
            if (mesh.VertexCount + copies.Count > RmvMesh.MaxVertexCount)
                return UvOperationResult.Failure(UvOperationError.VertexLimitExceeded);

            var vertices = new VertexPositionNormalTextureCustom[mesh.VertexCount + copies.Count];
            Array.Copy(mesh.Vertices, vertices, mesh.VertexCount);
            var indices = (ushort[])mesh.Indices.Clone();
            var affected = new List<int>(movedOver);
            for (var i = 0; i < copies.Count; i++)
            {
                var copy = mesh.VertexCount + i;
                vertices[copy] = mesh.Vertices[copies[i]];
                foreach (var corner in selectedOfPhysical[copies[i]])
                    indices[corner] = (ushort)copy;
                affected.Add(copy);
            }

            affected.Sort();
            var logical = topology.Hints.LogicalOfPhysical!.Concat(copies.Select(copy => topology.LogicalOfPhysical(copy))).ToArray();
            return UvOperationResult.Success(vertices, indices, SplitHints(topology, channel, copies, affected, logical), affected, LogicalsOf(logical, affected));
        }

        /// <summary>
        /// The copies are the same logical vertex as the vertex they were copied from, and keep its tags in both channels. In the split channel the detached vertices get
        /// tags of their own (one per tag they had), so they stay points of their own while the UV is still the same. A weld group that is detached stays a weld group.
        /// </summary>
        private static UvTopologyHints SplitHints(UvTopology topology, UvChannel channel, List<int> copies, List<int> detached, int[] logical)
        {
            var hints = topology.Hints.WithLogicalOfPhysical(logical);
            foreach (var tagChannel in new[] { UvChannel.Uv0, UvChannel.Uv1 })
            {
                var tags = new Dictionary<int, int>(topology.Hints.TagsOf(tagChannel));
                for (var i = 0; i < copies.Count; i++)
                {
                    if (tags.TryGetValue(copies[i], out var inherited))
                        tags[topology.PhysicalCount + i] = inherited;
                }

                if (tagChannel == channel)
                {
                    var next = topology.Hints.NextFreeTag(channel);
                    var replacement = new Dictionary<int, int>();
                    foreach (var vertex in detached)
                    {
                        tags.TryGetValue(vertex, out var old);
                        if (!replacement.TryGetValue(old, out var tag))
                        {
                            tag = old < 0 ? -next : next;
                            next++;
                            replacement.Add(old, tag);
                        }

                        tags[vertex] = tag;
                    }
                }

                hints = hints.WithTags(tagChannel, tags);
            }

            return hints;
        }

        /// <summary>
        /// Stack / align: puts every selected UV point of one channel at the average position of the points and nothing else. The points stay separate points
        /// (they get tags of their own, so they do not turn into one point because they now share a coordinate), with the same corners and the same logical vertices.
        /// Selecting one of them does not select the others. Needs at least two distinct points, see <see cref="UvOperationError.InvalidPoint"/> for what is refused.
        /// Only that UV channel of the involved physical vertices changes. Vertices are not joined and the 3D geometry does not change.
        /// </summary>
        public static UvOperationResult Stack(UvTopology topology, UvChannel channel, IEnumerable<int> points) => Align(topology, channel, points, weld: false);

        /// <summary>
        /// Weld / merge: puts the selected UV points of one channel at their average position and makes them one UV point. That point keeps every corner of the
        /// welded points and stands for all their logical vertices, which stay distinct logical vertices. Nothing about the 3D side changes, not the positions,
        /// not any other attribute, not the index buffer and no vertex is added or removed. Selecting the point selects all its logical vertices, and selecting any one
        /// of them selects the point. A later split detaches corners from it again. Same requirements as <see cref="Stack"/>.
        /// A weld of points that already have the same coordinate changes the topology only, the arrays stay as they are.
        /// </summary>
        public static UvOperationResult Weld(UvTopology topology, UvChannel channel, IEnumerable<int> points) => Align(topology, channel, points, weld: true);

        private static UvOperationResult Align(UvTopology topology, UvChannel channel, IEnumerable<int> points, bool weld)
        {
            ArgumentNullException.ThrowIfNull(topology);
            ArgumentNullException.ThrowIfNull(points);

            var channelTopology = topology.Channel(channel);
            var requested = points.ToList();
            if (requested.Any(point => point < 0 || point >= channelTopology.PointCount))
                return UvOperationResult.Failure(UvOperationError.InvalidPoint);

            var selected = requested.Distinct().Order().ToList();
            if (selected.Count == 0)
                return UvOperationResult.Failure(UvOperationError.NothingSelected);
            if (selected.Count < 2)
                return UvOperationResult.Failure(UvOperationError.NotEnoughPoints);
            if (selected.Count != requested.Count)
                return UvOperationResult.Failure(UvOperationError.InvalidPoint);

            double sumU = 0, sumV = 0;
            foreach (var point in selected)
            {
                var current = channelTopology.PositionOfPoint(point);
                if (!IsFinite(current))
                    return UvOperationResult.Failure(UvOperationError.InvalidValue);

                sumU += current.X;
                sumV += current.Y;
            }

            var position = new Vector2((float)(sumU / selected.Count), (float)(sumV / selected.Count));
            if (!IsFinite(position))
                return UvOperationResult.Failure(UvOperationError.InvalidValue);

            var vertices = (VertexPositionNormalTextureCustom[])topology.Mesh.Vertices.Clone();
            var tags = new Dictionary<int, int>(topology.Hints.TagsOf(channel));
            var next = topology.Hints.NextFreeTag(channel);
            var affected = new List<int>();
            var weldTag = -next;
            foreach (var point in selected)
            {
                var physicalOfPoint = channelTopology.PhysicalOfPoint(point);
                tags.TryGetValue(physicalOfPoint[0], out var oldTag);

                // A weld group keeps its tag when stacked, any other point gets a tag of its own so it stays a point of its own
                var tag = weld ? weldTag : oldTag < 0 ? oldTag : ++next;
                foreach (var physical in physicalOfPoint)
                {
                    SetUv(ref vertices[physical], channel, position);
                    tags[physical] = tag;
                    affected.Add(physical);
                }
            }

            affected.Sort();
            var logical = topology.Hints.LogicalOfPhysical!.ToArray();
            return UvOperationResult.Success(vertices, (ushort[])topology.Mesh.Indices.Clone(), topology.Hints.WithTags(channel, tags), affected, LogicalsOf(logical, affected));
        }

        private static IReadOnlyList<int> LogicalsOf(int[] logicalOfPhysical, IEnumerable<int> physicalVertices) =>
            physicalVertices.Select(vertex => logicalOfPhysical[vertex]).Distinct().Order().ToList();

        private static void SetUv(ref VertexPositionNormalTextureCustom vertex, UvChannel channel, Vector2 uv)
        {
            if (channel == UvChannel.Uv0)
                vertex.TextureCoordinate = uv;
            else
                vertex.TextureCoordinate1 = uv;
        }

        private static bool IsFinite(Vector2 value) => float.IsFinite(value.X) && float.IsFinite(value.Y);
    }
}
