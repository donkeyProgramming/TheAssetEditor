using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Shared.Core.ToolCreation;

namespace GameWorld.Core.Components.Navigation
{
    internal sealed class ViewportNavigationHost : BaseComponent, IScopeOwnerAware, IDisposable
    {
        private readonly IServiceProvider _services;
        private readonly IEditorDatabase _editors;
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
        private long _cameraRevision;
        private long _inputGeneration;
        private bool _disposed;

        public ViewportNavigationHost(IServiceProvider services, IEditorDatabase editors)
        {
            _services = services;
            _editors = editors;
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
            if (_navigation == null)
                return;

            ObserveExternalChanges();

            var metrics = Metrics();
            var buttons = mouse?.NavigationButtons ?? ViewportButtons.None;
            var edges = mouse?.NavigationTransitions ?? [];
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
                _navigation.Update(frame);
                _cameraRevision = _camera.Revision;
                if (keyEdges.Any(edge => edge.Key == Keys.F4 && !edge.IsPressed && edge.Modifiers == ViewportModifiers.None))
                    TryReset();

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
            if (!_camera.HasMatrixOverride && _editorId is { } editor)
            {
                foreach (var provider in _providers)
                {
                    if (!provider.IsEnabled || !provider.Supports(editor))
                        continue;
                    if (eligible != null)
                    {
                        eligible = null;
                        break;
                    }
                    eligible = provider;
                }
            }

            if (ReferenceEquals(eligible, _provider))
                return;

            var camera = _camera;
            var visibleState = camera.CaptureNavigationState();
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
            {
                _skipInput = true;
                (_mouse as MouseComponent)?.RebaseNavigationInput();
                _keysAwaitingRepress.Clear();
                if (_keyboard is KeyboardComponent keyboard)
                    _keysAwaitingRepress.UnionWith(keyboard.HeldKeys);
            }

            if (eligible == null)
                return;

            var enabledProvider = eligible;
            var context = new ViewportNavigationContext(camera, Metrics, _gizmo!.HitTestAxis,
                (button, mode) => ReferenceEquals(_provider, enabledProvider) && _allowCapture &&
                    (!_primaryPressOnly || button == MouseButton.Left) &&
                    (_mouse as MouseComponent)?.TryCaptureNavigation(button, mode) == true, _focus!.TryGetSelectionBounds);
            _navigation = enabledProvider.Create(context);
            _provider = enabledProvider;
            if (initializing)
                _navigation.ApplyInitialCameraState();
            else
                camera.RestoreNavigationState(visibleState);
            _cameraRevision = camera.Revision;
            _inputGeneration = (_mouse as MouseComponent)?.InputGeneration ?? 0;
        }

        private ViewportMetrics Metrics() => _camera!.GetViewportMetrics(_mouse!.GetScreenSize());

        private void ObserveExternalChanges()
        {
            if (_navigation == null)
                return;
            var generation = (_mouse as MouseComponent)?.InputGeneration ?? 0;
            if (_cameraRevision != _camera!.Revision || _inputGeneration != generation)
                _navigation.CancelTransition();
            _inputGeneration = generation;
            _cameraRevision = _camera.Revision;
        }

        private bool Route(Action<IViewportNavigation> action)
        {
            RefreshProvider();
            if (_navigation == null)
                return false;
            ObserveExternalChanges();
            action(_navigation);
            _cameraRevision = _camera!.Revision;
            return true;
        }

        internal bool TryRequestView(ViewPresetType view) => Route(strategy => strategy.RequestView(view));
        internal bool TryReset() => Route(strategy => strategy.Reset());
        internal bool TryFrameBounds(BoundingBox bounds) => Route(strategy => strategy.FrameBounds(bounds));

        internal void CancelTransition()
        {
            _selector?.CancelTransition();
            _navigation?.CancelTransition();
        }

        private void Detach()
        {
            if (_navigation == null)
                return;

            var visibleState = _camera!.CaptureNavigationState();
            try
            {
                try { _navigation.CancelTransition(); }
                finally { _navigation.Dispose(); }
            }
            finally
            {
                _navigation = null;
                _provider = null;
                if (_mouse is MouseComponent { IsNavigationCaptured: true } mouse)
                    mouse.ReleaseNavigationCapture(interrupted: true);
                if (_camera.CaptureNavigationState() != visibleState)
                    _camera.RestoreNavigationState(visibleState);
            }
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
