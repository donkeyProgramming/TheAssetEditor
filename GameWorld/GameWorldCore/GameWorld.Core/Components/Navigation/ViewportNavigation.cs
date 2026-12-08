using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Shared.Core.ToolCreation;

namespace GameWorld.Core.Components.Navigation
{
    public interface IViewportNavigationProvider
    {
        /// <summary>Stable identifier for the provider.</summary>
        string Id { get; }
        bool Supports(EditorId editorId);
        bool IsEnabled { get; }
        /// <summary>Creates a strategy for this viewport. Use ApplyInitialCameraState to set the opening view.</summary>
        IViewportNavigation Create(ViewportNavigationContext context);
    }

    public interface IViewportNavigation : IDisposable
    {
        void Update(in ViewportNavigationFrame frame);
        void RequestView(ViewPresetType view);
        void FrameBounds(in BoundingBox bounds);
        void Reset();

        /// <summary>Called once when a newly initialized viewport starts with this strategy active.</summary>
        void ApplyInitialCameraState() { }

        /// <summary>Stops any pending transition without changing the camera.</summary>
        void CancelTransition();
    }

    public enum ViewportPointerCaptureMode { UntilRelease, ContinuousWrap }

    [Flags]
    public enum ViewportModifiers { None = 0, Shift = 1, Control = 2, Alt = 4, Windows = 8 }

    [Flags]
    public enum ViewportButtons { None = 0, Left = 1, Right = 2, Middle = 4, XButton1 = 8, XButton2 = 16 }

    public readonly record struct ViewportButtonTransition(
        MouseButton Button, bool IsPressed, Vector2 LogicalPosition, ViewportModifiers Modifiers);

    public readonly record struct ViewportKeyTransition(Keys Key, bool IsPressed, ViewportModifiers Modifiers);

    /// <summary>Input delivered before model tools update. Pointer motion is current minus previous position in WPF
    /// logical units. A positive wheel delta means forward scroll. InputGeneration changes when a gesture is released
    /// or input is reset.</summary>
    public readonly record struct ViewportNavigationFrame(
        TimeSpan Elapsed, ViewportMetrics Metrics, Vector2 LogicalPosition, Vector2 PointerDelta,
        int WheelDelta, ViewportButtons Buttons, ViewportModifiers Modifiers, long InputGeneration,
        ReadOnlyMemory<ViewportButtonTransition> ButtonTransitions, ReadOnlyMemory<ViewportKeyTransition> KeyTransitions,
        bool IsPointerAvailable);

    public sealed class ViewportNavigationContext
    {
        internal delegate bool TryGetBounds(out BoundingBox bounds);

        private readonly Func<ViewportMetrics> _metrics;
        private readonly Func<Vector2, NavigationAxis> _hitTestAxis;
        private readonly Func<MouseButton, ViewportPointerCaptureMode, bool> _capture;
        private readonly TryGetBounds _tryGetBounds;

        internal ViewportNavigationContext(ArcBallCamera camera, Func<ViewportMetrics> metrics,
            Func<Vector2, NavigationAxis> hitTestAxis, Func<MouseButton, ViewportPointerCaptureMode, bool> capture,
            TryGetBounds tryGetBounds)
        {
            Camera = camera;
            _metrics = metrics;
            _hitTestAxis = hitTestAxis;
            _capture = capture;
            _tryGetBounds = tryGetBounds;
        }

        public ArcBallCamera Camera { get; }
        public ViewportMetrics Metrics => _metrics();
        public NavigationAxis HitTestAxis(Vector2 logicalPosition) => _hitTestAxis(logicalPosition);
        public bool TryCapturePointer(MouseButton button, ViewportPointerCaptureMode mode) => _capture(button, mode);
        public bool TryGetSelectionBounds(out BoundingBox bounds) => _tryGetBounds(out bounds);
    }
}
