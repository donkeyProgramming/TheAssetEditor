using Editors.KitbasherEditor.UvEditor.Topology;

namespace Test.UvEditor
{
    [TestFixture]
    public class UvSelectionModelTests
    {
        private static UvTopology SeamCube()
        {
            var (vertices, indices) = TestMeshes.Cube(separateIslands: true);
            return UvTopology.Build(UvMeshSnapshot.Create(vertices, indices));
        }

        [Test]
        public void Apply_Replace_Add_Toggle()
        {
            var model = new UvSelectionModel(SeamCube(), UvChannel.Uv0);

            Assert.That(model.Apply([1, 2], UvSelectMode.Replace), Is.True);
            Assert.That(model.Points(), Is.EqualTo(new[] { 1, 2 }));

            Assert.That(model.Apply([2, 3], UvSelectMode.Add), Is.True);
            Assert.That(model.Points(), Is.EqualTo(new[] { 1, 2, 3 }));

            Assert.That(model.Apply([3, 4], UvSelectMode.Toggle), Is.True);
            Assert.That(model.Points(), Is.EqualTo(new[] { 1, 2, 4 }));

            Assert.That(model.Apply([], UvSelectMode.Replace), Is.True);
            Assert.That(model.Count, Is.EqualTo(0));
        }

        [Test]
        public void Apply_ReportsNoChangeAndIgnoresOutOfRangeIds()
        {
            var topology = SeamCube();
            var model = new UvSelectionModel(topology, UvChannel.Uv0);
            model.Apply([1], UvSelectMode.Replace);

            Assert.That(model.Apply([1], UvSelectMode.Replace), Is.False);
            Assert.That(model.Apply([1], UvSelectMode.Add), Is.False);
            Assert.That(model.Apply([-1, topology.Channel(UvChannel.Uv0).PointCount], UvSelectMode.Add), Is.False);
            Assert.That(model.Points(), Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void SetFromPhysical_SelectsEveryUvPointOfTheLogicalVertex_AndIsIdempotent()
        {
            var model = new UvSelectionModel(SeamCube(), UvChannel.Uv0);

            Assert.That(model.SetFromPhysical([0]), Is.True);
            Assert.That(model.Count, Is.EqualTo(3));
            Assert.That(model.SetFromPhysical([0]), Is.False);
        }

        [Test]
        public void ToPhysical_SelectingOneSeamPoint_ReturnsAllPhysicalVerticesOfTheLogicalVertex()
        {
            var topology = SeamCube();
            var model = new UvSelectionModel(topology, UvChannel.Uv0);
            model.Apply([topology.Channel(UvChannel.Uv0).PointOfPhysical(0)], UvSelectMode.Replace);

            var physical = model.ToPhysical();

            Assert.That(model.Count, Is.EqualTo(1));
            Assert.That(physical, Is.EqualTo(topology.PhysicalOfLogical(topology.LogicalOfPhysical(0))));
        }

        [Test]
        public void SetChannel_KeepsTheSelectionThroughTheLogicalVertices()
        {
            var topology = SeamCube();
            var model = new UvSelectionModel(topology, UvChannel.Uv0);
            var logical = topology.LogicalOfPhysical(0);
            model.Apply([topology.Channel(UvChannel.Uv0).PointOfPhysical(0)], UvSelectMode.Replace);

            Assert.That(model.SetChannel(UvChannel.Uv1), Is.True);
            Assert.That(model.Channel, Is.EqualTo(UvChannel.Uv1));
            Assert.That(model.Points(), Is.EqualTo(topology.Channel(UvChannel.Uv1).PointsOfLogical(logical)));

            model.SetChannel(UvChannel.Uv0);
            Assert.That(model.Points(), Is.EqualTo(topology.Channel(UvChannel.Uv0).PointsOfLogical(logical)));
            Assert.That(model.SetChannel(UvChannel.Uv0), Is.False);
        }

        [Test]
        public void Clear_RemovesEverything()
        {
            var model = new UvSelectionModel(SeamCube(), UvChannel.Uv0);
            model.Apply([1, 2], UvSelectMode.Replace);

            Assert.That(model.Clear(), Is.True);
            Assert.That(model.Clear(), Is.False);
            Assert.That(model.IsSelected(1), Is.False);
        }
    }
}
