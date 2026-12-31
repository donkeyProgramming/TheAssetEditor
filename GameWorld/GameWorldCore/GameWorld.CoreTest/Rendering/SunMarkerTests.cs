using GameWorld.Core.Components.Navigation;
using GameWorld.Core.Rendering;
using GameWorld.Core.Vfx;
using Microsoft.Xna.Framework;

namespace GameWorld.Core.Test.Rendering
{
    internal class SunMarkerTests
    {
        static CommonShaderParameters Scene(float yaw, float pitch, float lightX, float lightY)
        {
            var camera = Vector3.Transform(Vector3.Backward * 5, Matrix.CreateFromYawPitchRoll(yaw, pitch, 0));
            var view = Matrix.CreateLookAt(camera, Vector3.Zero, Vector3.Up);
            // ArcBallCamera's projection mirrors x
            var projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.PiOver4, 1, 0.01f, 100) * Matrix.CreateScale(-1, 1, 1);
            return new CommonShaderParameters(view, projection, camera, Vector3.Zero, 0, lightX, lightY, 1, [], Vector3.One);
        }

        static Vector2 OnScreen(CommonShaderParameters p, Vector3 point)
        {
            var clip = Vector4.Transform(new Vector4(point, 1), p.View * p.Projection);
            return new Vector2(clip.X / clip.W, -clip.Y / clip.W);
        }

        [TestCase(0.8f, 0.32f, 0f, 0f)]
        [TestCase(0.8f, 0.32f, 0f, 1.2f)]
        [TestCase(-2f, -0.5f, 0.7f, 2.5f)]
        [TestCase(3f, 0.9f, -1f, 0.4f)]
        public void SunMarker_PointsWhereTheLightComesFromOnScreen(float yaw, float pitch, float lightX, float lightY)
        {
            var p = Scene(yaw, pitch, lightX, lightY);
            var onScreen = OnScreen(p, ParticleRenderItem.Sun(p).ToSun * 0.01f) - OnScreen(p, Vector3.Zero);
            var (marker, _) = ViewportGizmo.SunMarker(p, Vector2.Zero, 35);
            Assert.That(Vector2.Dot(Vector2.Normalize(marker), Vector2.Normalize(onScreen)), Is.GreaterThan(0.999));
        }

        [TestCase(0f, true)]
        [TestCase(MathHelper.Pi, false)]
        public void SunMarker_SaysWhetherTheLightIsOnTheCamerasSide(float lightY, bool towardCamera)
        {
            Assert.That(ViewportGizmo.SunMarker(Scene(0, 0, 0, lightY), Vector2.Zero, 35).TowardCamera, Is.EqualTo(towardCamera));
        }
    }
}
