using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Navigation;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using static Editors.KitbasherEditor.Interactions.KitbashScreenRegion;

namespace Editors.KitbasherEditor.Interactions
{
    public sealed partial class KitbashInteractionHost
    {
        private Vector2? _edgeStart;

        private bool TryDefaultEdgeGesture(ViewportButtonTransition edge)
        {
            if (edge.Button != MouseButton.Left || _selection.GetState() is not EdgeSelectionState current)
                return false;

            if (edge.IsPressed)
            {
                if (edge.Modifiers.HasFlag(ViewportModifiers.Alt))
                    return false;
                _edgeStart = edge.LogicalPosition;
                return true;
            }

            if (_edgeStart is not { } start || _context is not { } context)
                return false;
            _edgeStart = null;
            var position = edge.LogicalPosition;
            var query = Vector2.DistanceSquared(start, position) >= 16
                ? new KitbashSelectionQuery(KitbashSelectionShape.Box, start, position)
                : new KitbashSelectionQuery(KitbashSelectionShape.Point, position);
            if (!TryPickSelection(query, out var draft) || !TryBeginSelection(context, out var session))
                return true;

            using (session)
            {
                var picked = draft.Edges ?? [];
                var edges = current.SelectedEdges.ToHashSet();
                if (edge.Modifiers.HasFlag(ViewportModifiers.Control))
                    edges.ExceptWith(picked);
                else if (edge.Modifiers.HasFlag(ViewportModifiers.Shift))
                    edges.UnionWith(picked);
                else
                    edges = picked.ToHashSet();
                var active = draft.ActiveEdge is { } hit && edges.Contains(hit) ? hit : current.ActiveEdge;
                if (session!.TryReplacePreview(draft with { Edges = edges.ToArray(), ActiveEdge =
                    active is { } item && edges.Contains(item) ? item : null }))
                    session.TryCommit();
            }

            return true;
        }

