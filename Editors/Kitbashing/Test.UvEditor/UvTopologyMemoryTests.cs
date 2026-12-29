using Editors.KitbasherEditor.UvEditor.Topology;
using GameWorld.Core.Rendering;

namespace Test.UvEditor
{
    [TestFixture]
    public class UvTopologyMemoryTests
    {
        private sealed class FakeMesh;

        private static UvTopologyHints Hints(int marker) => UvTopologyHints.None.WithLogicalOfPhysical([marker]);

        private static (VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices) State(float x) =>
            ([TestMeshes.Vertex(x, 0, 0)], []);

        private static int MarkerOf(UvTopologyHints hints) => hints.LogicalOfPhysical![0];

        [Test]
        public void ARememberedState_IsFoundAgainByItsMeshAndData()
        {
            var memory = new UvTopologyMemory();
            var mesh = new FakeMesh();
            var (vertices, indices) = State(1);

            memory.Remember(mesh, vertices, indices, Hints(7));

            Assert.That(MarkerOf(memory.HintsOf(mesh, vertices.ToArray(), indices.ToArray())), Is.EqualTo(7));
        }

        [Test]
        public void AnotherState_OfTheSameMesh_HasNoHints()
        {
            var memory = new UvTopologyMemory();
            var mesh = new FakeMesh();
            var (vertices, indices) = State(1);
            memory.Remember(mesh, vertices, indices, Hints(7));

            var (other, otherIndices) = State(2);

            Assert.That(memory.HintsOf(mesh, other, otherIndices), Is.SameAs(UvTopologyHints.None));
        }

        [Test]
        public void TheSameVerticesWithOtherIndices_AreAnotherState()
        {
            var memory = new UvTopologyMemory();
            var mesh = new FakeMesh();
            var (vertices, _) = State(1);
            memory.Remember(mesh, vertices, [0, 0, 0], Hints(7));

            Assert.That(memory.HintsOf(mesh, vertices, []), Is.SameAs(UvTopologyHints.None));
        }

        [Test]
        public void TwoMeshesWithIdenticalData_DoNotShareHints()
        {
            var memory = new UvTopologyMemory();
            var meshA = new FakeMesh();
            var meshB = new FakeMesh();
            var (vertices, indices) = State(1);
            memory.Remember(meshA, vertices, indices, Hints(1));

            Assert.That(memory.HintsOf(meshB, vertices.ToArray(), indices.ToArray()), Is.SameAs(UvTopologyHints.None), "B has no hints of its own yet");

            memory.Remember(meshB, vertices, indices, Hints(2));

            Assert.That(MarkerOf(memory.HintsOf(meshA, vertices, indices)), Is.EqualTo(1));
            Assert.That(MarkerOf(memory.HintsOf(meshB, vertices, indices)), Is.EqualTo(2));
        }

        [Test]
        public void DifferentStatesOfOneMesh_KeepTheirOwnHints_AndAnyOrderOfAccessFindsThem()
        {
            // The states an undo and a redo move between
            var memory = new UvTopologyMemory();
            var mesh = new FakeMesh();
            var (s0, i0) = State(0);
            var (s1, i1) = State(1);
            memory.Remember(mesh, s0, i0, Hints(0));
            memory.Remember(mesh, s1, i1, Hints(1));

            Assert.That(MarkerOf(memory.HintsOf(mesh, s0, i0)), Is.EqualTo(0), "back to S0");
            Assert.That(MarkerOf(memory.HintsOf(mesh, s1, i1)), Is.EqualTo(1), "forward to S1");
            Assert.That(MarkerOf(memory.HintsOf(mesh, s0, i0)), Is.EqualTo(0));
        }

        [Test]
        public void ForgettingAMesh_DropsItsStatesOnly()
        {
            var memory = new UvTopologyMemory();
            var meshA = new FakeMesh();
            var meshB = new FakeMesh();
            var (vertices, indices) = State(1);
            memory.Remember(meshA, vertices, indices, Hints(1));
            memory.Remember(meshB, vertices, indices, Hints(2));

            memory.Forget(meshA);

            Assert.That(memory.HintsOf(meshA, vertices, indices), Is.SameAs(UvTopologyHints.None));
            Assert.That(MarkerOf(memory.HintsOf(meshB, vertices, indices)), Is.EqualTo(2));
        }

        [Test]
        public void AMeshThatTakesTheArraysOfAForgottenMesh_DoesNotInheritItsHints()
        {
            var memory = new UvTopologyMemory();
            var removed = new FakeMesh();
            var (vertices, indices) = State(1);
            memory.Remember(removed, vertices, indices, Hints(1));
            memory.Forget(removed);

            var created = new FakeMesh();

            Assert.That(memory.HintsOf(created, vertices.ToArray(), indices.ToArray()), Is.SameAs(UvTopologyHints.None));
        }

        [Test]
        public void OnlyTheNewestStatesOfAMeshAreKept_AndAnotherMeshIsNotAffected()
        {
            var memory = new UvTopologyMemory();
            var busy = new FakeMesh();
            var quiet = new FakeMesh();
            var (quietVertices, quietIndices) = State(-1);
            memory.Remember(quiet, quietVertices, quietIndices, Hints(-1));

            for (var i = 0; i < UvTopologyMemory.StatesPerMesh + 5; i++)
            {
                var (vertices, indices) = State(i);
                memory.Remember(busy, vertices, indices, Hints(i));
            }

            var (oldest, oldestIndices) = State(0);
            var (newest, newestIndices) = State(UvTopologyMemory.StatesPerMesh + 4);
            Assert.That(memory.HintsOf(busy, oldest, oldestIndices), Is.SameAs(UvTopologyHints.None), "the oldest state of the busy mesh was dropped");
            Assert.That(MarkerOf(memory.HintsOf(busy, newest, newestIndices)), Is.EqualTo(UvTopologyMemory.StatesPerMesh + 4));
            Assert.That(MarkerOf(memory.HintsOf(quiet, quietVertices, quietIndices)), Is.EqualTo(-1), "the quiet mesh kept its state");
        }

        [Test]
        public void RememberingTheSameStateAgain_ReplacesItsHintsAndKeepsOneEntry()
        {
            var memory = new UvTopologyMemory();
            var mesh = new FakeMesh();
            var (vertices, indices) = State(1);
            memory.Remember(mesh, vertices, indices, Hints(1));
            memory.Remember(mesh, vertices, indices, Hints(2));

            Assert.That(MarkerOf(memory.HintsOf(mesh, vertices, indices)), Is.EqualTo(2));

            for (var i = 10; i < 10 + UvTopologyMemory.StatesPerMesh - 1; i++)
            {
                var (other, otherIndices) = State(i);
                memory.Remember(mesh, other, otherIndices, Hints(i));
            }

            Assert.That(MarkerOf(memory.HintsOf(mesh, vertices, indices)), Is.EqualTo(2), "still within the newest states, it was not counted twice");
        }

        [Test]
        public void Clear_DropsEveryMesh()
        {
            var memory = new UvTopologyMemory();
            var mesh = new FakeMesh();
            var (vertices, indices) = State(1);
            memory.Remember(mesh, vertices, indices, Hints(1));

            memory.Clear();

            Assert.That(memory.HintsOf(mesh, vertices, indices), Is.SameAs(UvTopologyHints.None));
        }
    }
}
