using Editors.KitbasherEditor.UvEditor.Topology;
using Microsoft.Xna.Framework;

namespace Test.UvEditor
{
    [TestFixture]
    public class UvMeshSnapshotTests
    {
        [Test]
        public void Create_CopiesTheArrays()
        {
            var (vertices, indices) = TestMeshes.Quad();

            var snapshot = UvMeshSnapshot.Create(vertices, indices);
            vertices[0].TextureCoordinate = new Vector2(9, 9);
            indices[0] = 3;

            Assert.That(snapshot.Vertices[0].TextureCoordinate, Is.EqualTo(Vector2.Zero));
            Assert.That(snapshot.Indices[0], Is.EqualTo(0));
        }

        [Test]
        public void Create_Empty_IsValid()
        {
            var snapshot = UvMeshSnapshot.Create([], []);

            Assert.That(snapshot.VertexCount, Is.EqualTo(0));
            Assert.That(snapshot.TriangleCount, Is.EqualTo(0));
        }

        [Test]
        public void Create_IndexCountNotMultipleOfThree_Throws()
        {
            var (vertices, _) = TestMeshes.Quad();

            Assert.Throws<ArgumentException>(() => UvMeshSnapshot.Create(vertices, [0, 1]));
        }

        [Test]
        public void Create_IndexOutOfRange_Throws()
        {
            var (vertices, _) = TestMeshes.Quad();

            Assert.Throws<ArgumentException>(() => UvMeshSnapshot.Create(vertices, [0, 1, 4]));
        }

        [TestCase(65535)]
        [TestCase(65536)]
        public void Create_AtOrBelowTheLimit_Succeeds(int vertexCount)
        {
            var (vertices, indices) = TestMeshes.Large(vertexCount);

            var snapshot = UvMeshSnapshot.Create(vertices, indices);

            Assert.That(snapshot.VertexCount, Is.EqualTo(vertexCount));
        }

        [Test]
        public void Create_OverTheLimit_Throws()
        {
            var (vertices, indices) = TestMeshes.Large(65537);

            Assert.Throws<ArgumentException>(() => UvMeshSnapshot.Create(vertices, indices));
        }
    }
}
