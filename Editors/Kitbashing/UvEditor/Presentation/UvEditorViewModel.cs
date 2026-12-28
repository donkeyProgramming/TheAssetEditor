using Editors.KitbasherEditor.Interactions;
using Editors.KitbasherEditor.UvEditor.Operations;
using Editors.KitbasherEditor.UvEditor.Topology;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Shared.Core.Events;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.Services;

namespace Editors.KitbasherEditor.UvEditor.Presentation
{
    public class UvEditorViewModel : NotifyPropertyChangedImpl, IDisposable
    {
        private readonly IKitbashToolLock _toolLock;
        private readonly SelectionManager _selectionManager;
        private readonly IEventHub _eventHub;
        private readonly LocalizationManager _localization;
        private readonly CommandManager _commands;
        private readonly UvTopologyMemory _memory;
        private IKitbashToolLease? _lease;
        private object? _loadedState;
        private IKitbashMeshEditSession? _moveSession;
        private IReadOnlyList<int> _movePoints = [];
        private UvAffine _moveTransform = UvAffine.Identity;
        private bool _operationRunning;
        private bool _writingSceneSelection;
        private double _centerU;
        private double _centerV;
        private string _meshName = "";
        private int _vertexCount;
        private int _indexCount;
        private int _logicalVertexCount;
        private int _uv0PointCount;
        private int _uv1PointCount;
        private int _uv0SeamCount;
        private int _uv1SeamCount;
        private int _selectedPointCount;
        private string _errorText = "";
        private UvChannel _selectedChannel = UvChannel.Uv0;

        public Rmv2MeshNode? Target { get; private set; }

        /// <summary>The texture, channel toggles, grid and repeat behind the mesh.</summary>
        public UvTextureDisplay Display { get; }
        public UvTopology? Topology { get; private set; }
        public UvSelectionModel? Selection { get; private set; }

        public IReadOnlyList<UvChannel> Channels { get; } = [UvChannel.Uv0, UvChannel.Uv1];

        /// <summary>The lease ended without the window asking for it, so the window has no reason to stay open.</summary>
        public event Action? CloseRequested;

        /// <summary>The mesh, topology or channel changed, so what the canvas draws has to be rebuilt.</summary>
        public event Action? GeometryChanged;

        /// <summary>Only the selection changed.</summary>
        public event Action? SelectionChanged;

        /// <summary>The texture, its channel toggles or the grid changed. Nothing about the mesh changed.</summary>
        public event Action? DisplayChanged
        {
            add => Display.Changed += value;
            remove => Display.Changed -= value;
        }

        /// <summary>The points that are being moved, scaled or rotated, or the transform they are under, changed.</summary>
        public event Action? PreviewChanged;

        public UvEditorViewModel(IKitbashToolLock toolLock, SelectionManager selectionManager, IEventHub eventHub, IPackFileService packFileService,
            LocalizationManager localization, CommandManager commands, UvTopologyMemory? memory = null)
        {
            // One memory per Kitbash editor keeps the topology of the mesh when the UV editor is closed and opened again
            _memory = memory ?? new UvTopologyMemory();
            _toolLock = toolLock;
            _selectionManager = selectionManager;
            _eventHub = eventHub;
            _localization = localization;
            _commands = commands;
            Display = new UvTextureDisplay(packFileService, localization);
            _eventHub.Register<SelectionChangedEvent>(this, OnSceneSelectionChanged);
            _eventHub.Register<CommandStackChangedEvent>(this, _ => OnHistoryChanged());
            _eventHub.Register<CommandStackUndoEvent>(this, _ => OnHistoryChanged());
        }

        /// <summary>Takes the editor lock for <paramref name="mesh"/> and loads it. False when the editor is already locked or the mesh cannot be edited.</summary>
        public bool TryOpen(Rmv2MeshNode mesh)
        {
            var lease = _toolLock.TryAcquire(mesh);
            if (lease == null)
                return false;

            _lease = lease;
            lease.Ended += OnLeaseEnded;
            SetTarget(mesh);
            return true;
        }

