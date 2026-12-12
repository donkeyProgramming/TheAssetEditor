using System.Windows;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Gizmo;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Navigation;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering;
using GameWorld.Core.WpfWindow;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.Interactions
{
    public sealed partial class KitbashInteractionHost : ModelInteractionComponent
    {
        private readonly IServiceProvider _services;
        private readonly IEventHub _events;
        private readonly CommandManager _commands;
        private readonly SceneManager _scene;
        private readonly FocusSelectableObjectService _focus;
        private readonly ArcBallCamera _camera;
        private readonly ViewportGizmo _viewportGizmo;
        private readonly IGraphicsResourceCreator _resources;
        private readonly IDeviceResolver _device;
        private readonly FrameworkElement? _element;
        private readonly ILogger _logger;
        private readonly HashSet<string> _conflicts = new(StringComparer.Ordinal);
        private ProviderSlot[] _providers = [];
        private ProviderSlot? _active;
        private KitbashInteractionContext? _context;
        private IKitbashInteraction? _interaction;
        private KitbashTransformSession? _transform;
        private KitbashSelectionSession? _selectionSession;
        private PointerLease? _lease;
        private KitbashOverlayBuilder? _overlay;
        private KitbashOverlayRenderer? _renderer;
        private bool _applyingSelection;
        private bool _refreshing;
        private bool _disposed;
        private bool _inactiveViewport;
        private bool _notifyingInterruption;

        public KitbashInteractionHost(IServiceProvider services, IEventHub events, CommandManager commands,
            SceneManager scene, SelectionManager selection, FocusSelectableObjectService focus, ArcBallCamera camera,
            IMouseComponent mouse, IKeyboardComponent keyboard, IWpfGame game, IScopedLogger logger,
            GizmoComponent gizmo, ViewportGizmo viewportGizmo, RenderEngineComponent render,
            IGraphicsResourceCreator resources, IDeviceResolver device)
            : base(mouse, keyboard, gizmo, selection, render)
        {
            _services = services;
            _events = events;
            _commands = commands;
            _scene = scene;
            _focus = focus;
            _camera = camera;
            _viewportGizmo = viewportGizmo;
            _resources = resources;
            _device = device;
            _element = game.GetFocusElement();
            _logger = logger.ForContext<KitbashInteractionHost>();
        }

        internal FrameworkElement? ViewportWidget { get; private set; }
        internal event Action? WidgetChanged;
        internal string? ViewportStatusText { get; private set; }
        internal event Action? StatusChanged;
        internal bool IsInteractionActive => _interaction != null;
        internal ViewportMetrics Metrics => _camera.GetViewportMetrics();
        internal ViewportCameraFrame Camera => _camera.GetCameraFrame();
        private bool HasFocus => _element?.IsKeyboardFocused == true;
        private bool CanUsePointer => HasFocus && !_inactiveViewport && !NavigationHasPointer;

        public override void Initialize()
        {
            if (Isinitialized)
                return;
            base.Initialize();

            _providers = _services.GetServices<KitbashProviderRegistration>().Select(registration => new ProviderSlot(registration)).ToArray();
            if (_providers.Length == 0)
                return;

            ConnectToViewport();
            _events.Register<SceneObjectRemovedEvent>(this, OnMeshRemoved);
            if (_element != null)
            {
                _element.LostKeyboardFocus += OnFocusLost;
                _element.IsVisibleChanged += OnVisibilityChanged;
                _element.Unloaded += OnUnloaded;
                _element.Loaded += OnLoaded;
                if (_element is D3D11Host viewport)
                    viewport.Deactivated += OnDeactivated;
            }
            RefreshProvider();
        }

        private void RefreshProvider()
        {
            if (_disposed || _refreshing || _providers.Length == 0)
                return;

            _refreshing = true;
            try
            {
                var enabled = new List<ProviderSlot>();
                foreach (var slot in _providers)
                {
                    if (slot.Faulted)
                        continue;
                    if (slot.Provider == null && !Guard(slot, "constructor", () =>
                        slot.Provider = slot.Registration.Create(_services) ?? throw new InvalidOperationException("Missing provider.")))
                        continue;
                    if (!slot.IdRead && !Guard(slot, nameof(IKitbashInteractionProvider.Id), () =>
                        {
                            slot.Id = slot.Provider!.Id;
                            slot.IdRead = true;
                        }))
                        continue;

                    var isEnabled = false;
                    if (Guard(slot, nameof(IKitbashInteractionProvider.IsEnabled), () => isEnabled = slot.Provider!.IsEnabled) && isEnabled)
                        enabled.Add(slot);
                }

                if (enabled.Count > 1)
                {
                    var ids = enabled.Select(slot => slot.DisplayId).Order(StringComparer.Ordinal).ToArray();
                    if (_conflicts.Add(string.Concat(ids.Select(id => id.Length + ":" + id))))
                        _logger.Warning("Multiple Kitbash interaction providers for {EditorId}: {ProviderIds}",
                            KitbasherPlugin.KitbashEditor.Value, string.Join(", ", ids));
                    Detach(KitbashInterruption.Conflict);
                    return;
                }

                var candidate = enabled.SingleOrDefault();
                if (ReferenceEquals(candidate, _active))
                    return;
                Detach(KitbashInterruption.Disabled);
                if (candidate == null)
                    return;

                _active = candidate;
                var context = _context = new KitbashInteractionContext(this);
                if (!Guard(candidate, nameof(IKitbashInteractionProvider.Create), () =>
                    _interaction = candidate.Provider!.Create(context) ?? throw new InvalidOperationException("Missing interaction.")))
                    return;

                if (!Guard(candidate, "input", () => StartRoutingInput(OnKey, OnText)))
                    return;

                Guard(candidate, nameof(IKitbashInteraction.CreateViewportWidget), () =>
                {
                    var widget = _interaction!.CreateViewportWidget();
                    if (widget?.Parent != null)
                        throw new InvalidOperationException("The viewport widget is already attached.");
                    SetWidget(widget);
                });
            }
            finally { _refreshing = false; }
        }

        private bool Guard(ProviderSlot slot, string operation, Action action)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception ex)
            {
                slot.Faulted = true;
                _logger.Error(ex, "Kitbash interaction provider {ProviderId} failed for {EditorId} during {Operation}",
                    slot.DisplayId, KitbasherPlugin.KitbashEditor.Value, operation);
                if (ReferenceEquals(slot, _active))
                    Detach(KitbashInterruption.Faulted);
                return false;
            }
        }

        private bool Invoke(string operation, Action<IKitbashInteraction> action) =>
            _active is { } slot && _interaction is { } interaction && Guard(slot, operation, () => action(interaction));

        private void Detach(KitbashInterruption reason)
        {
            if (_active is not { } slot)
                return;
            var interaction = _interaction;
            _interaction = null;
            _context = null;
            _active = null;
            StopRoutingInput();

            CleanupSafely();
            SetWidget(null);
            if (Selection.GetState() is EdgeSelectionState edge)
                ApplySelection(edge);

            if (interaction != null)
            {
                if (reason != KitbashInterruption.Faulted || !_notifyingInterruption)
                    Guard(slot, nameof(IKitbashInteraction.OnInterrupted), () => interaction.OnInterrupted(reason));
                Guard(slot, nameof(IDisposable.Dispose), interaction.Dispose);
            }
        }

        private void SetWidget(FrameworkElement? widget)
        {
            if (!ReferenceEquals(ViewportWidget, widget))
            {
                ViewportWidget = widget;
                WidgetChanged?.Invoke();
            }
        }

        internal void SetViewportStatus(KitbashInteractionContext context, string? text)
        {
            if (IsCurrent(context))
                SetStatus(string.IsNullOrWhiteSpace(text) ? null : text);
        }

        private void SetStatus(string? text)
        {
            if (ViewportStatusText == text)
                return;
            ViewportStatusText = text;
            StatusChanged?.Invoke();
        }

        internal bool IsNativeGizmoSuppressed(KitbashInteractionContext context) =>
            ReferenceEquals(_context, context) && GizmoSuppressed;

        internal void SetNativeGizmoSuppressed(KitbashInteractionContext context, bool suppressed)
        {
            if (IsCurrent(context))
                GizmoSuppressed = suppressed;
        }

        internal void NativeToolSelected()
        {
            RefreshProvider();
            if (_interaction == null)
                return;
            GizmoSuppressed = false;
            Interrupt(KitbashInterruption.NativeToolSelected);
        }

        internal bool SuppressNativeToolHotkeys()
        {
            RefreshProvider();
            return IsInteractionActive;
        }

        private void Cleanup(bool abandonSelection = false)
        {
            _overlay = null;
            SetStatus(null);
            _edgeStart = null;
            try
            {
                _transform?.Cancel();
            }
            finally
            {
                try
                {
                    if (abandonSelection)
                        _selectionSession?.Abandon();
                    else
                        _selectionSession?.Cancel();
                }
                finally { _lease?.Dispose(); }
            }
        }

        private void CleanupSafely(bool abandonSelection = false)
        {
            try { Cleanup(abandonSelection); }
            catch (Exception ex)
            {
                _logger.Error(ex, "Kitbash model preview cleanup failed for {EditorId}", KitbasherPlugin.KitbashEditor.Value);
            }
        }

        internal void Interrupt(KitbashInterruption reason, bool abandonSelection = false)
        {
            if (_notifyingInterruption)
                return;
            _notifyingInterruption = true;
            try
            {
                CleanupSafely(abandonSelection);
                Invoke(nameof(IKitbashInteraction.OnInterrupted), interaction => interaction.OnInterrupted(reason));
            }
            finally { _notifyingInterruption = false; }
        }

        private void OnFocusLost(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e) =>
            Interrupt(KitbashInterruption.FocusLost);

        protected override void OnCaptureLost()
        {
            if (HasFocus && !_inactiveViewport)
                Interrupt(KitbashInterruption.CaptureLost);
        }

        private void OnVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            _inactiveViewport = e.NewValue is false;
            if (_inactiveViewport)
                Interrupt(KitbashInterruption.ViewportHidden);
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (!_inactiveViewport)
                Interrupt(KitbashInterruption.ViewportHidden);
            _inactiveViewport = true;
        }

        private void OnLoaded(object sender, RoutedEventArgs e) => _inactiveViewport = _element?.IsVisible == false;
        private void OnDeactivated(object? sender, EventArgs e) => Interrupt(KitbashInterruption.FocusLost);

        protected override void OnSelectionChanged()
        {
            if (!_applyingSelection && (_transform != null || _selectionSession != null || _lease != null || _edgeStart != null))
                Interrupt(KitbashInterruption.SelectionChanged, abandonSelection: true);
        }

        private void OnMeshRemoved(SceneObjectRemovedEvent e)
        {
            if (_transform?.IsValid == false || _selectionSession != null || _lease != null)
                Interrupt(KitbashInterruption.MeshRemoved);
            if (Selection.GetState() is EdgeSelectionState edge && !IsAttached(edge.RenderObject))
                ApplySelection(new ObjectSelectionState());
        }

        public override void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            Detach(KitbashInterruption.Disposed);
            if (_providers.Length != 0)
            {
                _events.UnRegister(this);
                if (_element != null)
                {
                    _element.LostKeyboardFocus -= OnFocusLost;
                    _element.IsVisibleChanged -= OnVisibilityChanged;
                    _element.Unloaded -= OnUnloaded;
                    _element.Loaded -= OnLoaded;
                    if (_element is D3D11Host viewport)
                        viewport.Deactivated -= OnDeactivated;
                }
            }
            base.Dispose();
            _renderer?.Dispose();
        }

        private sealed class ProviderSlot(KitbashProviderRegistration registration)
        {
            internal KitbashProviderRegistration Registration { get; } = registration;
            internal IKitbashInteractionProvider? Provider { get; set; }
            internal bool IdRead { get; set; }
            internal string? Id { get; set; }
            internal bool Faulted { get; set; }
            internal string DisplayId => string.IsNullOrWhiteSpace(Id) ? Registration.Id : Id;
        }
    }
}
