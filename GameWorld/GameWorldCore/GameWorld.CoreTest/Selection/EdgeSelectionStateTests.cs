using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Test.TestUtility;
using Shared.GameFormats.RigidModel.MaterialHeaders;

namespace GameWorld.Core.Test.Selection
{
    public class EdgeSelectionStateTests
    {
        [Test]
        public void EdgesAreCanonicalTopologyCheckedAndConvertToUniqueVertices()
        {
            var mesh = new Rmv2MeshNode(MeshTestHelper.CreateQuadMesh(), new WeightedMaterial(), null, null);
            var active = new MeshEdge(2, 1);
            var edge = new EdgeSelectionState(mesh, [new(0, 1), new(1, 0), active, new(1, 3), new(100, 0)], active);
            var clone = (EdgeSelectionState)edge.Clone();
            var vertices = clone.ToVertexSelection(0);
            edge.Clear();

            Assert.Multiple(() =>
            {
                Assert.That(edge.SelectedEdges, Is.Empty);
                Assert.That(edge.ActiveEdge, Is.Null);
                Assert.That(clone.SelectedEdges, Is.EqualTo(new[] { new MeshEdge(0, 1), new MeshEdge(1, 2) }));
                Assert.That(clone.ActiveEdge, Is.EqualTo(new MeshEdge(1, 2)));
                Assert.That(vertices.RenderObject, Is.SameAs(mesh));
                Assert.That(vertices.SelectedVertices, Is.EqualTo(new[] { 0, 1, 2 }));
            });
        }
    }
}
