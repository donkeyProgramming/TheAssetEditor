using Editors.KitbasherEditor.UvEditor.Topology;
using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework;

namespace Test.UvEditor
{
    [TestFixture]
    public class UvTopologyTests
    {
        private static UvTopology Build((VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices) mesh) =>
            UvTopology.Build(UvMeshSnapshot.Create(mesh.Vertices, mesh.Indices));

        [Test]
        public void Empty_HasNoVerticesOrPoints()
        {
            var topology = Build(([], []));

            Assert.That(topology.PhysicalCount, Is.EqualTo(0));
            Assert.That(topology.LogicalCount, Is.EqualTo(0));
            Assert.That(topology.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(0));
            Assert.That(topology.Channel(UvChannel.Uv0).SeamCount, Is.EqualTo(0));
        }

        [Test]
        public void Quad_EveryVertexIsLogicalAndPointAndThereAreNoSeams()
        {
            var topology = Build(TestMeshes.Quad());

            Assert.That(topology.PhysicalCount, Is.EqualTo(4));
            Assert.That(topology.LogicalCount, Is.EqualTo(4));
            Assert.That(topology.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(4));
            Assert.That(topology.Channel(UvChannel.Uv0).SeamCount, Is.EqualTo(0));
        }

        [Test]
        public void Cube_Has24PhysicalAnd8LogicalVertices()
        {
            var topology = Build(TestMeshes.Cube(separateIslands: false));

            Assert.That(topology.PhysicalCount, Is.EqualTo(24));
            Assert.That(topology.LogicalCount, Is.EqualTo(8));
        }

        [Test]
        public void Cube_WithSeparateIslands_HasThreePointsPerCornerAndEightSeams()
        {
            var topology = Build(TestMeshes.Cube(separateIslands: true));
            var uv0 = topology.Channel(UvChannel.Uv0);

            Assert.That(uv0.PointCount, Is.EqualTo(24));
            Assert.That(uv0.SeamCount, Is.EqualTo(8));
            for (var logical = 0; logical < topology.LogicalCount; logical++)
                Assert.That(uv0.PointsOfLogical(logical), Has.Count.EqualTo(3));
        }

        [Test]
        public void Cube_WithSharedUvSquare_MergesPointsOfACornerOnlyWhenUvMatches()
        {
            // Every face uses the same 0..1 square, but a corner is at different square positions on different faces.
            var topology = Build(TestMeshes.Cube(separateIslands: false));
            var uv0 = topology.Channel(UvChannel.Uv0);

            for (var logical = 0; logical < topology.LogicalCount; logical++)
            {
                var distinctUvs = topology.PhysicalOfLogical(logical)
                    .Select(physical => topology.Mesh.GetUv(physical, UvChannel.Uv0))
                    .Distinct()
                    .Count();
                Assert.That(uv0.PointsOfLogical(logical), Has.Count.EqualTo(distinctUvs));
            }
        }

        [Test]
        public void ShellsThatOverlapExactly_CanNotBeToldFromASeamAndAreOneLogicalVertex()
        {
            // Documented limit: same positions, same normals and the same edges. Nothing in the data says these are two shells.
            var vertices = new[]
            {
                TestMeshes.Vertex(0, 0, 0), TestMeshes.Vertex(1, 0, 0), TestMeshes.Vertex(0, 1, 0),
                TestMeshes.Vertex(0, 0, 0), TestMeshes.Vertex(1, 0, 0), TestMeshes.Vertex(0, 1, 0),
            };

            var topology = Build((vertices, [0, 1, 2, 3, 4, 5]));

            Assert.That(topology.LogicalCount, Is.EqualTo(3));
            Assert.That(topology.PhysicalOfLogical(topology.LogicalOfPhysical(0)), Is.EqualTo(new[] { 0, 3 }));
        }

        [Test]
        public void PositionsThatDifferByOneBit_AreDifferentLogicalVertices()
        {
            var nextFloat = BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(1f) + 1);
            var vertices = new[] { TestMeshes.Vertex(1f, 0, 0), TestMeshes.Vertex(nextFloat, 0, 0) };

            var topology = Build((vertices, []));

            Assert.That(topology.LogicalCount, Is.EqualTo(2));
        }

        [Test]
        public void NegativeAndPositiveZero_AreDifferentLogicalVertices()
        {
            var vertices = new[] { TestMeshes.Vertex(0f, 0, 0), TestMeshes.Vertex(-0f, 0, 0) };

            var topology = Build((vertices, []));

            Assert.That(topology.LogicalCount, Is.EqualTo(2));
        }

        [Test]
        public void PositionW_IsNotPartOfTheLogicalIdentity()
        {
            var a = TestMeshes.Vertex(1, 2, 3);
            var b = TestMeshes.Vertex(1, 2, 3);
            b.Position.W = 0;

            // Two triangles along the same edge (vertices 2 and 3)
            var topology = Build(([a, b, TestMeshes.Vertex(0, 0, 0), TestMeshes.Vertex(5, 5, 5)], [0, 2, 3, 1, 2, 3]));

            Assert.That(topology.LogicalCount, Is.EqualTo(3));
            Assert.That(topology.LogicalOfPhysical(0), Is.EqualTo(topology.LogicalOfPhysical(1)));
        }

