using System.Runtime.CompilerServices;
using Editors.KitbasherEditor.UvEditor.Operations;
using Editors.KitbasherEditor.UvEditor.Topology;
using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework;

namespace Test.UvEditor
{
    /// <summary>
    /// What makes two physical vertices one logical vertex: the same attributes that make them look like one vertex in the 3D view
    /// (position, normal, skinning) and an edge in common, never the position alone.
    /// </summary>
    [TestFixture]
    public class UvLogicalIdentityTests
    {
        private static readonly Vector3 s_up = Vector3.UnitZ;

        private static UvTopology Build(VertexPositionNormalTextureCustom[] vertices, ushort[] indices, UvTopologyHints? hints = null) =>
            UvTopology.Build(UvMeshSnapshot.Create(vertices, indices), hints);

        /// <summary>
        /// Two triangles along the edge A-B, each with its own UV island. Physical 0-2 are A, B, C and 3-5 are A', B', D. A and A' are the same
        /// corner of the model, B and B' as well.
        /// </summary>
        private static (VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices) SeamMesh(Vector3? normalOfA2 = null) =>
        (
            [
                TestMeshes.Vertex(0, 0, 0, 0.0f, 0.0f, normal: s_up),
                TestMeshes.Vertex(1, 0, 0, 0.4f, 0.0f, normal: s_up),
                TestMeshes.Vertex(0, 1, 0, 0.0f, 0.4f, normal: s_up),
                TestMeshes.Vertex(0, 0, 0, 0.6f, 0.6f, normal: normalOfA2 ?? s_up),
                TestMeshes.Vertex(1, 0, 0, 1.0f, 0.6f, normal: s_up),
                TestMeshes.Vertex(1, 1, 0, 1.0f, 1.0f, normal: s_up),
            ],
            [0, 1, 2, 3, 4, 5]
        );

        /// <summary>Two triangles that only touch in one physical vertex (a bow tie). Physical 0 is the shared vertex.</summary>
        private static (VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices) BowTie() =>
        (
            [
                TestMeshes.Vertex(0, 0, 0, 0.5f, 0.5f, normal: s_up),
                TestMeshes.Vertex(1, 0, 0, 0.9f, 0.5f, normal: s_up),
                TestMeshes.Vertex(0, 1, 0, 0.5f, 0.9f, normal: s_up),
                TestMeshes.Vertex(-1, 0, 0, 0.1f, 0.5f, normal: s_up),
                TestMeshes.Vertex(0, -1, 0, 0.5f, 0.1f, normal: s_up),
            ],
            [0, 1, 2, 0, 3, 4]
        );

        // 1.5.1
        [Test]
        public void SeamDuplicates_ShareOneLogicalVertex()
        {
            var (vertices, indices) = SeamMesh();

            var topology = Build(vertices, indices);
            var uv0 = topology.Channel(UvChannel.Uv0);

            Assert.That(topology.PhysicalCount, Is.EqualTo(6));
            Assert.That(topology.LogicalCount, Is.EqualTo(4));
            Assert.That(topology.LogicalOfPhysical(3), Is.EqualTo(topology.LogicalOfPhysical(0)));
            Assert.That(topology.LogicalOfPhysical(4), Is.EqualTo(topology.LogicalOfPhysical(1)));
            Assert.That(uv0.PointCount, Is.EqualTo(6), "different UVs, so the seam is two points per vertex");
            Assert.That(uv0.PointsOfLogical(topology.LogicalOfPhysical(0)), Has.Count.EqualTo(2));
            Assert.That(uv0.SeamCount, Is.EqualTo(2));
            Assert.That(topology.PhysicalToUvPoints([0], UvChannel.Uv0), Is.EquivalentTo(new[] { uv0.PointOfPhysical(0), uv0.PointOfPhysical(3) }));
            Assert.That(topology.UvPointsToPhysical([uv0.PointOfPhysical(0)], UvChannel.Uv0), Is.EqualTo(new[] { 0, 3 }), "a seam point stands for its vertex, so the 3D side gets the whole vertex");
        }

        // 1.5.2
        [Test]
        public void CoincidentVerticesOfDisconnectedTriangles_StayIndependent()
        {
            // Same position, same normal, but no edge in common
            var vertices = new[]
            {
                TestMeshes.Vertex(0, 0, 0, 0.1f, 0.1f, normal: s_up), TestMeshes.Vertex(1, 0, 0, 0.4f, 0.1f, normal: s_up), TestMeshes.Vertex(0, 1, 0, 0.1f, 0.4f, normal: s_up),
                TestMeshes.Vertex(0, 0, 0, 0.6f, 0.6f, normal: s_up), TestMeshes.Vertex(-1, 0, 0, 0.9f, 0.6f, normal: s_up), TestMeshes.Vertex(0, -1, 0, 0.6f, 0.9f, normal: s_up),
            };

            var topology = Build(vertices, [0, 1, 2, 3, 4, 5]);
            var uv0 = topology.Channel(UvChannel.Uv0);

            Assert.That(topology.LogicalCount, Is.EqualTo(6));
            Assert.That(topology.LogicalOfPhysical(3), Is.Not.EqualTo(topology.LogicalOfPhysical(0)));
            Assert.That(uv0.SeamCount, Is.EqualTo(0));
            Assert.That(topology.PhysicalToUvPoints([0], UvChannel.Uv0), Is.EqualTo(new[] { uv0.PointOfPhysical(0) }));
            Assert.That(topology.UvPointsToPhysical([uv0.PointOfPhysical(3)], UvChannel.Uv0), Is.EqualTo(new[] { 3 }));
        }

