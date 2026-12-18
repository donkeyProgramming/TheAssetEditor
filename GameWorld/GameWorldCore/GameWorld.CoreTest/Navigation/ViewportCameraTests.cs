using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Navigation;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Rendering;
using GameWorld.Core.WpfWindow.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Moq;
using Shared.Core.Settings;

namespace GameWorld.Core.Test.Navigation
{
    public class ViewportCameraTests
    {
        [Test]
        public void NativeCameraPreservesOpeningViewLimitsAltDragWheelAndReset()
        {
            using var camera = new ArcBallCamera(Mock.Of<IDeviceResolver>());
            var mouse = new Mock<IMouseComponent>();
            mouse.SetupProperty(value => value.MouseOwner);
            mouse.Setup(value => value.IsMouseOwner(It.IsAny<IGameComponent>())).Returns(true);
            var keyboard = new Mock<IKeyboardComponent>();
            var controller = new CameraController(camera, mouse.Object, keyboard.Object, new ViewportNavigationState());
            Assert.Multiple(() =>
            {
                Assert.That(camera.Yaw, Is.EqualTo(0.8f));
                Assert.That(camera.Pitch, Is.EqualTo(0.32f));
                Assert.That(camera.Zoom, Is.EqualTo(10));
                Assert.That(camera.CurrentProjectionType, Is.EqualTo(ProjectionType.Perspective));
            });

            mouse.Setup(value => value.DeletaScrollWheel()).Returns(-120);
            controller.Update(mouse.Object, keyboard.Object);
            Assert.That(camera.Zoom, Is.EqualTo(9.4f).Within(0.001));
            mouse.Setup(value => value.DeletaScrollWheel()).Returns(0);
            mouse.Setup(value => value.DeltaPosition()).Returns(new Vector2(4, 400));
            mouse.Setup(value => value.IsMouseButtonDown(MouseButton.Left)).Returns(true);
            keyboard.Setup(value => value.IsKeyDown(Keys.LeftAlt)).Returns(true);
            controller.Update(mouse.Object, keyboard.Object);
            Assert.Multiple(() =>
            {
                Assert.That(camera.Yaw, Is.EqualTo(0.76f).Within(0.001));
                Assert.That(camera.Pitch, Is.EqualTo(MathHelper.PiOver2 - 0.3f).Within(0.001));
                Assert.That(camera.GetCameraFrame().Right.Y, Is.EqualTo(0).Within(0.001));
            });

            mouse.Setup(value => value.IsMouseButtonDown(MouseButton.Left)).Returns(false);
            mouse.Setup(value => value.IsMouseButtonDown(MouseButton.Right)).Returns(true);
            controller.Update(mouse.Object, keyboard.Object);
            Assert.That(camera.LookAt.Y, Is.LessThan(0));
            keyboard.Setup(value => value.IsKeyDown(Keys.LeftAlt)).Returns(false);
            keyboard.Setup(value => value.IsKeyReleased(Keys.F4)).Returns(true);
            controller.Update(mouse.Object, keyboard.Object);
            Assert.That(camera.LookAt, Is.EqualTo(Vector3.Zero));
            Assert.That(camera.Zoom, Is.EqualTo(10));
        }

        // The original speeds give 9.4 for one wheel step back and 0.76 yaw for a 4 px drag; see the test above
        [TestCase(1f, false, 9.4f)]
        [TestCase(2f, false, 8.8f)]
        [TestCase(1f, true, 10.6f)]
        [TestCase(5f, true, 13f)]
        public void ZoomSpeedAndInvert_ScaleAndFlipTheWheel(float speed, bool invert, float expectedZoom)
        {
            var settings = new ApplicationSettingsService();
            settings.CurrentSettings.CameraZoomSpeed = speed;
            settings.CurrentSettings.InvertCameraZoom = invert;
            using var camera = new ArcBallCamera(Mock.Of<IDeviceResolver>());
            var mouse = new Mock<IMouseComponent>();
            mouse.Setup(value => value.DeletaScrollWheel()).Returns(-120);
            var controller = new CameraController(camera, mouse.Object, Mock.Of<IKeyboardComponent>(), new ViewportNavigationState(), settings);

            controller.Update(mouse.Object, Mock.Of<IKeyboardComponent>());

            Assert.That(camera.Zoom, Is.EqualTo(expectedZoom).Within(0.001));
        }