        private void OnLeaseEnded(KitbashToolLeaseEnd reason)
        {
            if (_lease != null)
                _lease.Ended -= OnLeaseEnded;
            _lease = null;
            CloseRequested?.Invoke();
        }

        public void Dispose()
        {
            _eventHub.UnRegister(this);

            // A drag that is still open goes back to the baseline
            CancelMove();

            var lease = _lease;
            _lease = null;
            if (lease == null)
                return;
            lease.Ended -= OnLeaseEnded;
            lease.Dispose();
        }

        public string MeshName { get => _meshName; private set => SetAndNotify(ref _meshName, value); }
        public int VertexCount { get => _vertexCount; private set => SetAndNotify(ref _vertexCount, value); }
        public int IndexCount { get => _indexCount; private set => SetAndNotify(ref _indexCount, value); }
        public int LogicalVertexCount { get => _logicalVertexCount; private set => SetAndNotify(ref _logicalVertexCount, value); }
        public int Uv0PointCount { get => _uv0PointCount; private set => SetAndNotify(ref _uv0PointCount, value); }
        public int Uv1PointCount { get => _uv1PointCount; private set => SetAndNotify(ref _uv1PointCount, value); }
        public int Uv0SeamCount { get => _uv0SeamCount; private set => SetAndNotify(ref _uv0SeamCount, value); }
        public int Uv1SeamCount { get => _uv1SeamCount; private set => SetAndNotify(ref _uv1SeamCount, value); }
        public int SelectedPointCount { get => _selectedPointCount; private set => SetAndNotify(ref _selectedPointCount, value); }
        public string ErrorText { get => _errorText; private set => SetAndNotify(ref _errorText, value); }

        public UvChannel SelectedChannel
        {
            get => _selectedChannel;
            set
            {
                if (_selectedChannel == value)
                    return;

                _selectedChannel = value;
                Selection?.SetChannel(value);
                NotifyPropertyChanged(nameof(SelectedChannel));
                RefreshSelectionState();
                GeometryChanged?.Invoke();
            }
        }

        public void SetTarget(Rmv2MeshNode mesh)
        {
            Target = mesh;
            MeshName = mesh.Name;
            ErrorText = "";

            LoadTopology([]);
            ReadSceneSelection();
            RefreshSelectionState();
            Display.Load(mesh);
            GeometryChanged?.Invoke();
        }

        /// <summary>Builds the topology from the live mesh and selects the points that hold <paramref name="keepPhysical"/>.</summary>
        private void LoadTopology(IReadOnlyList<int> keepPhysical)
        {
            try
            {
                var geometry = Target!.Geometry;
                var snapshot = UvMeshSnapshot.Create(geometry.VertexArray, geometry.IndexArray);
                var hints = ResolveHints();
                Topology = UvTopology.Build(snapshot, hints);
                Selection = new UvSelectionModel(Topology, _selectedChannel);
                Selection.SetFromPhysicalExact(keepPhysical);

                // The state an undo of the first edit goes back to has to be known by the host before that edit, also when it was only inferred
                _lease?.RememberToolState(Topology.Hints);
                _loadedState = _lease?.ToolState ?? hints;
                RememberHints(Topology.Hints);
            }
            catch (ArgumentException e)
            {
                Topology = null;
                Selection = null;
                _loadedState = null;
                ErrorText = e.Message;
            }

            VertexCount = Topology?.PhysicalCount ?? 0;
            IndexCount = Topology?.Mesh.CornerCount ?? 0;
            LogicalVertexCount = Topology?.LogicalCount ?? 0;
            Uv0PointCount = Topology?.Channel(UvChannel.Uv0).PointCount ?? 0;
            Uv1PointCount = Topology?.Channel(UvChannel.Uv1).PointCount ?? 0;
            Uv0SeamCount = Topology?.Channel(UvChannel.Uv0).SeamCount ?? 0;
            Uv1SeamCount = Topology?.Channel(UvChannel.Uv1).SeamCount ?? 0;
        }