        [Test]
        public void Uv0AndUv1_CanHaveDifferentTopology()
        {
            // Same position and UV0, different UV1: one UV0 point, two UV1 points. Two triangles along the same edge (vertices 2 and 3) make them one logical vertex.
            var vertices = new[]
            {
                TestMeshes.Vertex(0, 0, 0, u0: 0.5f, v0: 0.5f, u1: 0.1f, v1: 0.1f),
                TestMeshes.Vertex(0, 0, 0, u0: 0.5f, v0: 0.5f, u1: 0.9f, v1: 0.9f),
                TestMeshes.Vertex(1, 0, 0),
                TestMeshes.Vertex(0, 1, 0),
            };

            var topology = Build((vertices, [0, 2, 3, 1, 2, 3]));
            var logical = topology.LogicalOfPhysical(0);

            Assert.That(topology.LogicalOfPhysical(1), Is.EqualTo(logical));
            Assert.That(topology.Channel(UvChannel.Uv0).PointsOfLogical(logical), Has.Count.EqualTo(1));
            Assert.That(topology.Channel(UvChannel.Uv0).SeamCount, Is.EqualTo(0));
            Assert.That(topology.Channel(UvChannel.Uv1).PointsOfLogical(logical), Has.Count.EqualTo(2));
            Assert.That(topology.Channel(UvChannel.Uv1).SeamCount, Is.EqualTo(1));
        }

        [Test]
        public void SameUvAtDifferentPositions_AreDifferentPoints()
        {
            var vertices = new[] { TestMeshes.Vertex(0, 0, 0, 0.5f, 0.5f), TestMeshes.Vertex(1, 0, 0, 0.5f, 0.5f) };

            var topology = Build((vertices, []));

            Assert.That(topology.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(2));
        }

        [Test]
        public void DegenerateTriangle_IsCountedPerCorner()
        {
            var (vertices, _) = TestMeshes.Quad();

            var topology = Build((vertices, [0, 0, 1]));

            Assert.That(topology.CornersOfPhysical(0), Is.EqualTo(new[] { 0, 1 }));
            Assert.That(topology.CornersOfPhysical(1), Is.EqualTo(new[] { 2 }));
            Assert.That(topology.CornersOfPhysical(2), Is.Empty);
        }

        [Test]
        public void UnreferencedVertices_StillBelongToLogicalVerticesAndPoints()
        {
            var (vertices, _) = TestMeshes.Quad();

            var topology = Build((vertices, []));

            Assert.That(topology.LogicalCount, Is.EqualTo(4));
            Assert.That(topology.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(4));
            Assert.That(topology.Channel(UvChannel.Uv0).CornersOfPoint(0), Is.Empty);
        }

        [Test]
        public void CornerMap_Quad_MatchesTheIndexBuffer()
        {
            var topology = Build(TestMeshes.Quad());

            // indices: 0 1 2 0 2 3
            Assert.That(topology.CornersOfPhysical(0), Is.EqualTo(new[] { 0, 3 }));
            Assert.That(topology.CornersOfPhysical(1), Is.EqualTo(new[] { 1 }));
            Assert.That(topology.CornersOfPhysical(2), Is.EqualTo(new[] { 2, 4 }));
            Assert.That(topology.CornersOfPhysical(3), Is.EqualTo(new[] { 5 }));
        }

        [Test]
        public void CornersOfPoint_AreTheCornersOfItsPhysicalVertices()
        {
            var topology = Build(TestMeshes.Cube(separateIslands: true));
            var uv0 = topology.Channel(UvChannel.Uv0);

            for (var point = 0; point < uv0.PointCount; point++)
            {
                var expected = uv0.PhysicalOfPoint(point).SelectMany(topology.CornersOfPhysical).Order().ToArray();
                Assert.That(uv0.CornersOfPoint(point), Is.EqualTo(expected));
            }
        }

        [Test]
        public void PointPosition_IsTheUvOfItsPhysicalVertices()
        {
            var topology = Build(TestMeshes.Quad());
            var uv0 = topology.Channel(UvChannel.Uv0);

            Assert.That(uv0.PositionOfPoint(uv0.PointOfPhysical(2)), Is.EqualTo(new Vector2(1, 1)));
        }

        [Test]
        public void Ids_AreDeterministicAndFollowFirstOccurrence()
        {
            var first = Build(TestMeshes.Cube(separateIslands: true));
            var second = Build(TestMeshes.Cube(separateIslands: true));

            for (var physical = 0; physical < first.PhysicalCount; physical++)
            {
                Assert.That(second.LogicalOfPhysical(physical), Is.EqualTo(first.LogicalOfPhysical(physical)));
                Assert.That(second.Channel(UvChannel.Uv0).PointOfPhysical(physical), Is.EqualTo(first.Channel(UvChannel.Uv0).PointOfPhysical(physical)));
            }

            Assert.That(first.LogicalOfPhysical(0), Is.EqualTo(0));
            Assert.That(first.LogicalOfPhysical(1), Is.EqualTo(1));
        }

        [Test]
        public void EveryPhysicalVertex_IsInExactlyOneLogicalVertexAndOnePoint()
        {
            var topology = Build(TestMeshes.Cube(separateIslands: true));
            var uv0 = topology.Channel(UvChannel.Uv0);

            var physicalFromLogical = Enumerable.Range(0, topology.LogicalCount).SelectMany(topology.PhysicalOfLogical).Order().ToArray();
            var physicalFromPoints = Enumerable.Range(0, uv0.PointCount).SelectMany(uv0.PhysicalOfPoint).Order().ToArray();

            Assert.That(physicalFromLogical, Is.EqualTo(Enumerable.Range(0, 24)));
            Assert.That(physicalFromPoints, Is.EqualTo(Enumerable.Range(0, 24)));
        }

        [TestCase(65535)]
        [TestCase(65536)]
        public void LargeMesh_BuildsAtTheLimit(int vertexCount)
        {
            var topology = Build(TestMeshes.Large(vertexCount));

            Assert.That(topology.PhysicalCount, Is.EqualTo(vertexCount));
            Assert.That(topology.LogicalCount, Is.EqualTo(vertexCount));
            Assert.That(topology.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(vertexCount));
        }
    }
}
