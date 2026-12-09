using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Shared.Core.ErrorHandling;
using Shared.Core.ToolCreation;

namespace GameWorld.Core.Components.Navigation
{
    internal sealed class ViewportNavigationHost : BaseComponent, IScopeOwnerAware, IDisposable
    {
        private readonly IServiceProvider _services;
        private readonly IEditorDatabase _editors;
        private readonly ILogger _logger;
        private readonly HashSet<IViewportNavigationProvider> _faultedProviders = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<Keys> _keysAwaitingRepress = [];
        private readonly HashSet<Keys> _nativeKeysBlockedThisFrame = [];
        private Type? _ownerType;
        private IViewportNavigationProvider[] _providers = [];
        private EditorId? _editorId;
        private ArcBallCamera? _camera;
        private IMouseComponent? _mouse;
        private IKeyboardComponent? _keyboard;
        private ViewportSelector? _selector;
        private ViewportGizmo? _gizmo;
        private FocusSelectableObjectService? _focus;
        private CameraController? _nativeController;
        private IViewportNavigationProvider? _provider;
        private IViewportNavigation? _navigation;
        private bool _allowCapture;
        private bool _primaryPressOnly;
        private bool _axisPressClaimed;
        private bool _skipInput;
        private bool _conflictLogged;
        private long _cameraRevision;
        private long _inputGeneration;
        private bool _disposed;

        public ViewportNavigationHost(IServiceProvider services, IEditorDatabase editors, IScopedLogger scopedLogger)
        {
            _services = services;
            _editors = editors;
            _logger = scopedLogger.ForContext<ViewportNavigationHost>();
            UpdateOrder = (int)ComponentUpdateOrderEnum.Navigation;
        }

        public bool IsExternalActive => _navigation != null;

        public void SetScopeOwner(Type ownerType) => _ownerType = ownerType;

        public override void Initialize()
        {
            if (Isinitialized)
                return;

            _editorId = _editors.GetEditorInfos().Find(info => info.ViewModel == _ownerType)?.Id;
            _providers = _services.GetServices<IViewportNavigationProvider>().ToArray();
            _camera = _services.GetRequiredService<ArcBallCamera>();
            _mouse = _services.GetRequiredService<IMouseComponent>();
            _keyboard = _services.GetRequiredService<IKeyboardComponent>();
            _selector = _services.GetRequiredService<ViewportSelector>();
            _gizmo = _services.GetRequiredService<ViewportGizmo>();
            _focus = _services.GetRequiredService<FocusSelectableObjectService>();
            _nativeController = _services.GetRequiredService<CameraController>();
            _selector.NavigationHost = this;
            _focus.NavigationHost = this;
            _nativeController.NavigationHost = this;

            base.Initialize();
            RefreshProvider(initializing: true);
        }

        public override void Update(GameTime gameTime)
        {
            if (_disposed || _camera == null)
                return;

            RefreshProvider();
            var switched = _skipInput;
            _skipInput = false;
            var mouse = _mouse as MouseComponent;
            var keyboard = _keyboard as KeyboardComponent;
            var keyEdges = FilterKeys(keyboard?.Transitions ?? [], switched);
            if (_navigation == null || mouse?.NavigationBlocked == true || !ObserveExternalChanges())
                return;
            var navigation = _navigation;
            var provider = _provider!;

            var metrics = Metrics();
            var buttons = mouse?.AvailableNavigationButtons ?? ViewportButtons.None;
            var edges = mouse?.AvailableNavigationTransitions ?? [];
            var primaryPress = Array.FindIndex(edges, edge => edge.Button == MouseButton.Left && edge.IsPressed);
            var axisPress = primaryPress >= 0 && _gizmo!.HitTestAxis(edges[primaryPress].LogicalPosition) != NavigationAxis.None;
            var primaryPressOnly = primaryPress >= 0 && !axisPress && mouse?.IsNavigationCaptured != true;
            var pointerAvailable = metrics.IsValid && _mouse!.MouseOwner == null;
            if (primaryPressOnly)
            {
                // Let the primary press start a model gesture without also starting a wheel or middle gesture.
                edges = edges.Where(edge => edge.Button == MouseButton.Left).ToArray();
                buttons &= ViewportButtons.Left;
            }
            var position = _mouse!.Position();
            var frame = new ViewportNavigationFrame(gameTime.ElapsedGameTime, metrics, position,
                pointerAvailable && !switched ? mouse?.NavigationDelta ?? Vector2.Zero : Vector2.Zero,
                pointerAvailable && !switched && !primaryPressOnly ? mouse?.NavigationWheel ?? 0 : 0,
                pointerAvailable ? buttons : ViewportButtons.None,
                keyboard?.Modifiers ?? ViewportModifiers.None, mouse?.InputGeneration ?? 0,
                pointerAvailable ? edges : [], keyEdges.Where(edge => edge.Key != Keys.F4).ToArray(), pointerAvailable);

            _allowCapture = pointerAvailable && !switched;
            _primaryPressOnly = primaryPressOnly;
            try
            {
                var beforeUpdate = CaptureCamera();
                try
                {
                    navigation.Update(frame);
                }
                catch (Exception ex)
                {
                    FailProvider(provider, nameof(IViewportNavigation.Update), ex, beforeUpdate);
                    return;
                }

                _cameraRevision = _camera.Revision;
                if (keyEdges.Any(edge => edge.Key == Keys.F4 && !edge.IsPressed && edge.Modifiers == ViewportModifiers.None) &&
                    !TryReset())
                    return;

                // Axis presses are viewport UI, so they must not become geometry clicks even if the strategy
                // has no preset bound to the hit. Keep suppression through that button's release frame.
                if (pointerAvailable && axisPress)
                    _axisPressClaimed = true;
                if (_axisPressClaimed)
                {
                    mouse?.SuppressNavigationButton(MouseButton.Left);
                    if ((buttons & ViewportButtons.Left) == 0)
                        _axisPressClaimed = false;
                }
                if (mouse?.IsNavigationCaptured == true)
                {
                    foreach (var edge in edges)
                        if (edge.IsPressed)
                            mouse.SuppressNavigationButton(edge.Button);
                }
            }
            finally
            {
                _allowCapture = false;
                _primaryPressOnly = false;
                mouse?.FinishNavigationFrame();
                _inputGeneration = mouse?.InputGeneration ?? 0;
            }
        }

