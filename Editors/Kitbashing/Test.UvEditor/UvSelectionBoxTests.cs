using Editors.KitbasherEditor.UvEditor.Operations;
using Editors.KitbasherEditor.UvEditor.Topology;
using Editors.KitbasherEditor.UvEditor.Viewing;
using Microsoft.Xna.Framework;

namespace Test.UvEditor
{
    [TestFixture]
    public class UvSelectionBoxTests
    {
        private const float Tolerance = 1e-5f;

        private static UvSelectionBox Box(float minX, float minY, float maxX, float maxY) => new(new Vector2(minX, minY), new Vector2(maxX, maxY));

        private static void AssertNear(Vector2 actual, Vector2 expected) =>
            Assert.That(Vector2.Distance(actual, expected), Is.LessThan(Tolerance), $"{actual} should be {expected}");

        [Test]
        public void Affine_RotationKeepsThePivotAndTurnsAQuarter()
        {
            var rotation = UvAffine.RotateAbout(new Vector2(1, 1), MathF.PI / 2);

            AssertNear(rotation.Apply(new Vector2(1, 1)), new Vector2(1, 1));
            AssertNear(rotation.Apply(new Vector2(2, 1)), new Vector2(1, 2));
        }

        [Test]
        public void Affine_ScaleKeepsThePivot()
        {
            var scale = UvAffine.ScaleAbout(new Vector2(1, 2), 3, -1);

            AssertNear(scale.Apply(new Vector2(1, 2)), new Vector2(1, 2));
            AssertNear(scale.Apply(new Vector2(2, 3)), new Vector2(4, 1));
        }

        [Test]
        public void Affine_IdentityIsIdentityAndNanIsNotFinite()
        {
            Assert.That(UvAffine.Identity.IsIdentity, Is.True);
            Assert.That(UvAffine.Translation(Vector2.One).IsIdentity, Is.False);
            Assert.That(UvAffine.ScaleAbout(Vector2.Zero, float.NaN, 1).IsFinite, Is.False);
        }

        [Test]
        public void FromPoints_GivesTheBoundsOfTheGivenPointsOnly()
        {
            var (vertices, indices) = TestMeshes.Quad();
            var topology = UvTopology.Build(UvMeshSnapshot.Create(vertices, indices));
            var channel = topology.Channel(UvChannel.Uv0);

            var box = UvSelectionBox.FromPoints(channel, [channel.PointOfPhysical(1), channel.PointOfPhysical(2)])!;

            Assert.That(box.Min, Is.EqualTo(new Vector2(1, 0)));
            Assert.That(box.Max, Is.EqualTo(new Vector2(1, 1)));
            Assert.That(box.CanScaleX, Is.False, "all points are on one vertical line");
            Assert.That(box.CanScaleY, Is.True);
            Assert.That(UvSelectionBox.FromPoints(channel, []), Is.Null);
            Assert.That(UvSelectionBox.FromPoints(channel, [-1, 99]), Is.Null);
        }

        [Test]
        public void Handles_AreOnlyOfferedWhenTheyMakeSense()
        {
            var flat = Box(0, 0, 2, 0);
            Assert.That(flat.IsAvailable(UvBoxHandle.Left), Is.True);
            Assert.That(flat.IsAvailable(UvBoxHandle.Top), Is.False);
            Assert.That(flat.IsAvailable(UvBoxHandle.TopLeft), Is.False);
            Assert.That(flat.IsAvailable(UvBoxHandle.Rotate), Is.True);

            var point = Box(1, 1, 1, 1);
            Assert.That(point.IsAvailable(UvBoxHandle.Rotate), Is.False);
            Assert.That(point.IsAvailable(UvBoxHandle.Inside), Is.True);
        }

        [Test]
        public void HitTest_FindsHandlesBeforeTheInside()
        {
            var view = new UvViewTransform();
            view.Resize(new Vector2(500, 500));
            view.Fit(Vector2.Zero, Vector2.One, 100);
            var box = Box(0.25f, 0.25f, 0.75f, 0.75f);

            foreach (var handle in new[] { UvBoxHandle.Rotate, UvBoxHandle.TopLeft, UvBoxHandle.Bottom, UvBoxHandle.Right })
            {
                var position = box.HandleScreenPosition(view, handle, 8, 28);
                Assert.That(box.HitTest(view, position, 7, 8, 28), Is.EqualTo(handle));
            }

            Assert.That(box.HitTest(view, view.ToScreen(box.Center), 7, 8, 28), Is.EqualTo(UvBoxHandle.Inside));
            Assert.That(box.HitTest(view, view.ToScreen(new Vector2(0.1f, 0.1f)), 7, 8, 28), Is.EqualTo(UvBoxHandle.None));
        }