        /// <summary>
        /// What is known about the points of the mesh as it is now. The host is asked first: it keeps the state with every edit, so undo and redo bring back the topology together
        /// with the arrays, also when an edit changed nothing but the topology. The memory is the fallback, and then the topology is inferred from the data.
        /// </summary>
        private UvTopologyHints ResolveHints()
        {
            if (_lease?.ToolState is UvTopologyHints fromHost)
                return fromHost;

            var geometry = Target!.Geometry;
            return _memory.HintsOf(Target, geometry.VertexArray, geometry.IndexArray);
        }

        /// <summary>Reads the mesh again when it is not what the topology was built from, for example after an undo. The selection stays.</summary>
        public void RefreshFromMesh(bool force = false)
        {
            if (Target == null || IsBusy)
                return;

            var geometry = Target.Geometry;
            var topologyChanged = _lease?.ToolState is { } state && !ReferenceEquals(state, _loadedState);
            if (!force && !topologyChanged && Topology != null && Topology.Mesh.Matches(geometry.VertexArray, geometry.IndexArray))
                return;

            var keep = Selection?.ToPhysicalExact() ?? [];
            ErrorText = "";
            LoadTopology(keep);
            RefreshSelectionState();
            GeometryChanged?.Invoke();
        }

        private void OnHistoryChanged()
        {
            RefreshFromMesh();
            NotifyHistoryState();
        }

        private void NotifyHistoryState()
        {
            NotifyPropertyChanged(nameof(CanUndo));
            NotifyPropertyChanged(nameof(CanRedo));
        }

        /// <summary>The selection count and centre, and the buttons that depend on them.</summary>
        private void RefreshSelectionState()
        {
            SelectedPointCount = Selection?.Count ?? 0;
            UpdateCenter();
        }

        public bool CanUndo => _moveSession == null && _commands.CanUndo();
        public bool CanRedo => _moveSession == null && _commands.CanRedo;

        public void Undo()
        {
            if (_moveSession == null)
                _commands.TryUndo();
        }

        public void Redo()
        {
            if (_moveSession == null)
                _commands.TryRedo();
        }

        public bool IsMoving => _moveSession != null;

        /// <summary>A drag is open, or a split, stack or weld is being applied. The mesh and the topology must not be read again in the meantime.</summary>
        private bool IsBusy => _moveSession != null || _operationRunning;

        public bool CanSplit => _moveSession == null && HasSelection;
        public bool CanWeld => _moveSession == null && SelectedPointCount >= 2;
        public bool CanStack => _moveSession == null && SelectedPointCount >= 2;

        /// <summary>What happens to the moving points compared to where they started, in UV coordinates. The identity when nothing is moving.</summary>
        public UvAffine MoveTransform => _moveTransform;

        /// <summary>The points that are being moved, in the channel they were selected in. Empty when nothing is moving.</summary>
        public IReadOnlyList<int> MovingPoints => _movePoints;

        public bool HasSelection => (Selection?.Count ?? 0) > 0;

        public double CenterU { get => _centerU; set => MoveCenterTo(value, _centerV); }
        public double CenterV { get => _centerV; set => MoveCenterTo(_centerU, value); }

        /// <summary>Starts a move, scale or rotation of the selected points. Nothing changes until <see cref="UpdateTransform"/>. False when there is nothing to change or the mesh can not be edited.</summary>
        public bool BeginMove()
        {
            if (_moveSession != null)
                return true;
            if (Target == null || Topology == null || Selection == null || Selection.Count == 0)
                return false;

            var session = _lease?.TryBeginEdit("Transform UV points");
            if (session == null)
            {
                ErrorText = _localization.Get("KitbashTool.UvEditor.CannotEdit");
                return false;
            }

            ErrorText = "";
            _moveSession = session;
            _movePoints = Selection.Points();
            _moveTransform = UvAffine.Identity;
            NotifyMoveState();
            return true;
        }