        private ViewportKeyTransition[] FilterKeys(ViewportKeyTransition[] edges, bool switched)
        {
            _nativeKeysBlockedThisFrame.Clear();
            if (switched)
            {
                foreach (var edge in edges)
                    _nativeKeysBlockedThisFrame.Add(edge.Key);
                return [];
            }
            if (_keysAwaitingRepress.Count == 0)
                return edges;
            var accepted = new List<ViewportKeyTransition>(edges.Length);
            foreach (var edge in edges)
            {
                if (!_keysAwaitingRepress.Remove(edge.Key) || edge.IsPressed)
                    accepted.Add(edge);
                else
                    _nativeKeysBlockedThisFrame.Add(edge.Key);
            }
            return accepted.ToArray();
        }

        internal bool AllowsNativeKey(Keys key) => !_keysAwaitingRepress.Contains(key) && !_nativeKeysBlockedThisFrame.Contains(key);

        private void RefreshProvider(bool initializing = false)
        {
            if (_camera == null || _disposed)
                return;

            IViewportNavigationProvider? eligible = null;
            List<IViewportNavigationProvider>? conflicts = null;
            if (!_camera.HasMatrixOverride && _editorId is { } editor)
            {
                foreach (var provider in _providers)
                {
                    if (_faultedProviders.Contains(provider) || !MatchesEditor(provider, editor))
                        continue;
                    if (eligible == null)
                        eligible = provider;
                    else
                        (conflicts ??= [eligible]).Add(provider);
                }
                if (conflicts != null)
                {
                    if (!_conflictLogged)
                    {
                        _conflictLogged = true;
                        _logger.Warning("Multiple viewport navigation providers for {EditorId}: {ProviderIds}",
                            editor, string.Join(", ", conflicts.Select(ProviderId)));
                    }
                    eligible = null;
                }
            }

            if (ReferenceEquals(eligible, _provider))
                return;

            var camera = _camera;
            var visibleState = CaptureCamera();
            Detach();
            _axisPressClaimed = false;
            _selector!.CancelTransition();
            if (_mouse!.MouseOwner == _selector || _mouse.MouseOwner == _nativeController)
            {
                _mouse.MouseOwner = null;
                _mouse.ClearStates();
                (_mouse as MouseComponent)?.ReleaseNavigationCapture(interrupted: true);
            }
            if (!initializing)
                RebaseInput();

            if (eligible == null)
                return;

            var enabledProvider = eligible;
            var context = new ViewportNavigationContext(camera, Metrics, _gizmo!.HitTestAxis,
                (button, mode) => ReferenceEquals(_provider, enabledProvider) && _allowCapture &&
                    (!_primaryPressOnly || button == MouseButton.Left) &&
                    (_mouse as MouseComponent)?.TryCaptureNavigation(button, mode) == true, _focus!.TryGetSelectionBounds);
            var operation = nameof(IViewportNavigationProvider.Create);
            try
            {
                _navigation = enabledProvider.Create(context) ??
                    throw new InvalidOperationException("The provider returned no viewport navigation strategy.");
                _provider = enabledProvider;
                if (initializing)
                {
                    operation = nameof(IViewportNavigation.ApplyInitialCameraState);
                    _navigation.ApplyInitialCameraState();
                }
            }
            catch (Exception ex)
            {
                FailProvider(enabledProvider, operation, ex, visibleState);
                return;
            }

            if (!initializing)
                RestoreCamera(visibleState);
            _cameraRevision = camera.Revision;
            _inputGeneration = (_mouse as MouseComponent)?.InputGeneration ?? 0;
        }