        internal bool TryPickSelection(in KitbashSelectionQuery query, out KitbashSelectionDraft draft)
        {
            draft = default;
            var metrics = Metrics;
            var region = new KitbashScreenRegion(query);
            var state = _selection.GetState();
            var mode = state.Mode;
            if (!metrics.IsValid || !region.IsValid || mode is not (GeometrySelectionMode.Object or GeometrySelectionMode.Vertex
                or GeometrySelectionMode.Edge or GeometrySelectionMode.Face))
                return false;

            var target = state.GetSingleSelectedObject() as Rmv2MeshNode;
            if (mode != GeometrySelectionMode.Object && (target == null || !IsSelectable(target)))
                return false;

            var camera = Camera;
            var matrix = camera.View * camera.Projection;
            var projected = new List<ProjectedMesh>();
            foreach (var mesh in _scene.GetEnumeratorConditional(node => node is Rmv2MeshNode).OfType<Rmv2MeshNode>())
            {
                if (!IsVisible(mesh) || (query.XRay && mode != GeometrySelectionMode.Object && !ReferenceEquals(mesh, target)) ||
                    !TryGetMeshPoseSource(mesh, out var pose, out var geometry))
                    continue;

                var clips = new Vector4[geometry.VertexCount()];
                var vertices = new Vector3?[clips.Length];
                for (var i = 0; i < vertices.Length; i++)
                {
                    clips[i] = Vector4.Transform(new Vector4(pose.GetProjectedWorldVertex(i), 1), matrix);
                    if (KitbashProjection.TryProject(clips[i], metrics.LogicalSize, out var screen))
                        vertices[i] = screen;
                }
                projected.Add(new ProjectedMesh(mesh, geometry.IndexArray, clips, vertices, metrics.LogicalSize));
            }

            var depth = query.XRay ? null : new SelectionDepthGrid(metrics.LogicalSize, projected.Sum(mesh => (long)mesh.Indices.Length / 3));
            var frontFaces = new List<(int Offset, ScreenTriangle Triangle)>();
            if (depth != null)
            {
                foreach (var mesh in projected)
                {
                    var collectFaces = mode != GeometrySelectionMode.Object && ReferenceEquals(mesh.Mesh, target);
                    foreach (var face in mesh.Triangles())
                    {
                        if (!face.Triangle.IsFrontFacing)
                            continue;
                        depth.Add(face.Triangle);
                        if (collectFaces)
                            frontFaces.Add(face);
                    }
                }
            }

            var through = query.XRay;
            var point = query.Start;
            var single = query.Shape == KitbashSelectionShape.Point;
            bool Visible(Vector3 hit) => hit.X >= 0 && hit.Y >= 0 && hit.X <= metrics.LogicalSize.X && hit.Y <= metrics.LogicalSize.Y &&
                (depth == null || depth.IsVisible(hit));
            float Score(Vector3 hit) => Vector2.DistanceSquared(point, XY(hit));

            if (mode == GeometrySelectionMode.Object)
            {
                var hits = projected.Where(mesh => IsSelectable(mesh.Mesh)).SelectMany(mesh => mesh.Triangles()
                    .Where(item => through || item.Triangle.IsFrontFacing)
                    .SelectMany(item => region.TriangleHits(item.Triangle)).Where(Visible).Select(hit => (mesh.Mesh, Hit: hit)));
                var picked = single ? hits.OrderBy(item => item.Hit.Z).Take(1) : hits;
                draft = new KitbashSelectionDraft(mode, picked.Select(item => item.Mesh).Distinct().ToArray());
                return true;
            }

            var candidate = projected.Find(mesh => ReferenceEquals(mesh.Mesh, target));
            if (candidate == null)
                return false;
            var meshList = new[] { candidate.Mesh };
            if (mode == GeometrySelectionMode.Face)
            {
                var faces = through ? candidate.Triangles() : frontFaces;
                var hits = faces.SelectMany(item => region.TriangleHits(item.Triangle).Where(Visible)
                    .Select(hit => (item.Offset, Hit: hit)));
                var picked = single ? hits.OrderBy(item => item.Hit.Z).Take(1) : hits;
                draft = new KitbashSelectionDraft(mode, meshList, picked.Select(item => item.Offset).Distinct().ToArray());
                return true;
            }

            if (mode == GeometrySelectionMode.Vertex)
            {
                var indices = through ? Enumerable.Range(0, candidate.Vertices.Length) : candidate.FrontVertices(frontFaces);
                var hits = indices.Where(index => candidate.Vertices[index] is { } hit && region.Contains(XY(hit)) && Visible(hit));
                if (single)
                    hits = hits.OrderBy(index => Score(candidate.Vertices[index]!.Value)).ThenBy(index => candidate.Vertices[index]!.Value.Z).Take(1);
                draft = new KitbashSelectionDraft(mode, meshList, hits.ToArray());
                return true;
            }

            var topology = through ? GetEdgeTopology(candidate.Mesh.Geometry).Edges :
                frontFaces.SelectMany(item => candidate.EdgesAt(item.Offset)).Distinct();
            IEnumerable<(MeshEdge Edge, Vector3 Hit)> EdgeHits(MeshEdge item)
            {
                if (KitbashProjection.TryProjectSegment(candidate.Clips[item.MinVertexIndex], candidate.Clips[item.MaxVertexIndex],
                    metrics.LogicalSize, out var start, out var end))
                    return region.SegmentHits(start, end).Where(Visible).Select(hit => (item, hit));
                return [];
            }
            var edgeHits = topology.Where(item => item.MinVertexIndex != item.MaxVertexIndex).SelectMany(EdgeHits);
            if (single)
                edgeHits = edgeHits.OrderBy(item => Score(item.Hit)).ThenBy(item => item.Hit.Z).Take(1);
            var edges = edgeHits.Select(item => item.Edge).Distinct().ToArray();
            draft = new KitbashSelectionDraft(mode, meshList, Edges: edges, ActiveEdge: edges.Length == 0 ? null : edges[^1]);
            return true;
        }

