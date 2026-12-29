using Editors.KitbasherEditor.UvEditor.Operations;
using Editors.KitbasherEditor.UvEditor.Topology;
using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework;

namespace Test.UvEditor
{
    /// <summary>Stack only moves UV points on top of each other. Weld also makes them one point, which can stand for several logical vertices.</summary>
    [TestFixture]
    public class UvStackWeldTests
    {
        private static UvTopology Build((VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices) mesh, UvTopologyHints? hints = null) =>
            UvTopology.Build(UvMeshSnapshot.Create(mesh.Vertices, mesh.Indices), hints);

        private static UvTopology Rebuild(UvOperationResult result) => Build((result.Vertices!, result.Indices!), result.Hints);

        /// <summary>Points of the physical vertices 0 and 2 of the quad, which are two different logical vertices.</summary>
        private static int[] QuadPoints(UvTopology topology) =>
            [topology.Channel(UvChannel.Uv0).PointOfPhysical(0), topology.Channel(UvChannel.Uv0).PointOfPhysical(2)];

        /// <summary>Two points of the same logical vertex (a seam corner of the cube).</summary>
        private static int[] SeamPoints(UvTopology topology)
        {
            var points = topology.Channel(UvChannel.Uv0).PointsOfLogical(topology.LogicalOfPhysical(0));
            return [points[0], points[1]];
        }

        // 2.5.1
        [Test]
        public void Stack_DoesNotWeld_PointsOfDifferentLogicalVertices()
        {
            var topology = Build(TestMeshes.Quad());

            var result = UvOperations.Stack(topology, UvChannel.Uv0, QuadPoints(topology));
            var stacked = Rebuild(result);
            var uv0 = stacked.Channel(UvChannel.Uv0);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(uv0.PointCount, Is.EqualTo(4), "on top of each other, but still two points");
            Assert.That(uv0.PointOfPhysical(0), Is.Not.EqualTo(uv0.PointOfPhysical(2)));
            Assert.That(uv0.PositionOfPoint(uv0.PointOfPhysical(0)), Is.EqualTo(uv0.PositionOfPoint(uv0.PointOfPhysical(2))));
            Assert.That(stacked.PhysicalToUvPoints([0], UvChannel.Uv0), Is.EqualTo(new[] { uv0.PointOfPhysical(0) }));
        }

        [Test]
        public void Stack_DoesNotWeld_PointsOfTheSameLogicalVertex()
        {
            var topology = Build(TestMeshes.Cube(separateIslands: true));
            var logical = topology.LogicalOfPhysical(0);

            var stacked = Rebuild(UvOperations.Stack(topology, UvChannel.Uv0, SeamPoints(topology)));

            Assert.That(stacked.Channel(UvChannel.Uv0).PointsOfLogical(logical), Has.Count.EqualTo(3));
        }

        [Test]
        public void Stack_OfAnAlreadyStackedSeam_StillDoesNotWeld()
        {
            var topology = Build(TestMeshes.Cube(separateIslands: true));
            var logical = topology.LogicalOfPhysical(0);
            var once = UvOperations.Stack(topology, UvChannel.Uv0, SeamPoints(topology));
            var stacked = Rebuild(once);

            var twice = Rebuild(UvOperations.Stack(stacked, UvChannel.Uv0, SeamPoints(stacked)));

            Assert.That(twice.Channel(UvChannel.Uv0).PointsOfLogical(logical), Has.Count.EqualTo(3));
        }

        // 2.5.2
        [Test]
        public void Weld_JoinsPointsOfDifferentLogicalVertices()
        {
            var topology = Build(TestMeshes.Quad());

            var result = UvOperations.Weld(topology, UvChannel.Uv0, QuadPoints(topology));
            var welded = Rebuild(result);
            var uv0 = welded.Channel(UvChannel.Uv0);
            var point = uv0.PointOfPhysical(0);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(uv0.PointCount, Is.EqualTo(3));
            Assert.That(uv0.PointOfPhysical(2), Is.EqualTo(point));
            Assert.That(uv0.PhysicalOfPoint(point), Is.EqualTo(new[] { 0, 2 }));
            Assert.That(uv0.LogicalsOfPoint(point), Is.EqualTo(new[] { welded.LogicalOfPhysical(0), welded.LogicalOfPhysical(2) }));
            Assert.That(welded.LogicalCount, Is.EqualTo(topology.LogicalCount), "the logical vertices stay what they were");
            Assert.That(welded.LogicalOfPhysical(0), Is.Not.EqualTo(welded.LogicalOfPhysical(2)));
            Assert.That(uv0.PointsOfLogical(welded.LogicalOfPhysical(0)), Is.EqualTo(new[] { point }));
            Assert.That(uv0.PointsOfLogical(welded.LogicalOfPhysical(2)), Is.EqualTo(new[] { point }));
            Assert.That(uv0.PositionOfPoint(point), Is.EqualTo(new Vector2(0.5f, 0.5f)));
        }

