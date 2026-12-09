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
                    !TryGetMeshPose(mesh, out var pose))
                    continue;

                var clips = new Vector4[pose.WorldVertices.Count];
                var vertices = new Vector3?[pose.WorldVertices.Count];
                for (var i = 0; i < vertices.Length; i++)
                {
                    clips[i] = Vector4.Transform(new Vector4(pose.WorldVertices[i], 1), matrix);
                    if (KitbashProjection.TryProject(clips[i], metrics.LogicalSize, out var screen))
                        vertices[i] = screen;
                }
                projected.Add(new ProjectedMesh(mesh, pose, clips, vertices, metrics.LogicalSize));
            }

            var depth = new SelectionDepthGrid(metrics.LogicalSize);
            if (!query.XRay)
            {
                foreach (var mesh in projected)
                    foreach (var (_, triangle) in mesh.Triangles())
                        if (triangle.IsFrontFacing)
                            depth.Add(triangle);
            }

            var through = query.XRay;
            var point = query.Start;
            var single = query.Shape == KitbashSelectionShape.Point;
            bool Visible(Vector3 hit) => depth.WithinViewport(XY(hit)) && (through || depth.IsVisible(hit));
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
            var frontFaces = candidate.Triangles().Where(item => through || item.Triangle.IsFrontFacing).ToArray();
            if (mode == GeometrySelectionMode.Face)
            {
                var hits = frontFaces.SelectMany(item => region.TriangleHits(item.Triangle).Where(Visible)
                    .Select(hit => (item.Offset, Hit: hit)));
                var picked = single ? hits.OrderBy(item => item.Hit.Z).Take(1) : hits;
                draft = new KitbashSelectionDraft(mode, meshList, picked.Select(item => item.Offset).Distinct().ToArray());
                return true;
            }

            if (mode == GeometrySelectionMode.Vertex)
            {
                var indices = through ? Enumerable.Range(0, candidate.Vertices.Length) : frontFaces
                    .SelectMany(item => candidate.Pose.Indices.Skip(item.Offset).Take(3).Select(index => (int)index)).Distinct();
                var hits = indices.Where(index => candidate.Vertices[index] is { } hit && region.Contains(XY(hit)) && Visible(hit));
                if (single)
                    hits = hits.OrderBy(index => Score(candidate.Vertices[index]!.Value)).ThenBy(index => candidate.Vertices[index]!.Value.Z).Take(1);
                draft = new KitbashSelectionDraft(mode, meshList, hits.ToArray());
                return true;
            }

            var topology = through ? candidate.Pose.Edges : frontFaces.SelectMany(item => candidate.EdgesAt(item.Offset)).Distinct();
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

        private sealed record ProjectedMesh(Rmv2MeshNode Mesh, KitbashMeshPose Pose, Vector4[] Clips,
            Vector3?[] Vertices, Vector2 LogicalSize)
        {
            internal IEnumerable<(int Offset, ScreenTriangle Triangle)> Triangles()
            {
                for (var i = 0; i + 2 < Pose.Indices.Count; i += 3)
                {
                    var a = Pose.Indices[i];
                    var b = Pose.Indices[i + 1];
                    var c = Pose.Indices[i + 2];
                    if (a >= Clips.Length || b >= Clips.Length || c >= Clips.Length)
                        continue;
                    foreach (var triangle in KitbashProjection.ProjectTriangle(Clips[a], Clips[b], Clips[c], LogicalSize))
                        yield return (i, triangle);
                }
            }

            internal IEnumerable<MeshEdge> EdgesAt(int offset)
            {
                var a = Pose.Indices[offset];
                var b = Pose.Indices[offset + 1];
                var c = Pose.Indices[offset + 2];
                yield return new MeshEdge(a, b);
                yield return new MeshEdge(b, c);
                yield return new MeshEdge(c, a);
            }
        }

        private sealed class SelectionDepthGrid(Vector2 size)
        {
            private const int CellsPerAxis = 32;
            private readonly List<ScreenTriangle>?[] _cells = new List<ScreenTriangle>[CellsPerAxis * CellsPerAxis];

            internal bool WithinViewport(Vector2 point) =>
                point.X >= 0 && point.Y >= 0 && point.X <= size.X && point.Y <= size.Y;

            private static int Cell(float position, float extent) =>
                (int)(Math.Clamp(position / extent, 0, 1) * (CellsPerAxis - 1));

            internal void Add(ScreenTriangle triangle)
            {
                var minimum = XY(Vector3.Min(triangle.A, Vector3.Min(triangle.B, triangle.C)));
                var maximum = XY(Vector3.Max(triangle.A, Vector3.Max(triangle.B, triangle.C)));
                if (maximum.X < 0 || maximum.Y < 0 || minimum.X > size.X || minimum.Y > size.Y)
                    return;

                for (var y = Cell(minimum.Y, size.Y); y <= Cell(maximum.Y, size.Y); y++)
                    for (var x = Cell(minimum.X, size.X); x <= Cell(maximum.X, size.X); x++)
                        (_cells[y * CellsPerAxis + x] ??= []).Add(triangle);
            }

            internal bool IsVisible(Vector3 hit)
            {
                var cell = _cells[Cell(hit.Y, size.Y) * CellsPerAxis + Cell(hit.X, size.X)];
                return cell == null || !cell.Any(triangle => triangle.TryDepth(XY(hit), out var depth) && depth < hit.Z - 2e-7f);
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
