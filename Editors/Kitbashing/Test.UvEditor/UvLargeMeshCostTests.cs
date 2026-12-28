using System.Diagnostics;
using Editors.KitbasherEditor.UvEditor.Operations;
using Editors.KitbasherEditor.UvEditor.Topology;
using Microsoft.Xna.Framework;

namespace Test.UvEditor
{
    /// <summary>Cost of one live preview on the largest mesh a rigid model can hold. The numbers are written to the test output.</summary>
    [TestFixture]
    public class UvLargeMeshCostTests
    {
        private const int VertexCount = 65535;

        [Test]
        public void TopologyBuild_AndOnePreviewOfAWholeMeshMove_StayCheap()
        {
            var (vertices, indices) = TestMeshes.Large(VertexCount);
            var snapshot = UvMeshSnapshot.Create(vertices, indices);

            var watch = Stopwatch.StartNew();
            var topology = UvTopology.Build(snapshot);
            var buildMs = watch.Elapsed.TotalMilliseconds;

            var uv0 = topology.Channel(UvChannel.Uv0);
            var points = Enumerable.Range(0, uv0.PointCount).ToArray();
            UvOperations.Transform(topology, UvChannel.Uv0, points, UvAffine.Translation(new Vector2(0.1f, 0)));

            const int runs = 20;
            GC.Collect();
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            watch.Restart();
            for (var i = 0; i < runs; i++)
                Assert.That(UvOperations.Transform(topology, UvChannel.Uv0, points, UvAffine.Translation(new Vector2(0.1f * i, 0))).Succeeded, Is.True);
            var previewMs = watch.Elapsed.TotalMilliseconds / runs;
            var allocatedPerPreview = (GC.GetAllocatedBytesForCurrentThread() - allocatedBefore) / runs;

            TestContext.Out.WriteLine($"{VertexCount} vertices: topology build {buildMs:F1} ms, preview {previewMs:F2} ms, {allocatedPerPreview / 1024.0 / 1024.0:F2} MiB allocated per preview");

            Assert.That(buildMs, Is.LessThan(2000));
            Assert.That(previewMs, Is.LessThan(100), "a drag at 10 fps or better");
            Assert.That(allocatedPerPreview, Is.LessThan(4L * VertexCount * 128), "about one copy of the vertex array per preview");
        }
    }
}
