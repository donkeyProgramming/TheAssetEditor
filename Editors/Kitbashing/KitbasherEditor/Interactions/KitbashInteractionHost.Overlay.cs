using System.Runtime.CompilerServices;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Services;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Editors.KitbasherEditor.Interactions
{
    public sealed partial class KitbashInteractionHost
    {
        private readonly ConditionalWeakTable<MeshObject, EdgeTopology> _edgeTopologies = new();
        internal int EdgeTopologyBuildCount { get; private set; }

        private VertexPositionColor[]? GetDepthTestedLines() =>
            _overlay is { WorldLines.Count: > 0 } overlay && Metrics.IsValid ? overlay.WorldLines.ToArray() : null;

        private void AppendSelectionHighlight(KitbashOverlayBuilder overlay)
        {
            var state = _selection.GetState();
            if ((state is not EdgeSelectionState && (state.SelectionCount() == 0 || overlay.ThroughSelectionColor == null)) ||
                state.GetSingleSelectedObject() is not Rmv2MeshNode { Geometry: not null } mesh ||
                !IsAttached(mesh) || !IsVisible(mesh))
                return;

            var color = overlay.ThroughSelectionColor ?? Color.Orange;
            var pose = new ViewportSelectionBounds.MeshPose(mesh, SceneManager.GetRenderWorldMatrix(mesh));
            var vertices = mesh.Geometry.VertexArray.Length;
            if (state is EdgeSelectionState edge)
            {
                AppendEdges(overlay, edge, pose, color);
            }
            else if (state is VertexSelectionState vertex)
            {
                foreach (var index in vertex.SelectedVertices)
                    if ((uint)index < (uint)vertices && pose.GetProjectedWorldVertex(index) is { } point && KitbashOverlayBuilder.Finite(point))
                        overlay.ForegroundPoints.Add((point, color));
            }
            else if (state is FaceSelectionState face)
            {
                foreach (var offset in face.SelectedFaces)
                {
                    if (!KitbashTransformSession.IsFace(face.RenderObject.Geometry, offset))
                        continue;
                    var a = pose.GetProjectedWorldVertex(mesh.Geometry.IndexArray[offset]);
                    var b = pose.GetProjectedWorldVertex(mesh.Geometry.IndexArray[offset + 1]);
                    var c = pose.GetProjectedWorldVertex(mesh.Geometry.IndexArray[offset + 2]);
                    if (KitbashOverlayBuilder.Finite(a) && KitbashOverlayBuilder.Finite(b) && KitbashOverlayBuilder.Finite(c))
                        overlay.ForegroundTriangles.AddRange([new VertexPositionColor(a, color), new VertexPositionColor(b, color),
                            new VertexPositionColor(c, color)]);
                }
            }
        }

        private void AppendEdges(KitbashOverlayBuilder overlay, EdgeSelectionState selection,
            in ViewportSelectionBounds.MeshPose pose, Color selectionColor)
        {
            var geometry = selection.RenderObject.Geometry;
            var topology = GetEdgeTopology(geometry);
            if (topology.Edges.Count == 0)
                return;

            var world = new Vector3[geometry.VertexCount()];
            for (var i = 0; i < world.Length; i++)
                world[i] = pose.GetProjectedWorldVertex(i);

            var throughGeometry = overlay.ThroughSelectionColor.HasValue;
            var baseColor = throughGeometry ? new Color(105, 110, 120, 120) : new Color(82, 87, 94);
            foreach (var edge in topology.Edges)
                overlay.AddWorldLine(world[edge.MinVertexIndex], world[edge.MaxVertexIndex], baseColor, throughGeometry);

            foreach (var edge in selection.SelectedEdges)
            {
                if (topology.EdgeSet.Contains(edge))
                {
                    var color = edge == selection.ActiveEdge ? Color.Lerp(selectionColor, Color.Gold, 0.5f) : selectionColor;
                    overlay.AddWorldLine(world[edge.MinVertexIndex], world[edge.MaxVertexIndex], color, throughGeometry);
                }
            }
        }

        private EdgeTopology GetEdgeTopology(MeshObject geometry)
        {
            var signature = KitbashTopologySignature.Capture(geometry.VertexCount(), geometry.IndexArray);
            if (_edgeTopologies.TryGetValue(geometry, out var cached) && cached.Signature == signature)
                return cached;

            var edgeSet = new HashSet<MeshEdge>();
            var edges = new List<MeshEdge>();
            foreach (var edge in EdgeSelectionState.GetTopology(geometry))
            {
                if (edgeSet.Add(edge))
                    edges.Add(edge);
            }

            var topology = new EdgeTopology(signature, Array.AsReadOnly((ushort[])geometry.IndexArray.Clone()),
                edges.AsReadOnly(), edgeSet);
            _edgeTopologies.Remove(geometry);
            _edgeTopologies.Add(geometry, topology);
            EdgeTopologyBuildCount++;
            return topology;
        }

        private sealed record EdgeTopology(KitbashTopologySignature Signature, IReadOnlyList<ushort> Indices,
            IReadOnlyList<MeshEdge> Edges, HashSet<MeshEdge> EdgeSet);
    }
}
