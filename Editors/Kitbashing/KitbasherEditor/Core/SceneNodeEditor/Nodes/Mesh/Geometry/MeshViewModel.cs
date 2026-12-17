using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Editors.KitbasherEditor.Commands;
using Editors.KitbasherEditor.Events;
using GameWorld.Core.Components;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Shared.Core.Events;
using Shared.GameFormats.RigidModel;
using Shared.Ui.BaseDialogs.MathViews;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Geometry
{
    public partial class MeshViewModel : ObservableObject
    {
        Rmv2MeshNode _meshNode;
        private readonly SceneManager _sceneManager;
        private readonly IUiCommandFactory _commandFactory;
        private readonly IEventHub _eventHub;
        bool _initializing;

        public Vector3ViewModel Pivot { get; set; }

        [ObservableProperty] public string _modelName; 
        [ObservableProperty] public bool _drawBoundingBox; 
        [ObservableProperty] public bool _drawPivotPoint;
        [ObservableProperty] bool _reduceMeshOnLodGeneration ;
        [ObservableProperty] int _vertexCount;
        [ObservableProperty] int _indexCount;
        [ObservableProperty] UiVertexFormat _vertexType;
        [ObservableProperty] IEnumerable<UiVertexFormat> _possibleVertexTypes = [UiVertexFormat.Static, UiVertexFormat.Weighted, UiVertexFormat.Cinematic];

        public MeshViewModel(SceneManager sceneManager, IUiCommandFactory commandFactory, IEventHub eventHub)
        {
            _eventHub = eventHub;
            _sceneManager = sceneManager;
            _commandFactory = commandFactory;
        }

        public void Initialize(Rmv2MeshNode node)
        {
            _meshNode = node;
            _initializing = true;

            Pivot = new Vector3ViewModel(_meshNode.PivotPoint, Pivot_OnValueChanged);
            ModelName = _meshNode.Name;
            DrawBoundingBox = _meshNode.DisplayBoundingBox;
            DrawPivotPoint = _meshNode.DisplayPivotPoint;
      
            VertexCount = _meshNode.Geometry.VertexCount();
            IndexCount = _meshNode.Geometry.GetIndexCount();

            VertexType = _meshNode.Geometry.VertexFormat;
            ReduceMeshOnLodGeneration = _meshNode.ReduceMeshOnLodGeneration;
            _initializing = false;
        }

        partial void OnModelNameChanged(string value) => Edited(() => _meshNode.Name = value);
        partial void OnDrawBoundingBoxChanged(bool value) => _meshNode.DisplayBoundingBox = value;
        partial void OnDrawPivotPointChanged(bool value) => _meshNode.DisplayPivotPoint = value;
        partial void OnReduceMeshOnLodGenerationChanged(bool value) => Edited(() => _meshNode.ReduceMeshOnLodGeneration = value);
        partial void OnVertexTypeChanged(UiVertexFormat value) => Edited(() => _meshNode.Geometry.ChangeVertexType(value));
        private void Pivot_OnValueChanged(Vector3 newValue) => Edited(() => _meshNode.PivotPoint = newValue);

        // Changes the mesh, and marks the tab unsaved unless the panel is only being filled in
        void Edited(Action change)
        {
            change();
            if (_initializing == false)
                _eventHub.Publish(new KitbashPanelEditedEvent());
        }
        

        [RelayCommand]
        void CopyPivotToAllMeshes()
        {
            var newPiv = new Vector3((float)Pivot.X.Value, (float)Pivot.Y.Value, (float)Pivot.Z.Value);
            var root = _sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel);
            var allMeshes = root.GetMeshesInLod(0, false);
            _commandFactory.CreateWithBuilder<SetPivotPointCommand>().Configure(x => x.Configure(allMeshes, newPiv)).BuildAndExecute();
        }
    }
}
