using Editors.KitbasherEditor.UvEditor.Operations;
using Editors.KitbasherEditor.UvEditor.Topology;
using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework;

namespace Test.UvEditor
{
    [TestFixture]
    public class UvMoveOperationTests
    {
        private static UvTopology Build((VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices) mesh) =>
            UvTopology.Build(UvMeshSnapshot.Create(mesh.Vertices, mesh.Indices));

        private static Vector2 Uv0(VertexPositionNormalTextureCustom vertex) => vertex.TextureCoordinate;
        private static Vector2 Uv1(VertexPositionNormalTextureCustom vertex) => vertex.TextureCoordinate1;

        private static UvOperationResult Move(UvTopology topology, UvChannel channel, IEnumerable<int> points, Vector2 delta) =>
            UvOperations.Transform(topology, channel, points, UvAffine.Translation(delta));

        [Test]
        public void Move_Uv0_ChangesOnlyUv0OfTheSelectedPoints()
        {
            var topology = Build(TestMeshes.Quad());
            var uv0 = topology.Channel(UvChannel.Uv0);
            var points = new[] { uv0.PointOfPhysical(0), uv0.PointOfPhysical(2) };

            var result = Move(topology, UvChannel.Uv0, points, new Vector2(0.25f, -0.5f));

            Assert.That(result.Succeeded, Is.True);
            var before = topology.Mesh.Vertices;
            var after = result.Vertices!;
            Assert.That(Uv0(after[0]), Is.EqualTo(Uv0(before[0]) + new Vector2(0.25f, -0.5f)));
            Assert.That(Uv0(after[2]), Is.EqualTo(Uv0(before[2]) + new Vector2(0.25f, -0.5f)));
            Assert.That(Uv0(after[1]), Is.EqualTo(Uv0(before[1])));
            Assert.That(Uv0(after[3]), Is.EqualTo(Uv0(before[3])));
            for (var i = 0; i < after.Length; i++)
            {
                Assert.That(Uv1(after[i]), Is.EqualTo(Uv1(before[i])), $"UV1 of vertex {i}");
                Assert.That(after[i].Position, Is.EqualTo(before[i].Position), $"position of vertex {i}");
            }
        }

        [Test]
        public void Move_Uv1_ChangesOnlyUv1()
        {
            var topology = Build(TestMeshes.Cube(separateIslands: false));
            var uv1 = topology.Channel(UvChannel.Uv1);

            var result = Move(topology, UvChannel.Uv1, [uv1.PointOfPhysical(5)], new Vector2(2, 3));

            var before = topology.Mesh.Vertices;
            var after = result.Vertices!;
            Assert.That(Uv1(after[5]), Is.EqualTo(Uv1(before[5]) + new Vector2(2, 3)));
            for (var i = 0; i < after.Length; i++)
            {
                Assert.That(Uv0(after[i]), Is.EqualTo(Uv0(before[i])), $"UV0 of vertex {i}");
                if (!uv1.PhysicalOfPoint(uv1.PointOfPhysical(5)).Contains(i))
                    Assert.That(Uv1(after[i]), Is.EqualTo(Uv1(before[i])), $"UV1 of vertex {i}");
            }
        }

        [Test]
        public void Move_MovesEveryPhysicalVertexOfAPoint()
        {
            // Vertices 0 and 3 share position and UV, so they are one point
            var vertices = new[]
            {
                TestMeshes.Vertex(0, 0, 0, 0.5f, 0.5f), TestMeshes.Vertex(1, 0, 0, 1, 0), TestMeshes.Vertex(0, 1, 0, 0, 1),
                TestMeshes.Vertex(0, 0, 0, 0.5f, 0.5f), TestMeshes.Vertex(1, 1, 0, 1, 1), TestMeshes.Vertex(0, 1, 0, 0, 1),
            };
            var topology = Build((vertices, [0, 1, 2, 3, 4, 5]));
            var uv0 = topology.Channel(UvChannel.Uv0);
            Assert.That(uv0.PointOfPhysical(0), Is.EqualTo(uv0.PointOfPhysical(3)));

            var result = Move(topology, UvChannel.Uv0, [uv0.PointOfPhysical(0)], new Vector2(0.1f, 0));

            Assert.That(Uv0(result.Vertices![0]), Is.EqualTo(new Vector2(0.6f, 0.5f)));
            Assert.That(Uv0(result.Vertices[3]), Is.EqualTo(new Vector2(0.6f, 0.5f)));
        }