        private ViewportMetrics Metrics() => _camera!.GetViewportMetrics(_mouse!.GetScreenSize());

        private bool MatchesEditor(IViewportNavigationProvider provider, EditorId editor)
        {
            var operation = nameof(IViewportNavigationProvider.IsEnabled);
            try
            {
                if (!provider.IsEnabled)
                    return false;
                operation = nameof(IViewportNavigationProvider.Supports);
                return provider.Supports(editor);
            }
            catch (Exception ex)
            {
                LogProviderFault(provider, operation, ex);
                return false;
            }
        }

        private bool ObserveExternalChanges()
        {
            var generation = (_mouse as MouseComponent)?.InputGeneration ?? 0;
            if ((_cameraRevision != _camera!.Revision || _inputGeneration != generation) &&
                !TryInvoke(nameof(IViewportNavigation.CancelTransition), static strategy => strategy.CancelTransition()))
                return false;
            _inputGeneration = generation;
            _cameraRevision = _camera.Revision;
            return true;
        }

        private bool Route(string operation, Action<IViewportNavigation> action)
        {
            RefreshProvider();
            return _navigation != null && ObserveExternalChanges() && TryInvoke(operation, action);
        }

        private bool TryInvoke(string operation, Action<IViewportNavigation> action)
        {
            if (_navigation is not { } navigation || _provider is not { } provider)
                return false;

            var camera = CaptureCamera();
            try
            {
                action(navigation);
            }
            catch (Exception ex)
            {
                FailProvider(provider, operation, ex, camera);
                return false;
            }

            _cameraRevision = _camera!.Revision;
            return true;
        }

        internal bool TryRequestView(ViewPresetType view) =>
            Route(nameof(IViewportNavigation.RequestView), strategy => strategy.RequestView(view));
        internal bool TryReset() =>
            Route(nameof(IViewportNavigation.Reset), static strategy => strategy.Reset());
        internal bool TryFrameBounds(BoundingBox bounds) =>
            Route(nameof(IViewportNavigation.FrameBounds), strategy => strategy.FrameBounds(bounds));

        internal void CancelTransition()
        {
            _selector?.CancelTransition();
            TryInvoke(nameof(IViewportNavigation.CancelTransition), static strategy => strategy.CancelTransition());
        }

        private void RebaseInput()
        {
            _skipInput = true;
            (_mouse as MouseComponent)?.RebaseNavigationInput();
            _keysAwaitingRepress.Clear();
            if (_keyboard is KeyboardComponent keyboard)
                _keysAwaitingRepress.UnionWith(keyboard.HeldKeys);
        }

        private void FailProvider(IViewportNavigationProvider provider, string operation, Exception error, CameraSnapshot camera)
        {
            LogProviderFault(provider, operation, error);
            Detach(operation == nameof(IViewportNavigation.CancelTransition));
            RestoreCamera(camera);
            _axisPressClaimed = false;
            _selector?.CancelTransition();
            RebaseInput();
        }

        private void LogProviderFault(IViewportNavigationProvider provider, string operation, Exception error)
        {
            _faultedProviders.Add(provider);
            _logger.Error(error, "Viewport navigation provider {ProviderId} failed for {EditorId} during {Operation}",
                ProviderId(provider), _editorId, operation);
        }

        private static string ProviderId(IViewportNavigationProvider provider)
        {
            try { return provider.Id; }
            catch (Exception) { return provider.GetType().Name; }
        }

        private void Detach(bool cancellationFailed = false)
        {
            if (_navigation is not { } navigation || _provider is not { } provider)
                return;

            _navigation = null;
            _provider = null;
            _allowCapture = false;
            var visibleState = CaptureCamera();
            try
            {
                if (!cancellationFailed)
                {
                    try { navigation.CancelTransition(); }
                    catch (Exception ex) { LogProviderFault(provider, nameof(IViewportNavigation.CancelTransition), ex); }
                }
                try { navigation.Dispose(); }
                catch (Exception ex) { LogProviderFault(provider, nameof(IDisposable.Dispose), ex); }
            }
            finally
            {
                if (_mouse is MouseComponent { IsNavigationCaptured: true } mouse)
                    mouse.ReleaseNavigationCapture(interrupted: true);
                RestoreCamera(visibleState);
            }
        }

        private readonly record struct CameraSnapshot(ViewportCameraState Navigation, Matrix? View, Matrix? Projection);

        private CameraSnapshot CaptureCamera() =>
            new(_camera!.CaptureNavigationState(), _camera.ViewMatrixOverride, _camera.ProjectionMatrixOverride);

        private void RestoreCamera(CameraSnapshot state)
        {
            var camera = _camera!;
            if (camera.ViewMatrixOverride != state.View)
                camera.ViewMatrixOverride = state.View;
            if (camera.ProjectionMatrixOverride != state.Projection)
                camera.ProjectionMatrixOverride = state.Projection;
            if (camera.CaptureNavigationState() != state.Navigation)
                camera.RestoreNavigationState(state.Navigation);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            Detach();
        }
    }
}
