namespace Editors.KitbasherEditor.UvEditor.Viewing
{
    /// <summary>An edge between two UV points. A seam is a mesh edge whose two sides do not share the same UV points.</summary>
    public readonly record struct UvEdge(int PointA, int PointB, bool IsSeam);

    public static class UvEdges
    {
        /// <summary>
        /// One entry per distinct pair of UV points that a triangle edge connects. A mesh edge is a pair of logical vertices, so triangles that
        /// share it but disagree on the UV points give several entries for it, and all of them are seams. Degenerate edges are skipped.
        /// </summary>
        public static IReadOnlyList<UvEdge> Build(Topology.UvTopology topology, Topology.UvChannel channel)
        {
            ArgumentNullException.ThrowIfNull(topology);

            var uv = topology.Channel(channel);
            var indices = topology.Mesh.Indices;
            var pairsOfEdge = new Dictionary<(int A, int B), List<(int A, int B)>>();

            for (var triangle = 0; triangle + 2 < indices.Length; triangle += 3)
            {
                for (var k = 0; k < 3; k++)
                {
                    var first = indices[triangle + k];
                    var second = indices[triangle + (k + 1) % 3];
                    var logicalA = topology.LogicalOfPhysical(first);
                    var logicalB = topology.LogicalOfPhysical(second);
                    if (logicalA == logicalB)
                        continue;

                    var pointA = uv.PointOfPhysical(first);
                    var pointB = uv.PointOfPhysical(second);
                    if (logicalA > logicalB)
                    {
                        (logicalA, logicalB) = (logicalB, logicalA);
                        (pointA, pointB) = (pointB, pointA);
                    }

                    if (!pairsOfEdge.TryGetValue((logicalA, logicalB), out var pairs))
                        pairsOfEdge.Add((logicalA, logicalB), pairs = []);
                    if (!pairs.Contains((pointA, pointB)))
                        pairs.Add((pointA, pointB));
                }
            }

            var result = new List<UvEdge>(pairsOfEdge.Count);
            foreach (var pairs in pairsOfEdge.Values)
            {
                var isSeam = pairs.Count > 1;
                foreach (var (a, b) in pairs)
                    result.Add(new UvEdge(a, b, isSeam));
            }

            return result;
        }
    }
}