        [Test]
        public void Weld_JoinsPointsOfTheSameLogicalVertex()
        {
            var topology = Build(TestMeshes.Cube(separateIslands: true));
            var logical = topology.LogicalOfPhysical(0);

            var welded = Rebuild(UvOperations.Weld(topology, UvChannel.Uv0, SeamPoints(topology)));

            Assert.That(welded.Channel(UvChannel.Uv0).PointsOfLogical(logical), Has.Count.EqualTo(2));
        }

        [Test]
        public void Weld_OfAWeldedPointAndAnotherPoint_ExtendsTheWeld()
        {
            var topology = Build(TestMeshes.Quad());
            var welded = Rebuild(UvOperations.Weld(topology, UvChannel.Uv0, QuadPoints(topology)));
            var uv0 = welded.Channel(UvChannel.Uv0);

            var again = Rebuild(UvOperations.Weld(welded, UvChannel.Uv0, [uv0.PointOfPhysical(0), uv0.PointOfPhysical(3)]));

            var point = again.Channel(UvChannel.Uv0).PointOfPhysical(0);
            Assert.That(again.Channel(UvChannel.Uv0).PhysicalOfPoint(point), Is.EqualTo(new[] { 0, 2, 3 }));
            Assert.That(again.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(2));
        }

        // 2.5.3
        [Test]
        public void SelectingAWeldedPoint_SelectsAllItsVertices()
        {
            var topology = Build(TestMeshes.Quad());
            var welded = Rebuild(UvOperations.Weld(topology, UvChannel.Uv0, QuadPoints(topology)));
            var selection = new UvSelectionModel(welded, UvChannel.Uv0);

            selection.Apply([welded.Channel(UvChannel.Uv0).PointOfPhysical(0)], UvSelectMode.Replace);

            Assert.That(selection.ToPhysical(), Is.EqualTo(new[] { 0, 2 }));
        }

        [Test]
        public void SelectingAStackedPoint_SelectsOnlyThatPoint()
        {
            var topology = Build(TestMeshes.Quad());
            var stacked = Rebuild(UvOperations.Stack(topology, UvChannel.Uv0, QuadPoints(topology)));
            var selection = new UvSelectionModel(stacked, UvChannel.Uv0);

            selection.Apply([stacked.Channel(UvChannel.Uv0).PointOfPhysical(0)], UvSelectMode.Replace);

            Assert.That(selection.ToPhysical(), Is.EqualTo(new[] { 0 }));
        }

        // 2.5.4
        [TestCase(0)]
        [TestCase(2)]
        public void SelectingEitherVertexIn3D_SelectsTheWeldedPoint(int physical)
        {
            var topology = Build(TestMeshes.Quad());
            var welded = Rebuild(UvOperations.Weld(topology, UvChannel.Uv0, QuadPoints(topology)));
            var selection = new UvSelectionModel(welded, UvChannel.Uv0);

            selection.SetFromPhysical([physical]);

            Assert.That(selection.Points(), Is.EqualTo(new[] { welded.Channel(UvChannel.Uv0).PointOfPhysical(0) }));
            Assert.That(selection.ToPhysical(), Is.EqualTo(new[] { 0, 2 }));
        }

        [Test]
        public void SelectingAnUnrelatedVertexIn3D_DoesNotSelectTheWeldedPoint()
        {
            var topology = Build(TestMeshes.Quad());
            var welded = Rebuild(UvOperations.Weld(topology, UvChannel.Uv0, QuadPoints(topology)));
            var selection = new UvSelectionModel(welded, UvChannel.Uv0);

            selection.SetFromPhysical([1]);

            Assert.That(selection.Points(), Is.EqualTo(new[] { welded.Channel(UvChannel.Uv0).PointOfPhysical(1) }));
        }

        // 2.5.5
        [TestCase(true)]
        [TestCase(false)]
        public void StackAndWeld_OnlyChangeTheUvOfTheChosenChannel(bool weld)
        {
            var mesh = TestMeshes.Quad();
            for (var i = 0; i < mesh.Vertices.Length; i++)
            {
                mesh.Vertices[i].Tangent = new Vector3(i, 1, 2);
                mesh.Vertices[i].BiNormal = new Vector3(3, i, 4);
                mesh.Vertices[i].BlendWeights = new Vector4(0.5f, 0.5f, 0, 0);
                mesh.Vertices[i].BlendIndices = new Vector4(i, 1, 0, 0);
                mesh.Vertices[i].Colour = new Vector4(i, 0, 0, 1);
            }

            var topology = Build(mesh);
            var result = weld ? UvOperations.Weld(topology, UvChannel.Uv0, QuadPoints(topology)) : UvOperations.Stack(topology, UvChannel.Uv0, QuadPoints(topology));

            Assert.That(result.Vertices, Has.Length.EqualTo(mesh.Vertices.Length));
            Assert.That(result.Indices, Is.EqualTo(mesh.Indices));
            for (var i = 0; i < mesh.Vertices.Length; i++)
            {
                var expected = mesh.Vertices[i];
                if (i is 0 or 2)
                    expected.TextureCoordinate = new Vector2(0.5f, 0.5f);

                Assert.That(result.Vertices![i], Is.EqualTo(expected), $"vertex {i}");
            }
        }

