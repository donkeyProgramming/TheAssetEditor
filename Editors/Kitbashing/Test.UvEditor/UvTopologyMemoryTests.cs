using Editors.KitbasherEditor.UvEditor.Topology;
using GameWorld.Core.Rendering;

namespace Test.UvEditor
{
    [TestFixture]
    public class UvTopologyMemoryTests
    {
        private static UvTopologyHints Hints(int marker) => UvTopologyHints.None.WithLogicalOfPhysical([marker]);

        private static (VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices) Mesh(float x) =>
            ([TestMeshes.Vertex(x, 0, 0)], []);

        [Test]
        public void ARememberedState_IsFoundAgainByItsData()
        {
            var memory = new UvTopologyMemory();
            var (vertices, indices) = Mesh(1);

            memory.Remember(vertices, indices, Hints(7));

            Assert.That(memory.HintsOf(vertices.ToArray(), indices.ToArray()).LogicalOfPhysical, Is.EqualTo(new[] { 7 }));
        }

        [Test]
        public void AnotherState_HasNoHints()
        {
            var memory = new UvTopologyMemory();
            var (vertices, indices) = Mesh(1);
            memory.Remember(vertices, indices, Hints(7));

            var (other, otherIndices) = Mesh(2);

            Assert.That(memory.HintsOf(other, otherIndices), Is.SameAs(UvTopologyHints.None));
        }

        [Test]
        public void TheSameVerticesWithOtherIndices_AreAnotherState()
        {
            var memory = new UvTopologyMemory();
            var (vertices, _) = Mesh(1);
            memory.Remember(vertices, [0, 0, 0], Hints(7));

            Assert.That(memory.HintsOf(vertices, []), Is.SameAs(UvTopologyHints.None));
        }

        [Test]
        public void OnlyTheNewestStatesAreKept()
        {
            var memory = new UvTopologyMemory();
            for (var i = 0; i < UvTopologyMemory.Capacity + 5; i++)
            {
                var (vertices, indices) = Mesh(i);
                memory.Remember(vertices, indices, Hints(i));
            }

            var (oldest, oldestIndices) = Mesh(0);
            var (newest, newestIndices) = Mesh(UvTopologyMemory.Capacity + 4);
            Assert.That(memory.HintsOf(oldest, oldestIndices), Is.SameAs(UvTopologyHints.None));
            Assert.That(memory.HintsOf(newest, newestIndices).LogicalOfPhysical, Is.EqualTo(new[] { UvTopologyMemory.Capacity + 4 }));
        }

        [Test]
        public void RememberingTheSameStateAgain_ReplacesItsHintsAndKeepsOneEntry()
        {
            var memory = new UvTopologyMemory();
            var (vertices, indices) = Mesh(1);
            memory.Remember(vertices, indices, Hints(1));
            memory.Remember(vertices, indices, Hints(2));

            Assert.That(memory.HintsOf(vertices, indices).LogicalOfPhysical, Is.EqualTo(new[] { 2 }));

            for (var i = 10; i < 10 + UvTopologyMemory.Capacity - 1; i++)
            {
                var (other, otherIndices) = Mesh(i);
                memory.Remember(other, otherIndices, Hints(i));
            }

            Assert.That(memory.HintsOf(vertices, indices).LogicalOfPhysical, Is.EqualTo(new[] { 2 }), "still within the newest states");
        }
    }
}