        /// <summary>Shows the points moved by <paramref name="offset"/> from where they started, in the 3D view as well.</summary>
        public void UpdateMove(Vector2 offset) => UpdateTransform(UvAffine.Translation(offset));

        /// <summary>Shows the points under <paramref name="transform"/>, which is always relative to where they started and not to the last update.</summary>
        public void UpdateTransform(UvAffine transform)
        {
            if (_moveSession == null || Topology == null)
                return;

            var result = UvOperations.Transform(Topology, _selectedChannel, _movePoints, transform);
            if (!result.Succeeded)
            {
                ErrorText = OperationMessage(result.Error);
                return;
            }

            if (!_moveSession.TryReplacePreview(new KitbashMeshEdit(result.Vertices!, result.Indices!) { ToolState = result.Hints }))
            {
                ErrorText = _localization.Get("KitbashTool.UvEditor.MoveFailed");
                return;
            }

            ErrorText = "";
            _moveTransform = transform;
            UpdateCenter();
            PreviewChanged?.Invoke();
        }

        /// <summary>Keeps the move as one undo step. A move that did not change anything leaves no step.</summary>
        public bool CommitMove()
        {
            var session = _moveSession;
            if (session == null)
                return false;

            var changed = !_moveTransform.IsIdentity;
            var committed = false;
            try
            {
                if (changed)
                    committed = session.TryCommit();
                else
                    session.Cancel();
            }
            finally
            {
                session.Dispose();
                EndMove();
            }

            if (changed && !committed)
                ErrorText = _localization.Get("KitbashTool.UvEditor.MoveFailed");
            else if (committed)
                RememberHints(Topology!.Hints);

            RefreshFromMesh(force: true);
            NotifyHistoryState();
            return committed;
        }

        /// <summary>Puts the mesh back to what it was before the move.</summary>
        public void CancelMove()
        {
            var session = _moveSession;
            if (session == null)
                return;

            try
            {
                session.Cancel();
            }
            finally
            {
                session.Dispose();
                EndMove();
            }

            UpdateCenter();
            PreviewChanged?.Invoke();
        }

        private void EndMove()
        {
            _moveSession = null;
            _movePoints = [];
            _moveTransform = UvAffine.Identity;
            NotifyMoveState();
        }

        private void NotifyMoveState()
        {
            NotifyPropertyChanged(nameof(IsMoving));
            NotifyPropertyChanged(nameof(CanSplit));
            NotifyPropertyChanged(nameof(CanWeld));
            NotifyPropertyChanged(nameof(CanStack));
            NotifyPropertyChanged(nameof(CanUndo));
            NotifyPropertyChanged(nameof(CanRedo));
            PreviewChanged?.Invoke();
        }

        /// <summary>Numeric entry: moves the selected points so that their centre is at (u, v).</summary>
        private void MoveCenterTo(double u, double v)
        {
            if (_moveSession != null || !HasSelection)
                return;

            if (!double.IsFinite(u) || !double.IsFinite(v))
            {
                ErrorText = _localization.Get("KitbashTool.UvEditor.InvalidValue");
                UpdateCenter(notifyAlways: true);
                return;
            }

            var offset = new Vector2((float)(u - _centerU), (float)(v - _centerV));
            if (offset == Vector2.Zero || !BeginMove())
            {
                UpdateCenter(notifyAlways: true);
                return;
            }

            UpdateMove(offset);
            CommitMove();
        }