        [Test]
        public void StackAndWeld_DoNotChangeTheInputMesh()
        {
            var mesh = TestMeshes.Quad();
            var vertices = mesh.Vertices.ToArray();
            var indices = mesh.Indices.ToArray();
            var topology = Build(mesh);

            UvOperations.Weld(topology, UvChannel.Uv0, QuadPoints(topology));
            UvOperations.Stack(topology, UvChannel.Uv0, QuadPoints(topology));

            Assert.That(mesh.Vertices, Is.EqualTo(vertices));
            Assert.That(mesh.Indices, Is.EqualTo(indices));
        }

        // 2.5.6
        [TestCase(true)]
        [TestCase(false)]
        public void StackAndWeld_AreRestoredByTheMemoryOfTheStatesBeforeAndAfter(bool weld)
        {
            var memory = new UvTopologyMemory();
            var meshId = new object();
            var mesh = TestMeshes.Quad();
            var topology = Build(mesh, memory.HintsOf(meshId, mesh.Vertices, mesh.Indices));
            var result = weld ? UvOperations.Weld(topology, UvChannel.Uv0, QuadPoints(topology)) : UvOperations.Stack(topology, UvChannel.Uv0, QuadPoints(topology));
            memory.Remember(meshId, result.Vertices!, result.Indices!, result.Hints!);

            var after = Build((result.Vertices!, result.Indices!), memory.HintsOf(meshId, result.Vertices!, result.Indices!));
            var undone = Build(mesh, memory.HintsOf(meshId, mesh.Vertices, mesh.Indices));
            var redone = Build((result.Vertices!, result.Indices!), memory.HintsOf(meshId, result.Vertices!, result.Indices!));

            Assert.That(undone.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(4));
            Assert.That(redone.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(after.Channel(UvChannel.Uv0).PointCount));
            Assert.That(after.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(weld ? 3 : 4));
            Assert.That(redone.Channel(UvChannel.Uv0).PointOfPhysical(2) == redone.Channel(UvChannel.Uv0).PointOfPhysical(0), Is.EqualTo(weld));
        }

        // 2.5.7
        [TestCase(true)]
        [TestCase(false)]
        public void StackAndWeld_RefuseInvalidRequests_AndChangeNothing(bool weld)
        {
            var mesh = TestMeshes.Quad();
            mesh.Vertices[3].TextureCoordinate = new Vector2(float.NaN, 0);
            var topology = Build(mesh);
            var vertices = mesh.Vertices.ToArray();
            UvOperationResult Run(params int[] points) => weld ? UvOperations.Weld(topology, UvChannel.Uv0, points) : UvOperations.Stack(topology, UvChannel.Uv0, points);

            var results = new[]
            {
                (Run(), UvOperationError.NothingSelected),
                (Run(1), UvOperationError.NotEnoughPoints),
                (Run(1, 1), UvOperationError.NotEnoughPoints),
                (Run(0, 0, 1), UvOperationError.InvalidPoint),
                (Run(0, 99), UvOperationError.InvalidPoint),
                (Run(0, -1), UvOperationError.InvalidPoint),
                (Run(0, topology.Channel(UvChannel.Uv0).PointCount), UvOperationError.InvalidPoint),
                (Run(0, topology.Channel(UvChannel.Uv0).PointOfPhysical(3)), UvOperationError.InvalidValue),
            };

            foreach (var (result, error) in results)
            {
                Assert.That(result.Error, Is.EqualTo(error));
                Assert.That(result.Succeeded, Is.False);
                Assert.That(result.Vertices, Is.Null);
                Assert.That(result.Indices, Is.Null);
                Assert.That(result.Hints, Is.Null);
            }

            Assert.That(mesh.Vertices.Take(3), Is.EqualTo(vertices.Take(3)));
        }

        [Test]
        public void StackAndWeld_OfTheSecondChannel_DoNotChangeTheFirst()
        {
            var mesh = TestMeshes.Quad();
            var topology = Build(mesh);
            var uv1 = topology.Channel(UvChannel.Uv1);

            var result = UvOperations.Weld(topology, UvChannel.Uv1, [uv1.PointOfPhysical(0), uv1.PointOfPhysical(2)]);

            Assert.That(result.Succeeded, Is.True);
            for (var i = 0; i < mesh.Vertices.Length; i++)
                Assert.That(result.Vertices![i].TextureCoordinate, Is.EqualTo(mesh.Vertices[i].TextureCoordinate));
        }
    }
}
