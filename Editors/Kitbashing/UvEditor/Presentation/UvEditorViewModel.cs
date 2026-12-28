using Editors.KitbasherEditor.Interactions;
using Editors.KitbasherEditor.UvEditor.Operations;
using Editors.KitbasherEditor.UvEditor.Textures;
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
        private readonly IPackFileService _packFileService;
        private readonly LocalizationManager _localization;
        private readonly CommandManager _commands;
        private readonly IKitbashMeshEditService _meshEdit;
        private readonly Dictionary<string, UvTextureImage?> _imageCache = new(StringComparer.OrdinalIgnoreCase);
        private IKitbashToolLease? _lease;
        private IKitbashMeshEditSession? _moveSession;
        private IReadOnlyList<int> _movePoints = [];
        private UvAffine _moveTransform = UvAffine.Identity;
        private readonly Dictionary<int, int> _pointTags = [];
        private int _nextTag = 1;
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
        private IReadOnlyList<UvTextureOption> _textures = [];
        private UvTextureOption? _selectedTexture;
        private bool _showRed = true;
        private bool _showGreen = true;
        private bool _showBlue = true;
        private bool _showAlpha = true;
        private bool _showGrid = true;
        private bool _showRepeat = true;
        private string _textureError = "";

        public Rmv2MeshNode? Target { get; private set; }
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
        public event Action? DisplayChanged;

        /// <summary>The points that are being moved, scaled or rotated, or the transform they are under, changed.</summary>
        public event Action? PreviewChanged;

        public UvEditorViewModel(IKitbashToolLock toolLock, SelectionManager selectionManager, IEventHub eventHub, IPackFileService packFileService,
            LocalizationManager localization, CommandManager commands, IKitbashMeshEditService meshEdit)
        {
            _toolLock = toolLock;
            _selectionManager = selectionManager;
            _eventHub = eventHub;
            _packFileService = packFileService;
            _localization = localization;
            _commands = commands;
            _meshEdit = meshEdit;
            _eventHub.Register<SelectionChangedEvent>(this, OnSceneSelectionChanged);
            _eventHub.Register<CommandStackChangedEvent>(this, _ => OnHistoryChanged());
            _eventHub.Register<CommandStackUndoEvent>(this, _ => OnHistoryChanged());
        }

        /// <summary>Takes the editor lock for <paramref name="mesh"/> and loads it. False when the editor is already locked or the mesh cannot be edited.</summary>
        public bool TryOpen(Rmv2MeshNode mesh)
        {
            var lease = _toolLock.TryAcquire(mesh, "UV editor");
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

        /// <summary>The textures of the mesh material, after the entry that shows no texture.</summary>
        public IReadOnlyList<UvTextureOption> Textures { get => _textures; private set => SetAndNotify(ref _textures, value); }

        public UvTextureOption? SelectedTexture
        {
            get => _selectedTexture;
            set
            {
                if (value == null || Equals(_selectedTexture, value))
                    return;

                _selectedTexture = value;
                NotifyPropertyChanged(nameof(SelectedTexture));
                LoadSelectedTexture();
            }
        }

        /// <summary>The decoded selected texture, or null when none is selected or it could not be read.</summary>
        public UvTextureImage? TextureImage { get; private set; }

        /// <summary>Counts every change that needs the displayed bitmap to be rebuilt.</summary>
        public int TextureVersion { get; private set; }

        public string TextureError { get => _textureError; private set => SetAndNotify(ref _textureError, value); }

        public UvChannelMask ChannelMask => new(_showRed, _showGreen, _showBlue, _showAlpha);

        public bool ShowRed { get => _showRed; set => SetMask(ref _showRed, value); }
        public bool ShowGreen { get => _showGreen; set => SetMask(ref _showGreen, value); }
        public bool ShowBlue { get => _showBlue; set => SetMask(ref _showBlue, value); }
        public bool ShowAlpha { get => _showAlpha; set => SetMask(ref _showAlpha, value); }

        public bool ShowRepeat
        {
            get => _showRepeat;
            set
            {
                if (_showRepeat == value)
                    return;

                _showRepeat = value;
                NotifyPropertyChanged(nameof(ShowRepeat));
                DisplayChanged?.Invoke();
            }
        }

        public bool ShowGrid
        {
            get => _showGrid;
            set
            {
                if (_showGrid == value)
                    return;

                _showGrid = value;
                NotifyPropertyChanged(nameof(ShowGrid));
                DisplayChanged?.Invoke();
            }
        }

        private void SetMask(ref bool field, bool value, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
        {
            if (field == value)
                return;

            field = value;
            NotifyPropertyChanged(name);
            TextureVersion++;
            DisplayChanged?.Invoke();
        }

        private void LoadTextures(Rmv2MeshNode mesh)
        {
            var options = new List<UvTextureOption> { new(_localization.Get("KitbashTool.UvEditor.NoTexture"), null) };
            options.AddRange(UvMeshTextures.From(mesh.Material?.Capabilities).Select(slot => new UvTextureOption(slot.DisplayName, slot)));
            Textures = options;

            _selectedTexture = options.Count > 1 ? options[1] : options[0];
            NotifyPropertyChanged(nameof(SelectedTexture));
            LoadSelectedTexture();
        }

        private void LoadSelectedTexture()
        {
            TextureError = "";
            TextureImage = null;

            var slot = _selectedTexture?.Slot;
            if (slot != null)
            {
                if (!_imageCache.TryGetValue(slot.Path, out var image))
                {
                    image = ReadTexture(slot.Path);
                    _imageCache[slot.Path] = image;
                }

                TextureImage = image;
            }

            TextureVersion++;
            DisplayChanged?.Invoke();
        }

        private UvTextureImage? ReadTexture(string path)
        {
            var file = _packFileService.FindFile(path);
            if (file == null)
            {
                TextureError = string.Format(_localization.Get("KitbashTool.UvEditor.TextureNotFound"), path);
                return null;
            }

            try
            {
                return UvTextureImage.FromImageBytes(file.DataSource.ReadData());
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                TextureError = string.Format(_localization.Get("KitbashTool.UvEditor.TextureFailed"), path, e.Message);
                return null;
            }
        }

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
                SelectedPointCount = Selection?.Count ?? 0;
                UpdateCenter();
                GeometryChanged?.Invoke();
            }
        }

        public void SetTarget(Rmv2MeshNode mesh)
        {
            Target = mesh;
            MeshName = mesh.Name;
            ErrorText = "";
            _pointTags.Clear();
            _nextTag = 1;

            LoadTopology([]);
            ReadSceneSelection();
            SelectedPointCount = Selection?.Count ?? 0;
            UpdateCenter();
            LoadTextures(mesh);
            GeometryChanged?.Invoke();
        }

        /// <summary>Builds the topology from the live mesh and selects the points that hold <paramref name="keepPhysical"/>.</summary>
        private void LoadTopology(IReadOnlyList<int> keepPhysical)
        {
            try
            {
                var geometry = Target!.Geometry;
                var snapshot = UvMeshSnapshot.Create(geometry.VertexArray, geometry.IndexArray);
                Topology = UvTopology.Build(snapshot, _pointTags);
                Selection = new UvSelectionModel(Topology, _selectedChannel);
                Selection.SetFromPhysicalExact(keepPhysical);
            }
            catch (ArgumentException e)
            {
                Topology = null;
                Selection = null;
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

        /// <summary>Reads the mesh again when it is not what the topology was built from, for example after an undo. The selection stays.</summary>
        public void RefreshFromMesh(bool force = false)
        {
            if (Target == null || IsBusy)
                return;

            var geometry = Target.Geometry;
            if (!force && Topology != null && Topology.Mesh.Matches(geometry.VertexArray, geometry.IndexArray))
                return;

            var keep = Selection?.ToPhysicalExact() ?? [];
            ErrorText = "";
            LoadTopology(keep);
            SelectedPointCount = Selection?.Count ?? 0;
            UpdateCenter();
            GeometryChanged?.Invoke();
        }

        private void OnHistoryChanged()
        {
            RefreshFromMesh();
            NotifyPropertyChanged(nameof(CanUndo));
            NotifyPropertyChanged(nameof(CanRedo));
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

        /// <summary>A drag is open, or a split or merge is being applied. The mesh and the topology must not be read again in the meantime.</summary>
        private bool IsBusy => _moveSession != null || _operationRunning;

        public bool CanSplit => _moveSession == null && HasSelection;
        public bool CanMerge => _moveSession == null && SelectedPointCount >= 2;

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

            var session = _meshEdit.TryBegin(Target, "Transform UV points");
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

            if (!_moveSession.TryReplacePreview(new KitbashMeshEdit(result.Vertices!, result.Indices!)))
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

            RefreshFromMesh(force: true);
            NotifyPropertyChanged(nameof(CanUndo));
            NotifyPropertyChanged(nameof(CanRedo));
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
            NotifyPropertyChanged(nameof(CanMerge));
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
            NotifyPropertyChanged(nameof(CanMerge));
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

        /// <summary>Puts the selected points at their average position (or at <paramref name="target"/>) as one undo step. Points of the same vertex become one point.</summary>
        public bool Merge(Vector2? target = null)
        {
            if (!CanOperate())
                return false;

            return RunOperation(UvOperations.Merge(Topology!, _selectedChannel, Selection!.Points(), target), "Merge UV points", split: false);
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

            var changed = !Topology!.Mesh.Matches(result.Vertices!, result.Indices!);
            var previousTags = new Dictionary<int, int>(_pointTags);
            var previousNextTag = _nextTag;
            UpdateTags(result.AffectedVertices, split);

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
            {
                _pointTags.Clear();
                foreach (var (vertex, tag) in previousTags)
                    _pointTags[vertex] = tag;
                _nextTag = previousNextTag;
                return false;
            }

            RefreshFromMesh(force: true);
            if (split && Selection != null)
            {
                // The detached side: whatever the split corners reference now
                var detached = splitCorners?.Select(corner => (int)result.Indices![corner]).Distinct().ToList() ?? [];
                Selection.SetFromPhysicalExact(detached);
                WriteSceneSelection();
                SelectedPointCount = Selection.Count;
                UpdateCenter();
                SelectionChanged?.Invoke();
            }

            NotifyPropertyChanged(nameof(CanUndo));
            NotifyPropertyChanged(nameof(CanRedo));
            return true;
        }

        private bool CommitOperation(string hint, UvOperationResult result)
        {
            var session = _meshEdit.TryBegin(Target!, hint);
            if (session == null)
            {
                ErrorText = _localization.Get("KitbashTool.UvEditor.CannotEdit");
                return false;
            }

            try
            {
                if (!session.TryReplacePreview(new KitbashMeshEdit(result.Vertices!, result.Indices!)))
                {
                    session.Cancel();
                    ErrorText = _localization.Get("KitbashTool.UvEditor.OperationFailed");
                    return false;
                }

                if (session.TryCommit())
                    return true;

                ErrorText = _localization.Get("KitbashTool.UvEditor.OperationFailed");
                return false;
            }
            finally
            {
                session.Dispose();
            }
        }

        /// <summary>
        /// A split gives the vertices of the detached side a tag of their own, so they stay a point of their own while the UV is still the same.
        /// A merge gives the merged vertices of one logical vertex a shared tag, so they become one point.
        /// </summary>
        private void UpdateTags(IReadOnlyList<int> affected, bool split)
        {
            if (split)
            {
                var tag = _nextTag++;
                foreach (var vertex in affected)
                    _pointTags[vertex] = tag;
                return;
            }

            foreach (var group in affected.GroupBy(vertex => Topology!.LogicalOfPhysical(vertex)))
            {
                var tag = _nextTag++;
                foreach (var vertex in group)
                    _pointTags[vertex] = tag;
            }
        }

        private string OperationMessage(UvOperationError error) => error switch
        {
            UvOperationError.NothingSelected => _localization.Get("KitbashTool.UvEditor.NothingSelected"),
            UvOperationError.InvalidValue => _localization.Get("KitbashTool.UvEditor.InvalidValue"),
            UvOperationError.NothingToSplit => _localization.Get("KitbashTool.UvEditor.NothingToSplit"),
            UvOperationError.VertexLimitExceeded => _localization.Get("KitbashTool.UvEditor.VertexLimit"),
            UvOperationError.NotEnoughPoints => _localization.Get("KitbashTool.UvEditor.NotEnoughPoints"),
            _ => _localization.Get("KitbashTool.UvEditor.MoveFailed"),
        };

        /// <summary>UV to 3D. Changes the selection in the UV editor and writes the matching vertices to the 3D selection.</summary>
        public void ApplyCanvasSelection(IEnumerable<int> points, UvSelectMode mode)
        {
            if (Selection == null || _moveSession != null)
                return;

            if (Selection.Apply(points, mode))
                WriteSceneSelection();

            SelectedPointCount = Selection.Count;
            UpdateCenter();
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
                SelectedPointCount = Selection.Count;
                UpdateCenter();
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