        /// <summary>The average position of the selected points, including a move that is under way.</summary>
        private void UpdateCenter(bool notifyAlways = false)
        {
            var u = 0.0;
            var v = 0.0;
            if (Topology != null && Selection is { Count: > 0 })
            {
                var channel = Topology.Channel(_selectedChannel);
                var sumU = 0.0;
                var sumV = 0.0;
                var points = _moveSession != null ? _movePoints : Selection.Points();
                foreach (var point in points)
                {
                    var position = channel.PositionOfPoint(point);
                    sumU += position.X;
                    sumV += position.Y;
                }

                u = sumU / points.Count;
                v = sumV / points.Count;
                if (_moveSession != null)
                {
                    var t = _moveTransform;
                    (u, v) = (t.M11 * u + t.M12 * v + t.Tx, t.M21 * u + t.M22 * v + t.Ty);
                }
            }

            if (notifyAlways || u != _centerU)
            {
                _centerU = u;
                NotifyPropertyChanged(nameof(CenterU));
            }

            if (notifyAlways || v != _centerV)
            {
                _centerV = v;
                NotifyPropertyChanged(nameof(CenterV));
            }

            NotifyPropertyChanged(nameof(HasSelection));
            NotifyPropertyChanged(nameof(CanSplit));
            NotifyPropertyChanged(nameof(CanWeld));
            NotifyPropertyChanged(nameof(CanStack));
        }

        /// <summary>
        /// Detaches the faces whose three points are all selected from the rest of the mesh in UV space, as one undo step. The detached points stay selected,
        /// so a move can follow. The 3D geometry does not change. False when nothing could be split, with the reason in <see cref="ErrorText"/>.
        /// </summary>
        public bool Split()
        {
            if (!CanOperate())
                return false;

            var corners = UvOperations.CornersOfSelectedFaces(Topology!, _selectedChannel, Selection!.Points());
            var result = corners.Count == 0
                ? UvOperationResult.Failure(UvOperationError.NothingToSplit)
                : UvOperations.Split(Topology!, _selectedChannel, corners);
            return RunOperation(result, "Split UV points", split: true, corners);
        }

        /// <summary>
        /// Weld: puts the selected points at their average position and makes them one UV point, even when they belong to different 3D vertices, as one undo step.
        /// Selecting the point selects all of those vertices. The 3D geometry does not change. A split detaches corners from it again.
        /// </summary>
        public bool Weld()
        {
            if (!CanOperate())
                return false;

            return RunOperation(UvOperations.Weld(Topology!, _selectedChannel, Selection!.Points()), "Weld UV points", split: false);
        }

        /// <summary>Stack: puts the selected points at their average position as one undo step. They stay separate points, so selecting one does not select the others.</summary>
        public bool Stack()
        {
            if (!CanOperate())
                return false;

            return RunOperation(UvOperations.Stack(Topology!, _selectedChannel, Selection!.Points()), "Stack UV points", split: false);
        }

        private bool CanOperate()
        {
            if (_moveSession != null || _operationRunning || Target == null || Topology == null || Selection == null)
                return false;

            if (Selection.Count == 0)
            {
                ErrorText = OperationMessage(UvOperationError.NothingSelected);
                return false;
            }

            return true;
        }

        private bool RunOperation(UvOperationResult result, string hint, bool split, IReadOnlyList<int>? splitCorners = null)
        {
            ErrorText = "";
            if (!result.Succeeded)
            {
                ErrorText = OperationMessage(result.Error);
                return false;
            }

            // A weld of points that already share their UV changes the topology and not the arrays. It is an edit all the same, with an undo step of its own.
            // A stack of points that were already apart only gets other tags and changes nothing, so it leaves no step.
            var changed = !Topology!.Mesh.Matches(result.Vertices!, result.Indices!) || ChangesTopology(result);

            var committed = true;
            _operationRunning = true;
            try
            {
                if (changed)
                    committed = CommitOperation(hint, result);
            }
            finally
            {
                _operationRunning = false;
            }

            if (!committed)
                return false;

            if (changed)
                RememberHints(result.Hints!);
            RefreshFromMesh(force: true);
            if (split && Selection != null)
            {
                // The detached side: whatever the split corners reference now
                var detached = splitCorners?.Select(corner => (int)result.Indices![corner]).Distinct().ToList() ?? [];
                Selection.SetFromPhysicalExact(detached);
                WriteSceneSelection();
                RefreshSelectionState();
                SelectionChanged?.Invoke();
            }

            NotifyHistoryState();
            return true;
        }