        private sealed record ProjectedMesh(Rmv2MeshNode Mesh, ushort[] Indices, Vector4[] Clips,
            Vector3?[] Vertices, Vector2 LogicalSize)
        {
            internal IEnumerable<(int Offset, ScreenTriangle Triangle)> Triangles()
            {
                for (var i = 0; i + 2 < Indices.Length; i += 3)
                {
                    var a = Indices[i];
                    var b = Indices[i + 1];
                    var c = Indices[i + 2];
                    if (a >= Clips.Length || b >= Clips.Length || c >= Clips.Length)
                        continue;
                    if (Vertices[a] is { } first && Vertices[b] is { } second && Vertices[c] is { } third)
                        yield return (i, new ScreenTriangle(first, second, third));
                    else
                        foreach (var triangle in KitbashProjection.ProjectTriangle(Clips[a], Clips[b], Clips[c], LogicalSize))
                            yield return (i, triangle);
                }
            }

            internal IEnumerable<int> FrontVertices(List<(int Offset, ScreenTriangle Triangle)> frontFaces)
            {
                var seen = new bool[Vertices.Length];
                foreach (var face in frontFaces)
                {
                    for (var i = face.Offset; i < face.Offset + 3; i++)
                    {
                        var vertex = Indices[i];
                        if (!seen[vertex])
                        {
                            seen[vertex] = true;
                            yield return vertex;
                        }
                    }
                }
            }

            internal IEnumerable<MeshEdge> EdgesAt(int offset)
            {
                var a = Indices[offset];
                var b = Indices[offset + 1];
                var c = Indices[offset + 2];
                yield return new MeshEdge(a, b);
                yield return new MeshEdge(b, c);
                yield return new MeshEdge(c, a);
            }
        }

        private sealed class SelectionDepthGrid
        {
            private readonly Vector2 _size;
            private readonly int _cellsPerAxis;
            private readonly List<int>?[] _cells;
            private readonly List<ScreenTriangle> _triangles = [];

            internal SelectionDepthGrid(Vector2 size, long triangleCount)
            {
                _size = size;
                _cellsPerAxis = triangleCount <= 8192 ? 32 : triangleCount <= 65536 ? 64 : 128;
                _cells = new List<int>[_cellsPerAxis * _cellsPerAxis];
            }

            private int Cell(float position, float extent) =>
                Math.Min(_cellsPerAxis - 1, (int)(Math.Clamp(position / extent, 0, 1) * _cellsPerAxis));

            internal void Add(ScreenTriangle triangle)
            {
                var minimum = XY(Vector3.Min(triangle.A, Vector3.Min(triangle.B, triangle.C)));
                var maximum = XY(Vector3.Max(triangle.A, Vector3.Max(triangle.B, triangle.C)));
                // Keep the edge tolerance of the exact depth test across cell boundaries.
                var padding = (maximum - minimum) * (2 * ScreenTriangle.DepthTolerance);
                minimum -= padding;
                maximum += padding;
                if (maximum.X < 0 || maximum.Y < 0 || minimum.X > _size.X || minimum.Y > _size.Y)
                    return;

                var maxX = Cell(maximum.X, _size.X);
                var maxY = Cell(maximum.Y, _size.Y);
                var minX = Cell(minimum.X, _size.X);
                var triangleIndex = _triangles.Count;
                _triangles.Add(triangle);
                for (var y = Cell(minimum.Y, _size.Y); y <= maxY; y++)
                    for (var x = minX; x <= maxX; x++)
                        (_cells[y * _cellsPerAxis + x] ??= []).Add(triangleIndex);
            }

            internal bool IsVisible(Vector3 hit)
            {
                var cell = _cells[Cell(hit.Y, _size.Y) * _cellsPerAxis + Cell(hit.X, _size.X)];
                if (cell == null)
                    return true;
                foreach (var index in cell)
                    if (_triangles[index].TryDepth(XY(hit), out var depth) && depth < hit.Z - 2e-7f)
                        return false;
                return true;
            }
        }

        private static bool IsVisible(ISceneNode mesh)
        {
            for (ISceneNode? node = mesh; node != null; node = node.Parent)
                if (!node.IsVisible)
                    return false;
            return true;
        }
    }
}