        [Test]
        public void Move_LeavesOtherUvPointsOfTheSameLogicalVertexAlone()
        {
            var topology = Build(TestMeshes.Cube(separateIslands: true));
            var uv0 = topology.Channel(UvChannel.Uv0);
            var logical = topology.LogicalOfPhysical(0);
            var siblings = uv0.PointsOfLogical(logical);
            Assert.That(siblings.Count, Is.GreaterThan(1));

            var result = Move(topology, UvChannel.Uv0, [siblings[0]], new Vector2(0.5f, 0.5f));

            foreach (var physical in uv0.PhysicalOfPoint(siblings[0]))
                Assert.That(Uv0(result.Vertices![physical]), Is.EqualTo(Uv0(topology.Mesh.Vertices[physical]) + new Vector2(0.5f, 0.5f)));
            foreach (var physical in uv0.PhysicalOfPoint(siblings[1]))
                Assert.That(Uv0(result.Vertices![physical]), Is.EqualTo(Uv0(topology.Mesh.Vertices[physical])));
        }

        [Test]
        public void Move_ReturnsNewArraysAndNeverChangesTheSnapshot()
        {
            var topology = Build(TestMeshes.Quad());
            var verticesBefore = topology.Mesh.Vertices.ToArray();
            var indicesBefore = topology.Mesh.Indices.ToArray();

            var result = Move(topology, UvChannel.Uv0, [0, 1], Vector2.One);

            Assert.That(result.Vertices, Is.Not.SameAs(topology.Mesh.Vertices));
            Assert.That(result.Indices, Is.Not.SameAs(topology.Mesh.Indices));
            Assert.That(result.Indices, Is.EqualTo(indicesBefore));
            Assert.That(topology.Mesh.Vertices, Is.EqualTo(verticesBefore));
            Assert.That(topology.Mesh.Indices, Is.EqualTo(indicesBefore));
        }

        [Test]
        public void Move_AppliesAPointOnlyOnceWhenItIsListedTwice()
        {
            var topology = Build(TestMeshes.Quad());

            var result = Move(topology, UvChannel.Uv0, [1, 1, 1], new Vector2(0.5f, 0));

            Assert.That(Uv0(result.Vertices![1]), Is.EqualTo(Uv0(topology.Mesh.Vertices[1]) + new Vector2(0.5f, 0)));
        }

        [Test]
        public void Move_WithZeroOffset_GivesTheSameData()
        {
            var topology = Build(TestMeshes.Quad());

            var result = Move(topology, UvChannel.Uv0, [0, 1, 2, 3], Vector2.Zero);

            Assert.That(result.Vertices, Is.EqualTo(topology.Mesh.Vertices));
        }

        [Test]
        public void Move_WithoutValidPoints_IsRefused()
        {
            var topology = Build(TestMeshes.Quad());

            Assert.That(Move(topology, UvChannel.Uv0, [], Vector2.One).Error, Is.EqualTo(UvOperationError.NothingSelected));
            Assert.That(Move(topology, UvChannel.Uv0, [-1, 99], Vector2.One).Error, Is.EqualTo(UvOperationError.NothingSelected));
        }

        [Test]
        public void Move_WithAValueThatIsNotFinite_IsRefused()
        {
            var topology = Build(TestMeshes.Quad());

            Assert.That(Move(topology, UvChannel.Uv0, [0], new Vector2(float.NaN, 0)).Error, Is.EqualTo(UvOperationError.InvalidValue));
            Assert.That(Move(topology, UvChannel.Uv0, [0], new Vector2(0, float.PositiveInfinity)).Error, Is.EqualTo(UvOperationError.InvalidValue));
        }

        [Test]
        public void Move_ThatOverflows_IsRefusedAsAWhole()
        {
            var (vertices, indices) = TestMeshes.Quad();
            vertices[1].TextureCoordinate = new Vector2(float.MaxValue, 0);
            var topology = Build((vertices, indices));

            var result = Move(topology, UvChannel.Uv0, [0, 1], new Vector2(float.MaxValue, 0));

            Assert.That(result.Error, Is.EqualTo(UvOperationError.InvalidValue));
            Assert.That(result.Vertices, Is.Null);
        }
    }
}