        [Test]
        public void TrianglesThatOnlyTouchInOnePosition_StayIndependent()
        {
            // Two physical vertices at the position of the contact point, but no edge in common
            var vertices = new[]
            {
                TestMeshes.Vertex(0, 0, 0, normal: s_up), TestMeshes.Vertex(1, 0, 0, normal: s_up), TestMeshes.Vertex(0, 1, 0, normal: s_up),
                TestMeshes.Vertex(0, 0, 0, normal: s_up), TestMeshes.Vertex(-1, 0, 0, normal: s_up), TestMeshes.Vertex(0, -1, 0, normal: s_up),
            };

            var topology = Build(vertices, [0, 1, 2, 3, 4, 5]);

            Assert.That(topology.LogicalOfPhysical(0), Is.Not.EqualTo(topology.LogicalOfPhysical(3)));
        }

        // 1.5.3
        [Test]
        public void CoincidentVerticesWithDifferentNormals_StayIndependent()
        {
            var (vertices, indices) = SeamMesh(normalOfA2: -s_up);

            var topology = Build(vertices, indices);
            var uv0 = topology.Channel(UvChannel.Uv0);

            Assert.That(topology.LogicalOfPhysical(3), Is.Not.EqualTo(topology.LogicalOfPhysical(0)), "hard edge, the normals differ");
            Assert.That(topology.LogicalOfPhysical(4), Is.EqualTo(topology.LogicalOfPhysical(1)), "B and B' are still the same vertex");
            Assert.That(topology.LogicalCount, Is.EqualTo(5));
            Assert.That(topology.PhysicalToUvPoints([0], UvChannel.Uv0), Is.EqualTo(new[] { uv0.PointOfPhysical(0) }));
        }

        [Test]
        public void CubeWithHardNormals_HasAnIndependentLogicalVertexPerPhysicalVertex()
        {
            var (vertices, indices) = TestMeshes.Cube(separateIslands: false, hardNormals: true);
            var topology = Build(vertices, indices);

            Assert.That(topology.LogicalCount, Is.EqualTo(24));
        }

        [Test]
        public void CoincidentVerticesWithDifferentSkinning_StayIndependent()
        {
            var (vertices, indices) = SeamMesh();
            vertices[3].BlendIndices = new Vector4(1, 0, 0, 0);
            vertices[3].BlendWeights = new Vector4(1, 0, 0, 0);

            var topology = Build(vertices, indices);

            Assert.That(topology.LogicalOfPhysical(3), Is.Not.EqualTo(topology.LogicalOfPhysical(0)));
        }

        [Test]
        public void TangentAndBinormal_AreNotPartOfTheIdentity()
        {
            var (vertices, indices) = SeamMesh();
            vertices[3].Tangent = Vector3.UnitX;
            vertices[3].BiNormal = Vector3.UnitY;

            var topology = Build(vertices, indices);

            Assert.That(topology.LogicalOfPhysical(3), Is.EqualTo(topology.LogicalOfPhysical(0)));
        }

        // 1.5.4
        [Test]
        public void SplitCopies_KeepTheLogicalIdentityOfTheirSource()
        {
            var (vertices, indices) = BowTie();
            var topology = Build(vertices, indices);
            var split = UvOperations.Split(topology, UvChannel.Uv0, [0, 1, 2]);

            Assert.That(split.Succeeded, Is.True);
            Assert.That(split.Vertices, Has.Length.EqualTo(6));
            var withHints = Build(split.Vertices!, split.Indices!, split.Hints);
            var uv0 = withHints.Channel(UvChannel.Uv0);

            Assert.That(withHints.LogicalOfPhysical(5), Is.EqualTo(withHints.LogicalOfPhysical(0)), "the copy of vertex 0 is vertex 0 for the 3D view");
            Assert.That(withHints.LogicalCount, Is.EqualTo(topology.LogicalCount));
            Assert.That(uv0.PointsOfLogical(withHints.LogicalOfPhysical(0)), Has.Count.EqualTo(2));
            Assert.That(withHints.PhysicalToUvPoints([0], UvChannel.Uv0), Has.Count.EqualTo(2));
            Assert.That(withHints.UvPointsToPhysical([uv0.PointOfPhysical(5)], UvChannel.Uv0), Is.EqualTo(new[] { 0, 5 }));
        }

