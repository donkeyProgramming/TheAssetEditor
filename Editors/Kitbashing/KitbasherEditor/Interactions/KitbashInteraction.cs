using System.Windows;
using GameWorld.Core.Components.Gizmo;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Navigation;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Editors.KitbasherEditor.Interactions
{
    public interface IKitbashInteractionProvider
    {
        string Id { get; }
        bool IsEnabled { get; }
        IKitbashInteraction Create(KitbashInteractionContext context);
    }

    public interface IKitbashInteraction : IDisposable
    {
        bool TryHandleInput(in KitbashInputEvent input);
        bool TryBeginHandleDrag(in KitbashHandleHit hit);
        void Update(in KitbashViewportFrame frame);
        void BuildOverlay(KitbashOverlayBuilder overlay);
        void OnInterrupted(KitbashInterruption reason);
        FrameworkElement? CreateViewportWidget() => null;
    }

    public enum KitbashInputKind { KeyDown, KeyUp, PointerDown, PointerUp, Text, Paste }

    public readonly record struct KitbashInputEvent(KitbashInputKind Kind, Vector2 LogicalPosition,
        ViewportModifiers Modifiers, Keys Key = Keys.None, MouseButton? Button = null, string? Text = null);

    public readonly record struct KitbashHandleHit(GizmoAxis Axis, GizmoMode Mode, Vector3 WorldPivot,
        Vector2 LogicalPosition, ViewportModifiers Modifiers);

    public readonly record struct KitbashViewportFrame(TimeSpan Elapsed, ViewportMetrics Metrics,
        ViewportCameraFrame Camera, Vector2 LogicalPosition, Vector2 PointerDelta, ViewportModifiers Modifiers,
        bool HasViewportFocus, bool IsPointerAvailable)
    {
        /// <summary>True when LogicalPosition comes from a pointer over the viewport, even without keyboard focus.</summary>
        public bool IsPointerOverViewport { get; init; }
    }

    public enum KitbashInterruption
    {
        FocusLost, CaptureLost, ViewportHidden, SelectionChanged, MeshRemoved, Disabled, Conflict, Faulted, Disposed, NativeToolSelected
    }

    public readonly record struct KitbashTransformRequest(Vector3 WorldPivot, string HintText = "Kitbash transform");

    /// <summary>Absolute world-space TRS relative to the session's starting geometry.</summary>
    public readonly record struct KitbashTransformDelta(Vector3 Translation, Quaternion Rotation, Vector3 Scale)
    {
        public static KitbashTransformDelta Identity => new(Vector3.Zero, Quaternion.Identity, Vector3.One);
    }

    /// <summary>Complete replacement selection. Face indices are triangle offsets in the index buffer.</summary>
    public readonly record struct KitbashSelectionDraft(GeometrySelectionMode Mode,
        IReadOnlyList<Rmv2MeshNode>? Meshes = null, IReadOnlyList<int>? Indices = null,
        IReadOnlyList<MeshEdge>? Edges = null, MeshEdge? ActiveEdge = null);

    public interface IKitbashTransformSession : IDisposable
    {
        bool TryReplacePreview(in KitbashTransformDelta delta);
        bool TryCommit();
        void Cancel();
    }

    public interface IKitbashSelectionSession : IDisposable
    {
        bool TryReplacePreview(in KitbashSelectionDraft draft);
        bool TryCommit();
        void Cancel();
    }

    public static class KitbashInteractionRegistration
    {
        public static IServiceCollection AddKitbashInteractionProvider<T>(this IServiceCollection services)
            where T : class, IKitbashInteractionProvider =>
            services.AddKitbashInteractionProvider(typeof(T).FullName!, static scope => ActivatorUtilities.CreateInstance<T>(scope));

        public static IServiceCollection AddKitbashInteractionProvider(this IServiceCollection services,
            string id, Func<IServiceProvider, IKitbashInteractionProvider> factory)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(factory);
            return services.AddSingleton(new KitbashProviderRegistration(id, factory));
        }
    }

    internal sealed record KitbashProviderRegistration(string Id, Func<IServiceProvider, IKitbashInteractionProvider> Create);
}
