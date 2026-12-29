using Editors.KitbasherEditor.UvEditor.Topology;

namespace Test.UvEditor
{
    [TestFixture]
    public class UvSelectionMappingTests
    {
        private static UvTopology SeamCube() => UvTopology.Build(UvMeshSnapshot.Create(TestMeshes.Cube(separateIslands: true).Vertices, TestMeshes.Cube(separateIslands: true).Indices));

        [Test]
        public void PhysicalToUvPoints_ASeamVertex_SelectsAllUvPointsOfItsLogicalVertex()
        {
            var topology = SeamCube();
            var uv0 = topology.Channel(UvChannel.Uv0);

            // Physical vertex 0 is the corner at (0,0,0), which is used by three faces.
            var points = topology.PhysicalToUvPoints([0], UvChannel.Uv0);

            Assert.That(points, Is.EqualTo(uv0.PointsOfLogical(topology.LogicalOfPhysical(0))));
            Assert.That(points, Has.Count.EqualTo(3));
        }

        [Test]
        public void UvPointsToPhysical_ASeamPoint_SelectsEveryPhysicalVertexOfTheLogicalVertex()
        {
            var topology = SeamCube();
            var uv0 = topology.Channel(UvChannel.Uv0);
            var point = uv0.PointOfPhysical(0);

            var physical = topology.UvPointsToPhysical([point], UvChannel.Uv0);

            Assert.That(physical, Is.EqualTo(topology.PhysicalOfLogical(topology.LogicalOfPhysical(0))));
            Assert.That(physical, Has.Count.EqualTo(3));
        }

        [Test]
        public void RoundTrip_PhysicalToUvToPhysical_ExpandsToTheWholeLogicalVertex()
        {
            var topology = SeamCube();

            var points = topology.PhysicalToUvPoints([0], UvChannel.Uv0);
            var physical = topology.UvPointsToPhysical(points, UvChannel.Uv0);

            Assert.That(physical, Is.EqualTo(topology.PhysicalOfLogical(topology.LogicalOfPhysical(0))));
        }

        [Test]
        public void Mapping_IsSortedAndDistinct()
        {
            var topology = SeamCube();

            var points = topology.PhysicalToUvPoints([23, 0, 0, 5, 23], UvChannel.Uv0);
            var physical = topology.UvPointsToPhysical(points, UvChannel.Uv0);

            Assert.That(points, Is.Ordered.And.Unique);
            Assert.That(physical, Is.Ordered.And.Unique);
        }

        [Test]
        public void Mapping_IgnoresOutOfRangeIds()
        {
            var topology = SeamCube();

            Assert.That(topology.PhysicalToUvPoints([-1, 24, 1000], UvChannel.Uv0), Is.Empty);
            Assert.That(topology.UvPointsToPhysical([-1, 24, 1000], UvChannel.Uv0), Is.Empty);
        }

        [Test]
        public void Mapping_EmptySelection_GivesEmptyResult()
        {
            var topology = SeamCube();

            Assert.That(topology.PhysicalToUvPoints([], UvChannel.Uv0), Is.Empty);
            Assert.That(topology.UvPointsToPhysical([], UvChannel.Uv0), Is.Empty);
        }

        [Test]
        public void Mapping_UsesTheRequestedChannel()
        {
            // The cube's UV1 uses the same square on every face, so a corner has fewer UV1 points than UV0 points.
            var topology = SeamCube();

            var uv0Points = topology.PhysicalToUvPoints([0], UvChannel.Uv0);
            var uv1Points = topology.PhysicalToUvPoints([0], UvChannel.Uv1);

            Assert.That(uv0Points, Has.Count.EqualTo(3));
            Assert.That(uv1Points.Count, Is.LessThanOrEqualTo(3));
            Assert.That(uv1Points.All(p => p < topology.Channel(UvChannel.Uv1).PointCount));
        }

        [Test]
        public void Mapping_IsNotBasedOnProximity()
        {
            // Two physical vertices with the same UV but different positions are different logical vertices.
            var vertices = new[] { TestMeshes.Vertex(0, 0, 0, 0.5f, 0.5f), TestMeshes.Vertex(1, 0, 0, 0.5f, 0.5f) };
            var topology = UvTopology.Build(UvMeshSnapshot.Create(vertices, []));

            Assert.That(topology.PhysicalToUvPoints([0], UvChannel.Uv0), Is.EqualTo(new[] { 0 }));
            Assert.That(topology.UvPointsToPhysical([0], UvChannel.Uv0), Is.EqualTo(new[] { 0 }));
        }
    }
}