        [Test]
        public void SplitCopies_AreNotFoundFromThePositionAlone()
        {
            var (vertices, indices) = BowTie();
            var split = UvOperations.Split(Build(vertices, indices), UvChannel.Uv0, [0, 1, 2]);

            var withoutHints = Build(split.Vertices!, split.Indices!);

            Assert.That(withoutHints.LogicalOfPhysical(5), Is.Not.EqualTo(withoutHints.LogicalOfPhysical(0)), "no edge in common, so the data alone does not say they are one");
        }

        [Test]
        public void SplitCopies_DoNotJoinAnUnrelatedVertexAtTheSamePosition()
        {
            var (vertices, indices) = BowTie();
            var extra = new[]
            {
                TestMeshes.Vertex(0, 0, 0, normal: s_up), TestMeshes.Vertex(0, 0, 5, normal: s_up), TestMeshes.Vertex(0, 5, 5, normal: s_up),
            };
            var all = vertices.Concat(extra).ToArray();
            var allIndices = indices.Concat<ushort>([5, 6, 7]).ToArray();

            var split = UvOperations.Split(Build(all, allIndices), UvChannel.Uv0, [0, 1, 2]);
            var rebuilt = Build(split.Vertices!, split.Indices!, split.Hints);

            Assert.That(rebuilt.LogicalOfPhysical(8), Is.EqualTo(rebuilt.LogicalOfPhysical(0)), "the copy");
            Assert.That(rebuilt.LogicalOfPhysical(5), Is.Not.EqualTo(rebuilt.LogicalOfPhysical(0)), "the unrelated vertex at the same position");
        }

        // 1.5.5
        [Test]
        public void Identity_SurvivesUndoAndRedo()
        {
            // The view model asks the memory for the hints of whatever arrays the history put on the mesh
            var memory = new UvTopologyMemory();
            var meshId = new object();
            var (before, beforeIndices) = BowTie();
            var topology = Build(before, beforeIndices, memory.HintsOf(meshId, before, beforeIndices));
            var split = UvOperations.Split(topology, UvChannel.Uv0, [0, 1, 2]);
            memory.Remember(meshId, split.Vertices!, split.Indices!, split.Hints!);
            var afterSplit = Build(split.Vertices!, split.Indices!, memory.HintsOf(meshId, split.Vertices!, split.Indices!));

            var undone = Build(before, beforeIndices, memory.HintsOf(meshId, before, beforeIndices));
            var redone = Build(split.Vertices!, split.Indices!, memory.HintsOf(meshId, split.Vertices!, split.Indices!));

            Assert.That(undone.LogicalCount, Is.EqualTo(topology.LogicalCount));
            for (var physical = 0; physical < before.Length; physical++)
                Assert.That(undone.LogicalOfPhysical(physical), Is.EqualTo(topology.LogicalOfPhysical(physical)));
            for (var physical = 0; physical < split.Vertices!.Length; physical++)
            {
                Assert.That(redone.LogicalOfPhysical(physical), Is.EqualTo(afterSplit.LogicalOfPhysical(physical)));
                Assert.That(redone.Channel(UvChannel.Uv0).PointOfPhysical(physical), Is.EqualTo(afterSplit.Channel(UvChannel.Uv0).PointOfPhysical(physical)));
            }

            Assert.That(redone.LogicalOfPhysical(5), Is.EqualTo(redone.LogicalOfPhysical(0)));
        }

        // 1.5.6
        [Test]
        public void SplitCopies_KeepEveryAttributeOfTheirSource()
        {
            var (vertices, indices) = BowTie();
            vertices[0].Tangent = new Vector3(1, 2, 3);
            vertices[0].BiNormal = new Vector3(4, 5, 6);
            vertices[0].BlendWeights = new Vector4(0.25f, 0.75f, 0, 0);
            vertices[0].BlendIndices = new Vector4(3, 4, 0, 0);
            vertices[0].Colour = new Vector4(0.1f, 0.2f, 0.3f, 0.4f);
            vertices[0].TextureCoordinate1 = new Vector2(0.7f, 0.8f);
            var original = vertices.ToArray();

            var split = UvOperations.Split(Build(vertices, indices), UvChannel.Uv0, [0, 1, 2]);

            Assert.That(split.Vertices!.Take(original.Length), Is.EqualTo(original), "the vertices that were there are not touched");
            Assert.That(split.Vertices![5], Is.EqualTo(original[0]), "the copy has every attribute of its source");
        }

        [Test]
        public void VertexFormat_IsUnchanged()
        {
            var declaration = VertexPositionNormalTextureCustom.VertexDeclaration;

            Assert.That(Unsafe.SizeOf<VertexPositionNormalTextureCustom>(), Is.EqualTo(116));
            Assert.That(declaration.VertexStride, Is.EqualTo(116));
            Assert.That(declaration.GetVertexElements().Select(element => element.Offset), Is.EqualTo(new[] { 0, 16, 28, 36, 48, 60, 76, 92, 100 }));
        }
    }
}