        // The slider stops at 5, but the settings file can be edited by hand
        [Test]
        public void AFastZoomStep_NeverReachesZero()
        {
            var settings = new ApplicationSettingsService();
            settings.CurrentSettings.CameraZoomSpeed = 10;
            using var camera = new ArcBallCamera(Mock.Of<IDeviceResolver>());
            var mouse = new Mock<IMouseComponent>();
            mouse.Setup(value => value.DeletaScrollWheel()).Returns(-250);
            var controller = new CameraController(camera, mouse.Object, Mock.Of<IKeyboardComponent>(), new ViewportNavigationState(), settings);

            controller.Update(mouse.Object, Mock.Of<IKeyboardComponent>());

            Assert.That(camera.Zoom, Is.EqualTo(1).Within(0.001));
        }

        [Test]
        public void OrbitAndPanSpeed_ScaleTheDrag()
        {
            var settings = new ApplicationSettingsService();
            settings.CurrentSettings.CameraOrbitSpeed = 2;
            settings.CurrentSettings.CameraPanSpeed = 3;
            using var camera = new ArcBallCamera(Mock.Of<IDeviceResolver>());
            using var reference = new ArcBallCamera(Mock.Of<IDeviceResolver>());
            var mouse = new Mock<IMouseComponent>();
            mouse.SetupProperty(value => value.MouseOwner);
            mouse.Setup(value => value.IsMouseOwner(It.IsAny<IGameComponent>())).Returns(true);
            mouse.Setup(value => value.DeltaPosition()).Returns(new Vector2(4, 0));
            var keyboard = new Mock<IKeyboardComponent>();
            keyboard.Setup(value => value.IsKeyDown(Keys.LeftAlt)).Returns(true);
            var controller = new CameraController(camera, mouse.Object, keyboard.Object, new ViewportNavigationState(), settings);
            var original = new CameraController(reference, mouse.Object, keyboard.Object, new ViewportNavigationState());

            mouse.Setup(value => value.IsMouseButtonDown(MouseButton.Left)).Returns(true);
            controller.Update(mouse.Object, keyboard.Object);
            Assert.That(camera.Yaw, Is.EqualTo(0.72f).Within(0.001));

            mouse.Setup(value => value.IsMouseButtonDown(MouseButton.Left)).Returns(false);
            mouse.Setup(value => value.IsMouseButtonDown(MouseButton.Right)).Returns(true);
            reference.Yaw = camera.Yaw;
            controller.Update(mouse.Object, keyboard.Object);
            original.Update(mouse.Object, keyboard.Object);
            Assert.That(camera.LookAt.Length(), Is.EqualTo(reference.LookAt.Length() * 3).Within(0.001));
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void OrbitCrossesPoleWithContinuousBasisAndExactPoleView(int direction)
        {
            using var camera = new ArcBallCamera(Mock.Of<IDeviceResolver>());
            var state = camera.CaptureNavigationState() with { LookAt = new Vector3(1, 2, 3), UseOrbitUp = true };
            var pole = direction * MathHelper.PiOver2;
            Assert.That(camera.TryApplyNavigationState(state with { Pitch = pole - 0.01f }), Is.True);
            var before = camera.GetCameraFrame();
            Assert.That(camera.TryApplyNavigationState(state with { Pitch = pole }), Is.True);
            var at = camera.GetCameraFrame();
            Assert.That(camera.TryApplyNavigationState(state with { Pitch = pole + 0.01f }), Is.True);
            var after = camera.GetCameraFrame();
            Assert.Multiple(() =>
            {
                Assert.That(Vector3.Distance(camera.Position, after.Position), Is.LessThan(0.001));
                Assert.That(Vector3.Dot(at.Forward, Vector3.Up) * direction, Is.EqualTo(1).Within(0.001));
                Assert.That(Vector3.Dot(at.Up, at.Forward), Is.EqualTo(0).Within(0.001));
                Assert.That(Vector3.Dot(before.Up, after.Up), Is.GreaterThan(0.99));
                Assert.That(Vector3.Dot(before.Right, after.Right), Is.GreaterThan(0.99));
            });
        }

        [TestCase(1f, ProjectionType.Perspective)]
        [TestCase(1.5f, ProjectionType.Perspective)]
        [TestCase(2f, ProjectionType.Perspective)]
        [TestCase(1f, ProjectionType.Orthographic)]
        [TestCase(1.5f, ProjectionType.Orthographic)]
        [TestCase(2f, ProjectionType.Orthographic)]
        public void PickRayAndFrustumMatchProjectionAtDifferentScales(float scale, ProjectionType projectionType)
        {
            using var camera = new ArcBallCamera(Mock.Of<IDeviceResolver>());
            Assert.That(camera.TryApplyNavigationState(camera.CaptureNavigationState() with
            {
                Yaw = 0, Pitch = 0, OrthoSize = 8, ProjectionType = projectionType
            }), Is.True);
            var viewport = new Viewport(0, 0, (int)(800 * scale), (int)(600 * scale));
            var metrics = new ViewportMetrics(new Vector2(800, 600), viewport);
            var inside = new Vector3(1, 0.5f, 0);
            var outside = new Vector3(-1, -0.5f, 0);
            var projection = projectionType == ProjectionType.Perspective
                ? Matrix.CreatePerspectiveFieldOfView(MathHelper.PiOver4, 4f / 3, 0.01f, 25000)
                : Matrix.CreateOrthographic(8 * (4f / 3), 8, 0.01f, 25000);
            var projected = viewport.Project(inside, projection * Matrix.CreateScale(-1, 1, 1), camera.ViewMatrix, Matrix.Identity);
            var logical = new Vector2(projected.X, projected.Y) / scale;
            var ray = camera.CreateCameraRay(logical, metrics);
            var frustum = camera.UnprojectRectangle(new Rectangle((int)logical.X - 10, (int)logical.Y - 10, 20, 20), metrics);
            Assert.Multiple(() =>
            {
                Assert.That(metrics.ToRenderPixels(logical).X, Is.EqualTo(projected.X).Within(0.001));
                Assert.That(Vector3.Cross(inside - ray.Position, ray.Direction).Length(), Is.LessThan(0.005));
                Assert.That(frustum.Contains(inside), Is.Not.EqualTo(ContainmentType.Disjoint));
                Assert.That(frustum.Contains(outside), Is.EqualTo(ContainmentType.Disjoint));
            });
        }

        [Test]
        public void OverrideBypassesStateWritesAndClearingRestoresProjectionAndView()
        {
            using var camera = new ArcBallCamera(Mock.Of<IDeviceResolver>());
            var state = camera.CaptureNavigationState() with { Zoom = 3, OrthoSize = 2, ProjectionType = ProjectionType.Orthographic };
            Assert.That(camera.TryApplyNavigationState(state), Is.True);
            var original = camera.GetCameraFrame();
            var position = new Vector3(5, 2, 9);
            camera.ViewMatrixOverride = Matrix.CreateLookAt(position, Vector3.Zero, Vector3.Up);
            camera.ProjectionMatrixOverride = Matrix.CreatePerspectiveFieldOfView(0.5f, 1, 0.1f, 300);
            Assert.Multiple(() =>
            {
                Assert.That(camera.TryApplyNavigationState(state with { Zoom = 75 }), Is.False);
                Assert.That(Vector3.Distance(camera.GetCameraFrame().Position, position), Is.LessThan(0.001));
                Assert.That(camera.ProjectionMatrix, Is.EqualTo(camera.ProjectionMatrixOverride!.Value));
            });
            camera.ViewMatrixOverride = null;
            camera.ProjectionMatrixOverride = null;
            Assert.That(camera.GetCameraFrame(), Is.EqualTo(original));
        }
    }
}
