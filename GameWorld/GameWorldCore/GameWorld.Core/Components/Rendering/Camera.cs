using GameWorld.Core.Components.Input;
using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameWorld.Core.Components.Rendering
{
    public enum ProjectionType
    {
        Perspective,
        Orthographic
    }

    public class ArcBallCamera : BaseComponent, IDisposable
    {
        static readonly float s_minPitch = -MathHelper.PiOver2 + 0.3f;
        static readonly float s_maxPitch = MathHelper.PiOver2 - 0.3f;
        const float MinZoom = 0.01f;

        private IDeviceResolver? _deviceResolver;
        private readonly IMouseComponent? _mouse;
        private Matrix _viewMatrix;
        private Matrix _projectionMatrix;
        private Vector3 _position;
        private bool _viewMatrixDirty = true;
        private bool _projectionMatrixDirty = true;
        private int _lastViewportWidth;
        private int _lastViewportHeight;
        private bool _useOrbitUp;

        public ArcBallCamera(IDeviceResolver deviceResolverComponent, IMouseComponent? mouse = null)
        {
            _deviceResolver = deviceResolverComponent;
            _mouse = mouse;
            UpdateOrder = (int)ComponentUpdateOrderEnum.Camera;
        }

        internal long Revision { get; private set; }
        internal bool HasMatrixOverride => ViewMatrixOverride.HasValue || ProjectionMatrixOverride.HasValue;

        public ProjectionType CurrentProjectionType
        {
            get => field;
            set { field = value; SetDirtyProjectionMatrix(); }
        }

        public float OrthoSize
        {
            get => field;
            set { field = Math.Max(0.1f, value); SetDirtyProjectionMatrix(); }
        } = 0.1f;

        public float Pitch
        {
            get => field;
            set
            {
                field = _useOrbitUp ? MathHelper.WrapAngle(value) : MathHelper.Clamp(value, s_minPitch, s_maxPitch);
                InvalidateView();
            }
        } = 0.32f;

        public float Yaw
        {
            get => field;
            set { field = value; InvalidateView(); }
        } = 0.8f;

        public float Zoom
        {
            get => field;
            set { field = Math.Max(MinZoom, value); InvalidateView(); }
        } = 10;

        public Vector3 Position
        {
            get
            {
                if (ViewMatrixOverride is { } view)
                    return Matrix.Invert(view).Translation;
                if (_viewMatrixDirty)
                    ReCreateViewMatrix();
                return _position;
            }
            set { _position = value; InvalidateView(); }
        }

        public Vector3 LookAt
        {
            get => field;
            set { field = value; InvalidateView(); }
        }

        /// <summary>Replaces the displayed view while preserving the underlying orbit state.</summary>
        public Matrix? ViewMatrixOverride
        {
            get => field;
            set { if (field != value) { field = value; Revision++; } }
        }

        /// <summary>Replaces the displayed projection while preserving the underlying orbit state.</summary>
        public Matrix? ProjectionMatrixOverride
        {
            get => field;
            set { if (field != value) { field = value; Revision++; } }
        }

        public Matrix ViewMatrix
        {
            get
            {
                if (ViewMatrixOverride is { } view)
                    return view;
                if (_viewMatrixDirty)
                    ReCreateViewMatrix();
                return _viewMatrix;
            }
        }

        public Matrix ProjectionMatrix
        {
            get
            {
                if (ProjectionMatrixOverride is { } projection)
                    return projection;
                var viewport = GetRenderViewport();
                if (_projectionMatrixDirty || viewport.Width != _lastViewportWidth || viewport.Height != _lastViewportHeight)
                {
                    _lastViewportWidth = viewport.Width;
                    _lastViewportHeight = viewport.Height;
                    _projectionMatrix = CreateProjection((float)viewport.Width / viewport.Height);
                    _projectionMatrixDirty = false;
                }
                return _projectionMatrix;
            }
        }

        public void SetDirtyProjectionMatrix()
        {
            _projectionMatrixDirty = true;
            Revision++;
        }

        public ViewportCameraState CaptureNavigationState() =>
            new(LookAt, Yaw, Pitch, Zoom, OrthoSize, CurrentProjectionType, _useOrbitUp);

        /// <summary>Applies an orbit state atomically. Active matrix overrides take precedence.</summary>
        public bool TryApplyNavigationState(in ViewportCameraState state)
        {
            if (HasMatrixOverride || !float.IsFinite(state.Yaw) || !float.IsFinite(state.Pitch) ||
                !float.IsFinite(state.Zoom) || !float.IsFinite(state.OrthoSize) ||
                !float.IsFinite(state.LookAt.X) || !float.IsFinite(state.LookAt.Y) || !float.IsFinite(state.LookAt.Z) ||
                !Enum.IsDefined(state.ProjectionType))
                return false;

            RestoreNavigationState(state);
            return true;
        }

        internal void RestoreNavigationState(in ViewportCameraState state)
        {
            _useOrbitUp = state.UseOrbitUp;
            LookAt = state.LookAt;
            Yaw = state.Yaw;
            Pitch = state.Pitch;
            Zoom = state.Zoom;
            OrthoSize = state.OrthoSize;
            CurrentProjectionType = state.ProjectionType;
        }

        internal void UseNativeOrbit()
        {
            if (!_useOrbitUp)
                return;

            // Fold the orbit direction to the equivalent world-up orientation before native clamping.
            if (Pitch > MathHelper.PiOver2 || Pitch < -MathHelper.PiOver2)
            {
                Yaw += MathHelper.Pi;
                Pitch = MathF.CopySign(MathHelper.Pi - MathF.Abs(Pitch), Pitch);
            }
            _useOrbitUp = false;
            var pitch = Pitch;
            Pitch = pitch;
        }

        public ViewportCameraFrame GetCameraFrame()
        {
            var view = ViewMatrix;
            var world = Matrix.Invert(view);
            return new ViewportCameraFrame(world.Translation, Vector3.Normalize(world.Forward),
                Vector3.Normalize(world.Right), Vector3.Normalize(world.Up), view, ProjectionMatrix);
        }

        public ViewportMetrics GetViewportMetrics()
        {
            var viewport = GetRenderViewport();
            var size = _mouse?.GetScreenSize() ?? Vector2.Zero;
            var metrics = new ViewportMetrics(size, viewport);
            return metrics.IsValid ? metrics : new ViewportMetrics(new Vector2(viewport.Width, viewport.Height), viewport);
        }

        internal ViewportMetrics GetViewportMetrics(Vector2 logicalSize) => new(logicalSize, GetRenderViewport());

        private Viewport GetRenderViewport()
        {
            var viewport = _deviceResolver?.Device?.Viewport ?? default;
            return viewport.Width > 0 && viewport.Height > 0 ? viewport : new Viewport(0, 0, 1, 1);
        }

        public void MoveCameraRight(float amount)
        {
            var right = Vector3.Cross(LookAt - Position, Vector3.Up);
            if (right.LengthSquared() < 1e-10f)
                right = Vector3.TransformNormal(Vector3.Right, Matrix.CreateRotationY(Yaw));
            LookAt += Vector3.Normalize(right) * amount;
        }

        public void MoveCameraUp(float amount) => LookAt += Vector3.Up * amount;

        private Matrix CreateProjection(float aspectRatio)
        {
            var projection = CurrentProjectionType == ProjectionType.Perspective
                ? Matrix.CreatePerspectiveFieldOfView(MathHelper.PiOver4, aspectRatio, 0.01f, 25000f)
                : Matrix.CreateOrthographic(OrthoSize * aspectRatio, OrthoSize, 0.01f, 25000f);
            return projection * Matrix.CreateScale(-1, 1, 1);
        }

        private void InvalidateView()
        {
            _viewMatrixDirty = true;
            Revision++;
        }

        private void ReCreateViewMatrix()
        {
            var rotation = Matrix.CreateFromYawPitchRoll(Yaw, Pitch, 0);
            var backward = Vector3.TransformNormal(Vector3.Backward, rotation);
            var up = _useOrbitUp ? Vector3.TransformNormal(Vector3.Up, rotation) : Vector3.Up;
            _position = LookAt + backward * Zoom;
            _viewMatrix = Matrix.CreateLookAt(_position, LookAt, up);
            _viewMatrixDirty = false;
        }

        public Ray CreateCameraRay(Vector2 mouseLocation) => CreateCameraRay(mouseLocation, GetViewportMetrics());

        public Ray CreateCameraRay(Vector2 logicalPosition, in ViewportMetrics metrics)
        {
            var viewport = metrics.IsValid ? metrics.RenderViewport : GetRenderViewport();
            var position = metrics.ToRenderPixels(logicalPosition);
            var projection = ProjectionMatrixOverride ?? CreateProjection((float)viewport.Width / viewport.Height);
            var near = viewport.Unproject(new Vector3(position, 0), projection, ViewMatrix, Matrix.Identity);
            var far = viewport.Unproject(new Vector3(position, 1), projection, ViewMatrix, Matrix.Identity);
            return new Ray(near, Vector3.Normalize(far - near));
        }

        public BoundingFrustum UnprojectRectangle(Rectangle source) => UnprojectRectangle(source, GetViewportMetrics());

        public BoundingFrustum UnprojectRectangle(Rectangle source, in ViewportMetrics metrics)
        {
            var viewport = metrics.IsValid ? metrics.RenderViewport : GetRenderViewport();
            var logicalSize = metrics.IsValid ? metrics.LogicalSize : new Vector2(viewport.Width, viewport.Height);
            var centerX = (source.X + source.Width * 0.5f) / logicalSize.X * 2 - 1;
            var centerY = 1 - (source.Y + source.Height * 0.5f) / logicalSize.Y * 2;
            var crop = Matrix.CreateScale(logicalSize.X / Math.Max(1, source.Width), logicalSize.Y / Math.Max(1, source.Height), 1);
            crop.M41 = -centerX * crop.M11;
            crop.M42 = -centerY * crop.M22;
            var projection = ProjectionMatrixOverride ?? CreateProjection((float)viewport.Width / viewport.Height);
            return new BoundingFrustum(ViewMatrix * projection * crop);
        }

        public void Dispose() => _deviceResolver = null;
    }
}
