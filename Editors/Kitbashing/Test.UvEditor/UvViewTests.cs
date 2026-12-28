using Editors.KitbasherEditor.UvEditor.Topology;
using Editors.KitbasherEditor.UvEditor.Viewing;
using Microsoft.Xna.Framework;

namespace Test.UvEditor
{
    [TestFixture]
    public class UvViewTests
    {
        private static UvViewTransform View(float zoom = 100)
        {
            var view = new UvViewTransform();
            view.Resize(new Vector2(500, 400));
            view.Pan(new Vector2(50, 20) - view.Origin);
            view.ZoomAt(Vector2.Zero, zoom / view.Zoom);
            return view;
        }

        private static UvTopology Quad()
        {
            var (vertices, indices) = TestMeshes.Quad();
            return UvTopology.Build(UvMeshSnapshot.Create(vertices, indices));
        }

        [Test]
        public void ToScreenAndToUv_AreInverse()
        {
            var view = View(250);
            var uv = new Vector2(0.3f, 0.7f);

            var back = view.ToUv(view.ToScreen(uv));

            Assert.That(back.X, Is.EqualTo(uv.X).Within(1e-5));
            Assert.That(back.Y, Is.EqualTo(uv.Y).Within(1e-5));
        }

        [Test]
        public void ZoomAt_KeepsTheUvUnderTheCursorFixed()
        {
            var view = View(100);
            var cursor = new Vector2(200, 150);
            var before = view.ToUv(cursor);

            view.ZoomAt(cursor, 3f);

            var after = view.ToUv(cursor);
            Assert.That(after.X, Is.EqualTo(before.X).Within(1e-4));
            Assert.That(after.Y, Is.EqualTo(before.Y).Within(1e-4));
            Assert.That(view.Zoom, Is.EqualTo(300f).Within(1e-3));
        }

        [Test]
        public void ZoomAt_ClampsAndIgnoresInvalidFactors()
        {
            var view = View(100);

            view.ZoomAt(Vector2.Zero, 1e12f);
            Assert.That(view.Zoom, Is.EqualTo(UvViewTransform.MaxZoom));

            view.ZoomAt(Vector2.Zero, 1e-12f);
            Assert.That(view.Zoom, Is.EqualTo(UvViewTransform.MinZoom));

            var zoom = view.Zoom;
            view.ZoomAt(Vector2.Zero, 0);
            view.ZoomAt(Vector2.Zero, float.NaN);
            Assert.That(view.Zoom, Is.EqualTo(zoom));
        }

        [Test]
        public void Pan_MovesTheOrigin()
        {
            var view = View(100);
            var before = view.ToScreen(Vector2.One);

            view.Pan(new Vector2(10, -5));

            Assert.That(view.ToScreen(Vector2.One), Is.EqualTo(before + new Vector2(10, -5)));
        }

        [Test]
        public void FitUnitSquare_CentresTheSquareAndFitsTheShortSide()
        {
            var view = new UvViewTransform();
            view.Resize(new Vector2(500, 400));

            view.FitUnitSquare();

            Assert.That(view.Zoom, Is.EqualTo(400 - 48).Within(1e-3));
            var centre = view.ToScreen(new Vector2(0.5f));
            Assert.That(centre.X, Is.EqualTo(250).Within(1e-3));
            Assert.That(centre.Y, Is.EqualTo(200).Within(1e-3));
        }

        [Test]
        public void FitContent_WithPointsInsideTheUnitSquare_FitsTheUnitSquare()
        {
            var view = new UvViewTransform();
            view.Resize(new Vector2(500, 400));

            view.FitContent([new Vector2(0.2f, 0.3f), new Vector2(0.9f, 0.8f)]);

            Assert.That(view.Zoom, Is.EqualTo(400 - 48).Within(1e-3));
        }

        [Test]
        public void FitContent_WithPointsOutsideTheUnitSquare_ShowsThemAsTheyAre()
        {
            var view = new UvViewTransform();
            view.Resize(new Vector2(500, 400));
            var points = new[] { new Vector2(-1, 0.5f), new Vector2(3, 2.5f), new Vector2(float.NaN, 100) };

            view.FitContent(points);

            foreach (var point in points.Take(2))
            {
                var screen = view.ToScreen(point);
                Assert.That(screen.X, Is.InRange(0f, 500f));
                Assert.That(screen.Y, Is.InRange(0f, 400f));
            }

            Assert.That(view.Zoom, Is.EqualTo(MathF.Min((500 - 48) / 4f, (400 - 48) / 2.5f)).Within(1e-3), "the non finite point is ignored");
        }

        [Test]
        public void Fit_DoesNothingWithoutViewSize()
        {
            var view = new UvViewTransform();
            var zoom = view.Zoom;

            view.FitUnitSquare();

            Assert.That(view.Zoom, Is.EqualTo(zoom));
        }

        [Test]
        public void PointAt_ReturnsTheClosestPointWithinTheRadius()
        {
            var view = View(100);
            var channel = Quad().Channel(UvChannel.Uv0);
            var onPoint2 = view.ToScreen(new Vector2(1, 1));

            Assert.That(UvHitTest.PointAt(channel, view, onPoint2 + new Vector2(3, 3), 8), Is.EqualTo(channel.PointOfPhysical(2)));
            Assert.That(UvHitTest.PointAt(channel, view, onPoint2 + new Vector2(20, 0), 8), Is.EqualTo(-1));
        }

        [Test]
        public void PointsInRect_AcceptsCornersInAnyOrder()
        {
            var view = View(100);
            var channel = Quad().Channel(UvChannel.Uv0);
            var a = view.ToScreen(new Vector2(-0.1f, -0.1f));
            var b = view.ToScreen(new Vector2(1.1f, 0.5f));

            var forward = UvHitTest.PointsInRect(channel, view, a, b);
            var backward = UvHitTest.PointsInRect(channel, view, b, a);

            Assert.That(forward, Is.EqualTo(new[] { channel.PointOfPhysical(0), channel.PointOfPhysical(1) }.Order()));
            Assert.That(backward, Is.EqualTo(forward));
        }

        [Test]
        public void Edges_OfAQuad_AreFiveAndNoneIsASeam()
        {
            var edges = UvEdges.Build(Quad(), UvChannel.Uv0);

            Assert.That(edges, Has.Count.EqualTo(5));
            Assert.That(edges.Any(x => x.IsSeam), Is.False);
        }

        [Test]
        public void Edges_OfACubeWithSeparateIslands_MarkTheSharedCubeEdgesAsSeams()
        {
            var (vertices, indices) = TestMeshes.Cube(separateIslands: true);
            var topology = UvTopology.Build(UvMeshSnapshot.Create(vertices, indices));

            var edges = UvEdges.Build(topology, UvChannel.Uv0);

            // 12 cube edges are shared by two faces that have their own island, each gives two UV edges. 6 diagonals are not shared with anything.
            var seams = edges.Where(x => x.IsSeam).ToList();
            Assert.That(seams, Has.Count.EqualTo(24));
            Assert.That(edges.Count(x => !x.IsSeam), Is.EqualTo(6));
        }
    }
}
