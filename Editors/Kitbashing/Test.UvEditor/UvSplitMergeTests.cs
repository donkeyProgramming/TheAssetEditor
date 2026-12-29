using Editors.KitbasherEditor.UvEditor.Operations;
using Editors.KitbasherEditor.UvEditor.Topology;
using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework;
using Shared.GameFormats.RigidModel;

namespace Test.UvEditor
{
    [TestFixture]
    public class UvSplitMergeTests
    {
        private static UvTopology Build((VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices) mesh, UvTopologyHints? hints = null) =>
            UvTopology.Build(UvMeshSnapshot.Create(mesh.Vertices, mesh.Indices), hints);

        /// <summary>The quad has two triangles (0,1,2) and (0,2,3) that share the vertices 0 and 2 and have continuous UV.</summary>
        private static (VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices) Quad()
        {
            var (vertices, indices) = TestMeshes.Quad();
            vertices[0].TextureCoordinate1 = new Vector2(7, 8);
            vertices[0].Normal = Vector3.UnitZ;
            return (vertices, indices);
        }

        [Test]
        public void CornersOfSelectedFaces_ReturnsOnlyFacesWithThreeSelectedPoints()
        {
            var topology = Build(Quad());
            var channel = topology.Channel(UvChannel.Uv0);

            Assert.That(UvOperations.CornersOfSelectedFaces(topology, UvChannel.Uv0, [0, 1, 2]), Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(UvOperations.CornersOfSelectedFaces(topology, UvChannel.Uv0, [0, 1]), Is.Empty);
            Assert.That(UvOperations.CornersOfSelectedFaces(topology, UvChannel.Uv0, Enumerable.Range(0, channel.PointCount)), Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5 }));
            Assert.That(UvOperations.CornersOfSelectedFaces(topology, UvChannel.Uv0, [-1, 99]), Is.Empty);
        }

        [Test]
        public void Split_AppendsFullCopiesAndRedirectsOnlyTheSelectedCorners()
        {
            var mesh = Quad();
            var topology = Build(mesh);
            var verticesBefore = mesh.Vertices.ToArray();
            var indicesBefore = mesh.Indices.ToArray();

            var result = UvOperations.Split(topology, UvChannel.Uv0, [0, 1, 2]);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(result.Vertices!.Length, Is.EqualTo(6));
            Assert.That(result.Vertices.Take(4), Is.EqualTo(verticesBefore), "the old vertices stay as they are");
            Assert.That(result.Vertices[4], Is.EqualTo(verticesBefore[0]), "a copy has every attribute, the other UV channel too");
            Assert.That(result.Vertices[5], Is.EqualTo(verticesBefore[2]));
            Assert.That(result.Indices, Is.EqualTo(new ushort[] { 4, 1, 5, 0, 2, 3 }), "only the corners of the first face move to the copies");
            Assert.That(result.AffectedVertices, Is.EqualTo(new[] { 4, 5 }));
            Assert.That(mesh.Vertices, Is.EqualTo(verticesBefore));
            Assert.That(mesh.Indices, Is.EqualTo(indicesBefore));
            Assert.That(topology.Mesh.Vertices, Is.EqualTo(verticesBefore), "the snapshot is not changed");
        }

        [Test]
        public void Split_StaysSplitOnlyWhenTheHintsAreKept()
        {
            var topology = Build(Quad());
            var result = UvOperations.Split(topology, UvChannel.Uv0, [0, 1, 2]);

            var withoutHints = Build((result.Vertices!, result.Indices!));
            var withHints = Build((result.Vertices!, result.Indices!), result.Hints);

            Assert.That(withoutHints.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(4), "same position and UV, so the points merge again without hints");
            Assert.That(withHints.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(6));
            Assert.That(withHints.Channel(UvChannel.Uv0).PointOfPhysical(4), Is.Not.EqualTo(withHints.Channel(UvChannel.Uv0).PointOfPhysical(0)));
        }

        [Test]
        public void Split_ThatDetachesEveryCornerOfAPoint_IsRefusedAsNothingToSplit()
        {
            var topology = Build(Quad());

            Assert.That(UvOperations.Split(topology, UvChannel.Uv0, [0, 1, 2, 3, 4, 5]).Error, Is.EqualTo(UvOperationError.NothingToSplit));
        }

        [Test]
        public void Split_WithoutValidCorners_IsRefused()
        {
            var topology = Build(Quad());

            Assert.That(UvOperations.Split(topology, UvChannel.Uv0, []).Error, Is.EqualTo(UvOperationError.NothingSelected));
            Assert.That(UvOperations.Split(topology, UvChannel.Uv0, [-1, 6, 100]).Error, Is.EqualTo(UvOperationError.NothingSelected));
        }

        [Test]
        public void Split_OfAVertexThatIsAlreadySeparateFromItsNeighbour_HasNothingToCopy()
        {
            // Vertices 0 and 5 share position and UV (a point) but are separate physical vertices, one per triangle
            var vertices = new[]
            {
                TestMeshes.Vertex(0, 0, 0, 0, 0), TestMeshes.Vertex(1, 0, 0, 1, 0), TestMeshes.Vertex(0, 1, 0, 0, 1),
                TestMeshes.Vertex(0, 0, 0, 0, 0), TestMeshes.Vertex(-1, 0, 0, -1, 0), TestMeshes.Vertex(0, -1, 0, 0, -1),
            };
            var topology = Build((vertices, [0, 1, 2, 3, 4, 5]));

            Assert.That(UvOperations.Split(topology, UvChannel.Uv0, [0, 1, 2]).Error, Is.EqualTo(UvOperationError.NothingToSplit));
        }

