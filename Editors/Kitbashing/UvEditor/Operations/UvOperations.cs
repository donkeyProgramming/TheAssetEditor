using Editors.KitbasherEditor.UvEditor.Topology;
using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework;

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
        /// <summary>A merge needs at least two distinct UV points.</summary>
        NotEnoughPoints,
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
        /// for a merge the vertices of every merged point. The caller uses them to keep the points apart or together, and to select them.
        /// </summary>
        public IReadOnlyList<int> AffectedVertices { get; }

        private UvOperationResult(VertexPositionNormalTextureCustom[]? vertices, ushort[]? indices, UvOperationError error, IReadOnlyList<int> affected)
        {
            Vertices = vertices;
            Indices = indices;
            Error = error;
            AffectedVertices = affected;
        }

        public static UvOperationResult Success(VertexPositionNormalTextureCustom[] vertices, ushort[] indices, IReadOnlyList<int>? affected = null) =>
            new(vertices, indices, UvOperationError.None, affected ?? []);

        public static UvOperationResult Failure(UvOperationError error) => new(null, null, error, []);
    }

    /// <summary>The UV operations as pure functions from the topology of a snapshot to new vertex and index arrays.</summary>
    public static class UvOperations
    {
        /// <summary>
        /// Moves the selected UV points of one channel by <paramref name="delta"/>. Every physical vertex of a point moves, nothing else changes:
        /// not the other channel, not other points of the same logical vertex, not any other attribute.
        /// </summary>
        public static UvOperationResult Move(UvTopology topology, UvChannel channel, IEnumerable<int> points, Vector2 delta)
        {
            if (!IsFinite(delta))
                return UvOperationResult.Failure(UvOperationError.InvalidValue);

            return Transform(topology, channel, points, UvAffine.Translation(delta));
        }

        /// <summary>
        /// Applies <paramref name="transform"/> to the selected UV points of one channel, with the same guarantees as <see cref="Move"/>.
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

            return UvOperationResult.Success(vertices, (ushort[])topology.Mesh.Indices.Clone());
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
        /// vertex count would pass <see cref="UvMeshSnapshot.MaxVertexCount"/>, in which case nothing is built.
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
            if (mesh.VertexCount + copies.Count > UvMeshSnapshot.MaxVertexCount)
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
            return UvOperationResult.Success(vertices, indices, affected);
        }

        /// <summary>
        /// Puts every selected UV point of one channel at the same position: <paramref name="target"/>, or the average of the points. Only that UV channel of the
        /// involved physical vertices changes. Vertices are not joined and the 3D geometry does not change. Needs at least two distinct points.
        /// </summary>
        public static UvOperationResult Merge(UvTopology topology, UvChannel channel, IEnumerable<int> points, Vector2? target = null)
        {
            ArgumentNullException.ThrowIfNull(topology);
            ArgumentNullException.ThrowIfNull(points);

            var channelTopology = topology.Channel(channel);
            var selected = points.Where(point => point >= 0 && point < channelTopology.PointCount).Order().Distinct().ToList();
            if (selected.Count == 0)
                return UvOperationResult.Failure(UvOperationError.NothingSelected);
            if (selected.Count < 2)
                return UvOperationResult.Failure(UvOperationError.NotEnoughPoints);

            Vector2 position;
            if (target is { } given)
            {
                position = given;
            }
            else
            {
                double sumU = 0, sumV = 0;
                foreach (var point in selected)
                {
                    sumU += channelTopology.PositionOfPoint(point).X;
                    sumV += channelTopology.PositionOfPoint(point).Y;
                }

                position = new Vector2((float)(sumU / selected.Count), (float)(sumV / selected.Count));
            }

            if (!IsFinite(position))
                return UvOperationResult.Failure(UvOperationError.InvalidValue);

            var vertices = (VertexPositionNormalTextureCustom[])topology.Mesh.Vertices.Clone();
            var affected = new List<int>();
            foreach (var point in selected)
            {
                foreach (var physical in channelTopology.PhysicalOfPoint(point))
                {
                    SetUv(ref vertices[physical], channel, position);
                    affected.Add(physical);
                }
            }

            affected.Sort();
            return UvOperationResult.Success(vertices, (ushort[])topology.Mesh.Indices.Clone(), affected);
        }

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