        /// <summary>True when the result groups the vertices into other UV points or logical vertices than the topology that is loaded, with the arrays as they are.</summary>
        private bool ChangesTopology(UvOperationResult result)
        {
            try
            {
                var next = UvTopology.Build(UvMeshSnapshot.Create(result.Vertices!, result.Indices!), result.Hints);
                return !next.HasSameStructureAs(Topology!);
            }
            catch (ArgumentException)
            {
                return true;
            }
        }

        /// <summary>The arrays and the topology go to the host in one edit: one undo step that brings back both, and nothing is changed when the host refuses it.</summary>
        private bool CommitOperation(string hint, UvOperationResult result)
        {
            if (_lease != null && _lease.TryApplyEdit(hint, new KitbashMeshEdit(result.Vertices!, result.Indices!) { ToolState = result.Hints }))
                return true;

            ErrorText = _localization.Get("KitbashTool.UvEditor.OperationFailed");
            return false;
        }

        /// <summary>Ties the hints to this mesh as it is now, as the fallback for when the host has none for these arrays.</summary>
        private void RememberHints(UvTopologyHints hints)
        {
            var geometry = Target!.Geometry;
            _memory.Remember(Target, geometry.VertexArray, geometry.IndexArray, hints);
        }

        private string OperationMessage(UvOperationError error) => error switch
        {
            UvOperationError.NothingSelected => _localization.Get("KitbashTool.UvEditor.NothingSelected"),
            UvOperationError.InvalidValue => _localization.Get("KitbashTool.UvEditor.InvalidValue"),
            UvOperationError.NothingToSplit => _localization.Get("KitbashTool.UvEditor.NothingToSplit"),
            UvOperationError.VertexLimitExceeded => _localization.Get("KitbashTool.UvEditor.VertexLimit"),
            UvOperationError.NotEnoughPoints => _localization.Get("KitbashTool.UvEditor.NotEnoughPoints"),
            UvOperationError.InvalidPoint => _localization.Get("KitbashTool.UvEditor.InvalidPoint"),
            _ => _localization.Get("KitbashTool.UvEditor.MoveFailed"),
        };

        /// <summary>UV to 3D. Changes the selection in the UV editor and writes the matching vertices to the 3D selection.</summary>
        public void ApplyCanvasSelection(IEnumerable<int> points, UvSelectMode mode)
        {
            if (Selection == null || _moveSession != null)
                return;

            if (Selection.Apply(points, mode))
                WriteSceneSelection();

            RefreshSelectionState();
            SelectionChanged?.Invoke();
        }

        /// <summary>3D to UV. Ignored while this editor is the one writing the 3D selection.</summary>
        private void OnSceneSelectionChanged(SelectionChangedEvent selectionEvent)
        {
            if (_writingSceneSelection || Selection == null || IsBusy)
                return;

            if (selectionEvent.NewState is not VertexSelectionState state || !ReferenceEquals(state.RenderObject, Target))
                return;

            if (Selection.SetFromPhysical(state.SelectedVertices))
            {
                RefreshSelectionState();
                SelectionChanged?.Invoke();
            }
        }

        private void ReadSceneSelection()
        {
            if (Selection == null)
                return;

            var state = _selectionManager.GetState<VertexSelectionState>();
            if (state != null && ReferenceEquals(state.RenderObject, Target))
                Selection.SetFromPhysical(state.SelectedVertices);
        }

        private void WriteSceneSelection()
        {
            if (Selection == null)
                return;

            var state = _selectionManager.GetState<VertexSelectionState>();
            if (state == null || !ReferenceEquals(state.RenderObject, Target))
                return;

            _writingSceneSelection = true;
            try
            {
                state.SelectedVertices = Selection.ToPhysical().ToList();
                state.ModifySelection([], onlyRemove: false);
            }
            finally
            {
                _writingSceneSelection = false;
            }
        }
    }
}