        [TestCase(65535, true)]
        [TestCase(65536, false)]
        public void Split_IsRefusedWhenTheVertexLimitWouldBePassed(int vertexCount, bool accepted)
        {
            // Vertex 0 is used by two triangles, so detaching the first one needs one copy
            var vertices = new VertexPositionNormalTextureCustom[vertexCount];
            for (var i = 0; i < vertexCount; i++)
                vertices[i] = TestMeshes.Vertex(i, 0, 0, i / (float)vertexCount, 0);
            var topology = Build((vertices, [0, 1, 2, 0, 3, 4]));
            var corners = new[] { 0, 1, 2 };

            // Vertices 1 and 2 are only used once, vertex 0 twice: exactly one copy
            var result = UvOperations.Split(topology, UvChannel.Uv0, corners);

            if (accepted)
            {
                Assert.That(result.Succeeded, Is.True);
                Assert.That(result.Vertices!.Length, Is.EqualTo(RmvMesh.MaxVertexCount));
            }
            else
            {
                Assert.That(result.Error, Is.EqualTo(UvOperationError.VertexLimitExceeded));
                Assert.That(result.Vertices, Is.Null);
            }
        }

        [Test]
        public void Stack_MovesThePointsToTheirAverage_InTheChosenChannelOnly()
        {
            var mesh = Quad();
            var topology = Build(mesh);
            var channel = topology.Channel(UvChannel.Uv0);

            var result = UvOperations.Stack(topology, UvChannel.Uv0, [channel.PointOfPhysical(0), channel.PointOfPhysical(2)]);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(result.Vertices![0].TextureCoordinate, Is.EqualTo(new Vector2(0.5f, 0.5f)));
            Assert.That(result.Vertices[2].TextureCoordinate, Is.EqualTo(new Vector2(0.5f, 0.5f)));
            Assert.That(result.Vertices[1].TextureCoordinate, Is.EqualTo(mesh.Vertices[1].TextureCoordinate));
            for (var i = 0; i < mesh.Vertices.Length; i++)
            {
                Assert.That(result.Vertices[i].TextureCoordinate1, Is.EqualTo(mesh.Vertices[i].TextureCoordinate1));
                Assert.That(result.Vertices[i].Position, Is.EqualTo(mesh.Vertices[i].Position));
            }

            Assert.That(result.Indices, Is.EqualTo(mesh.Indices));
            Assert.That(result.AffectedVertices, Is.EqualTo(new[] { 0, 2 }));
        }

        [Test]
        public void Stack_KeepsTheSeamPointsOfOneVertexApartAfterTheTopologyIsRebuilt()
        {
            var topology = Build(TestMeshes.Cube(separateIslands: true));
            var channel = topology.Channel(UvChannel.Uv0);
            var logical = topology.LogicalOfPhysical(0);
            var points = channel.PointsOfLogical(logical);
            Assert.That(points.Count, Is.EqualTo(3));

            var result = UvOperations.Stack(topology, UvChannel.Uv0, [points[0], points[1]]);

            var stacked = Build((result.Vertices!, result.Indices!), result.Hints).Channel(UvChannel.Uv0);
            Assert.That(stacked.PointsOfLogical(logical).Count, Is.EqualTo(3));
            Assert.That(stacked.PositionOfPoint(stacked.PointsOfLogical(logical)[0]), Is.EqualTo(stacked.PositionOfPoint(stacked.PointsOfLogical(logical)[1])));
        }

        [Test]
        public void Weld_JoinsTheSeamPointsOfOneVertexAfterTheTopologyIsRebuilt()
        {
            var topology = Build(TestMeshes.Cube(separateIslands: true));
            var channel = topology.Channel(UvChannel.Uv0);
            var logical = topology.LogicalOfPhysical(0);
            var points = channel.PointsOfLogical(logical);
            Assert.That(points.Count, Is.EqualTo(3));

            var result = UvOperations.Weld(topology, UvChannel.Uv0, [points[0], points[1]]);

            var rebuilt = Build((result.Vertices!, result.Indices!), result.Hints);
            Assert.That(rebuilt.Channel(UvChannel.Uv0).PointsOfLogical(rebuilt.LogicalOfPhysical(0)).Count, Is.EqualTo(2));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void StackAndWeld_WithoutTwoDistinctPoints_AreRefused(bool weld)
        {
            var topology = Build(Quad());
            Func<IEnumerable<int>, UvOperationResult> run = points => weld
                ? UvOperations.Weld(topology, UvChannel.Uv0, points)
                : UvOperations.Stack(topology, UvChannel.Uv0, points);

            Assert.That(run([]).Error, Is.EqualTo(UvOperationError.NothingSelected));
            Assert.That(run([1]).Error, Is.EqualTo(UvOperationError.NotEnoughPoints));
            Assert.That(run([1, 1]).Error, Is.EqualTo(UvOperationError.NotEnoughPoints));
        }
    }
}