        [Test]
        public void Scale_FromACornerKeepsTheOppositeCornerAndDoesNotJump()
        {
            var box = Box(1, 1, 3, 2);

            var unchanged = box.Scale(UvBoxHandle.BottomRight, new Vector2(3.1f, 2.1f), new Vector2(3.1f, 2.1f), uniform: false, fromCenter: false);
            Assert.That(unchanged.IsIdentity || (MathF.Abs(unchanged.M11 - 1) < Tolerance && MathF.Abs(unchanged.M22 - 1) < Tolerance));

            var scale = box.Scale(UvBoxHandle.BottomRight, new Vector2(3, 2), new Vector2(5, 3), uniform: false, fromCenter: false);
            AssertNear(scale.Apply(new Vector2(1, 1)), new Vector2(1, 1));
            AssertNear(scale.Apply(new Vector2(3, 2)), new Vector2(5, 3));
        }

        [Test]
        public void Scale_FromAnEdgeOnlyChangesOneAxis()
        {
            var box = Box(0, 0, 2, 2);

            var scale = box.Scale(UvBoxHandle.Top, new Vector2(1, 0), new Vector2(1, 1), uniform: false, fromCenter: false);

            AssertNear(scale.Apply(new Vector2(0.5f, 2)), new Vector2(0.5f, 2));
            AssertNear(scale.Apply(new Vector2(0.5f, 0)), new Vector2(0.5f, 1));
        }

        [Test]
        public void Scale_UniformKeepsTheAspectRatio_AndFromCenterKeepsTheCentre()
        {
            var box = Box(0, 0, 4, 2);

            var uniform = box.Scale(UvBoxHandle.BottomRight, new Vector2(4, 2), new Vector2(8, 2), uniform: true, fromCenter: false);
            Assert.That(uniform.M11, Is.EqualTo(uniform.M22).Within(Tolerance));
            Assert.That(uniform.M11, Is.EqualTo(2).Within(Tolerance));

            var centred = box.Scale(UvBoxHandle.Right, new Vector2(4, 1), new Vector2(6, 1), uniform: false, fromCenter: true);
            AssertNear(centred.Apply(box.Center), box.Center);
            AssertNear(centred.Apply(new Vector2(4, 1)), new Vector2(6, 1));
            AssertNear(centred.Apply(new Vector2(0, 1)), new Vector2(-2, 1));
        }

        [Test]
        public void Scale_DraggedAcrossTheAnchor_Flips()
        {
            var box = Box(0, 0, 2, 2);

            var flip = box.Scale(UvBoxHandle.Right, new Vector2(2, 1), new Vector2(-2, 1), uniform: false, fromCenter: false);

            AssertNear(flip.Apply(new Vector2(2, 1)), new Vector2(-2, 1));
            AssertNear(flip.Apply(new Vector2(0, 1)), new Vector2(0, 1));
        }

        [Test]
        public void Rotate_FollowsTheMouseAroundTheCentre_AndSnaps()
        {
            var box = Box(0, 0, 2, 2);

            var quarter = box.Rotate(new Vector2(1, -1), new Vector2(3, 1), snap: false);
            AssertNear(quarter.Apply(new Vector2(2, 1)), new Vector2(1, 2));

            var snapped = box.Rotate(new Vector2(3, 1), new Vector2(3, 1.15f), snap: true);
            Assert.That(snapped.IsIdentity || MathF.Abs(snapped.M11 - 1) < Tolerance, "a small turn snaps back to nothing");

            Assert.That(box.Rotate(box.Center, new Vector2(3, 1), snap: false).IsIdentity, Is.True, "a mouse on the pivot gives no angle");
        }

        [Test]
        public void Transform_RotatesSelectedPointsOnly_AndKeepsTheOtherChannel()
        {
            var (vertices, indices) = TestMeshes.Quad();
            var topology = UvTopology.Build(UvMeshSnapshot.Create(vertices, indices));
            var channel = topology.Channel(UvChannel.Uv0);
            var all = Enumerable.Range(0, channel.PointCount).ToArray();
            var box = UvSelectionBox.FromPoints(channel, all)!;

            var rotation = box.Rotate(new Vector2(0.5f, -0.5f), new Vector2(1.5f, 0.5f), false);
            var result = UvOperations.Transform(topology, UvChannel.Uv0, all.Where(p => p != channel.PointOfPhysical(0)), rotation);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(result.Vertices![0].TextureCoordinate, Is.EqualTo(vertices[0].TextureCoordinate), "point 0 was not selected");
            for (var i = 0; i < vertices.Length; i++)
                Assert.That(result.Vertices[i].TextureCoordinate1, Is.EqualTo(vertices[i].TextureCoordinate1));
            AssertNear(result.Vertices[2].TextureCoordinate, new Vector2(0, 1));
        }

        [Test]
        public void Transform_ThatIsNotFinite_IsRefused()
        {
            var (vertices, indices) = TestMeshes.Quad();
            var topology = UvTopology.Build(UvMeshSnapshot.Create(vertices, indices));

            var result = UvOperations.Transform(topology, UvChannel.Uv0, [0, 1], UvAffine.ScaleAbout(Vector2.Zero, float.NaN, 1));

            Assert.That(result.Error, Is.EqualTo(UvOperationError.InvalidValue));
        }
    }
}
