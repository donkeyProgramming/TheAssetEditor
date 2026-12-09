using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;

namespace GameWorld.Core.Components.Selection
{
    public readonly record struct MeshEdge
    {
        public MeshEdge(int firstVertexIndex, int secondVertexIndex)
        {
            MinVertexIndex = Math.Min(firstVertexIndex, secondVertexIndex);
            MaxVertexIndex = Math.Max(firstVertexIndex, secondVertexIndex);
        }

        public int MinVertexIndex { get; }
        public int MaxVertexIndex { get; }
    }

    public sealed class EdgeSelectionState : ISelectionState
    {
        public EdgeSelectionState(Rmv2MeshNode renderObject, IEnumerable<MeshEdge>? edges = null, MeshEdge? activeEdge = null)
        {
            ArgumentNullException.ThrowIfNull(renderObject);
            RenderObject = renderObject;
            _geometry = renderObject.Geometry;
            var requested = edges?.ToHashSet() ?? [];
            MeshEdge[] selected = requested.Count == 0
                ? []
                : GetTopology(renderObject.Geometry).Where(requested.Contains).Distinct().OrderBy(edge => edge.MinVertexIndex)
                    .ThenBy(edge => edge.MaxVertexIndex).ToArray();
            SelectedEdges = Array.AsReadOnly(selected);
            ActiveEdge = activeEdge is { } active && selected.Contains(active)
                ? activeEdge
                : selected.Length == 0 ? null : selected[^1];
        }

        private readonly MeshObject _geometry;

        public GeometrySelectionMode Mode => GeometrySelectionMode.Edge;
        public Rmv2MeshNode RenderObject { get; }
        public IReadOnlyList<MeshEdge> SelectedEdges { get; private set; }
        public MeshEdge? ActiveEdge { get; private set; }
        public event SelectionStateChanged? SelectionChanged;

        public void Clear()
        {
            if (SelectedEdges.Count == 0)
                return;
            SelectedEdges = Array.Empty<MeshEdge>();
            ActiveEdge = null;
            SelectionChanged?.Invoke(this, true);
        }

        public ISelectionState Clone() => ReferenceEquals(_geometry, RenderObject.Geometry)
            ? new EdgeSelectionState(RenderObject, SelectedEdges, ActiveEdge)
            : new EdgeSelectionState(RenderObject);
        public int SelectionCount() => SelectedEdges.Count;
        public ISelectable GetSingleSelectedObject() => RenderObject;
        public List<ISelectable> SelectedObjects() => [RenderObject];

        internal VertexSelectionState ToVertexSelection(float falloff)
        {
            var current = (EdgeSelectionState)Clone();
            var vertices = current.SelectedEdges.SelectMany(edge => new[] { edge.MinVertexIndex, edge.MaxVertexIndex })
                .Distinct().Order();
            var result = new VertexSelectionState(RenderObject, falloff);
            result.ModifySelection(vertices, onlyRemove: false);
            return result;
        }

        internal static IEnumerable<MeshEdge> GetTopology(MeshObject geometry)
        {
            for (var i = 0; i + 2 < geometry.IndexArray.Length; i += 3)
            {
                int first = geometry.IndexArray[i], second = geometry.IndexArray[i + 1], third = geometry.IndexArray[i + 2];
                if (first >= geometry.VertexArray.Length || second >= geometry.VertexArray.Length || third >= geometry.VertexArray.Length)
                    continue;
                if (first != second) yield return new MeshEdge(first, second);
                if (second != third) yield return new MeshEdge(second, third);
                if (third != first) yield return new MeshEdge(third, first);
            }
        }
    }
}
