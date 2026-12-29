using GameWorld.Core.Commands.Vertex;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Gizmo;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Microsoft.Extensions.DependencyInjection;
using Editors.KitbasherEditor.UiCommands;
using Editors.KitbasherEditor.UvEditor;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.Interactions
{
    /// <summary>
    /// Host side of <see cref="IKitbashToolLock"/>. A lease pins the selection to vertex mode on one mesh, hides the gizmo, stops any active
    /// interaction, and puts a filter on the command history. Menus, hotkeys and the scene explorer ask <see cref="IsActionAllowed"/>.
    /// </summary>
    public sealed class KitbashToolLock : IKitbashToolLock, IDisposable
    {
        /// <summary>Menu actions that still work while a tool owns the editor.</summary>
        private static readonly HashSet<Type> s_allowedActions =
        [
            typeof(UndoCommand),
            typeof(VertexSelectionModeCommand),
            typeof(FocusCameraCommand),
            typeof(ResetCameraCommand),
            typeof(OpenRenderSettingsWindowCommand),
            typeof(ToggleViewSelectedCommand),
            typeof(OpenUvEditorCommand),
        ];

        private readonly CommandManager _commands;
        private readonly SceneManager _scene;
        private readonly SelectionManager _selection;
        private readonly GizmoComponent _gizmo;
        private readonly IEventHub _events;
        private readonly IServiceProvider _services;
        private readonly KitbashMeshEditService _edit;
        private Lease? _active;

        public KitbashToolLock(CommandManager commands, SceneManager scene, SelectionManager selection, GizmoComponent gizmo, IEventHub events,
            IServiceProvider services, KitbashMeshEditService edit)
        {
            _commands = commands;
            _scene = scene;
            _selection = selection;
            _gizmo = gizmo;
            _events = events;
            _services = services;
            _edit = edit;
        }

        public bool IsLocked => _active != null;

        /// <summary>The lock was taken or released. Not raised when the editor closes, because the scope is being torn down.</summary>
        public event Action? Changed;

        public static bool IsActionAllowed(Type commandType) => s_allowedActions.Contains(commandType);

        /// <summary>For <see cref="Core.MenuSystem.MenuAction.LockOverride"/>. The UV editor action stays on so a second click can focus the window.</summary>
        public bool? ActionOverride(Type commandType)
        {
            if (!IsLocked)
                return null;
            if (!IsActionAllowed(commandType))
                return false;
            return commandType == typeof(OpenUvEditorCommand) ? true : null;
        }

        public IKitbashToolLease? TryAcquire(Rmv2MeshNode mesh)
        {
            ArgumentNullException.ThrowIfNull(mesh);
            if (_active != null || !mesh.IsEditable || !IsAttached(mesh))
                return null;

            var history = _commands.TryLock(command => command is VertexSelectionCommand);
            if (history == null)
                return null;

            // An interaction from a provider plugin must not outlive the point where the gizmo and selection are taken away
            _services.GetService<KitbashInteractionHost>()?.NativeToolSelected();

            // What the user had selected, to give back when the lease ends. A copy, because the state is replaced below
            var previous = _selection.GetState()?.Clone();

            var lease = new Lease(this, mesh, history, previous);
            _active = lease;
            _gizmo.SetToolLocked(true);
            _selection.SetState(new VertexSelectionState(mesh, _selection.VertexSelectionFalloff));
            _selection.SetStateGate(state => state is VertexSelectionState vertex && ReferenceEquals(vertex.RenderObject, mesh));
            _events.Register<SceneObjectRemovedEvent>(this, OnObjectRemoved);
            Changed?.Invoke();
            return lease;
        }

        private void OnObjectRemoved(SceneObjectRemovedEvent _)
        {
            if (_active is { } lease && !IsAttached(lease.Mesh))
                End(lease, KitbashToolLeaseEnd.MeshRemoved);
        }

        private bool IsAttached(ISceneNode node) => node.IsAttachedTo(_scene.RootNode);

        /// <summary>The state selected something, and everything it selected is still in the scene.</summary>
        private bool CanRestore(ISelectionState state)
        {
            var selected = state.SelectedObjects();
            return selected.Count != 0 && selected.All(item => item is ISceneNode node && IsAttached(node));
        }

        private void End(Lease lease, KitbashToolLeaseEnd reason)
        {
            if (!ReferenceEquals(_active, lease))
                return;
            _active = null;
            _events.UnRegister(this);

            _selection.SetStateGate(null);
            _gizmo.SetToolLocked(false);
            lease.ReleaseHistory();

            if (reason != KitbashToolLeaseEnd.EditorClosed)
            {
                // Back to what the user had selected, in the mode they had it, as long as all of it is still in the scene. Otherwise land in object mode
                // on the mesh. The vertex selection made in the tool is not worth keeping
                if (lease.PreviousState is { } previous && CanRestore(previous))
                {
                    _selection.SetState(previous);
                }
                else
                {
                    var objects = new ObjectSelectionState();
                    if (IsAttached(lease.Mesh))
                        objects.ModifySelectionSingleObject(lease.Mesh, onlyRemove: false);
                    _selection.SetState(objects);
                }

                Changed?.Invoke();
            }

            if (reason != KitbashToolLeaseEnd.Released)
                lease.RaiseEnded(reason);
        }

        public void Dispose()
        {
            if (_active is { } lease)
                End(lease, KitbashToolLeaseEnd.EditorClosed);
        }

        private sealed class Lease(KitbashToolLock owner, Rmv2MeshNode mesh, IDisposable history, ISelectionState? previousState) : IKitbashToolLease
        {
            public Rmv2MeshNode Mesh { get; } = mesh;
            public ISelectionState? PreviousState { get; } = previousState;
            public bool IsActive { get; private set; } = true;
            public event Action<KitbashToolLeaseEnd>? Ended;

            public void ReleaseHistory()
            {
                IsActive = false;
                history.Dispose();
            }

            public void RaiseEnded(KitbashToolLeaseEnd reason) => Ended?.Invoke(reason);

            public IKitbashMeshEditSession? TryBeginEdit(string hintText) => IsActive ? owner._edit.TryBegin(Mesh, hintText) : null;

            public object? ToolState => IsActive ? owner._edit.ToolStateOf(Mesh) : null;

            public void RememberToolState(object state)
            {
                if (IsActive)
                    owner._edit.RememberToolState(Mesh, state);
            }

            public void Dispose() => owner.End(this, KitbashToolLeaseEnd.Released);
        }
    }
}
