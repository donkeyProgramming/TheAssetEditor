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
            _sceneManager = sceneManager;
            _commandFactory = commandFactory;
            _eventHub = eventHub;
        }

        public void Initialize(Rmv2MeshNode node)
        {
            _meshNode = node;

            Pivot = new Vector3ViewModel(_meshNode.PivotPoint, Pivot_OnValueChanged);
            ModelName = _meshNode.Name;
            DrawBoundingBox = _meshNode.DisplayBoundingBox;
            DrawPivotPoint = _meshNode.DisplayPivotPoint;
      
            VertexCount = _meshNode.Geometry.VertexCount();
            IndexCount = _meshNode.Geometry.GetIndexCount();

            VertexType = _meshNode.Geometry.VertexFormat;
            ReduceMeshOnLodGeneration = _meshNode.ReduceMeshOnLodGeneration;
        }

        partial void OnModelNameChanged(string value) => Edit(_meshNode.Name, value, x => _meshNode.Name = x);
        partial void OnDrawBoundingBoxChanged(bool value) => _meshNode.DisplayBoundingBox = value;
        partial void OnDrawPivotPointChanged(bool value) => _meshNode.DisplayPivotPoint = value;
        partial void OnReduceMeshOnLodGenerationChanged(bool value) => Edit(_meshNode.ReduceMeshOnLodGeneration, value, x => _meshNode.ReduceMeshOnLodGeneration = x);
        partial void OnVertexTypeChanged(UiVertexFormat value) => Edit(_meshNode.Geometry.VertexFormat, value, x => _meshNode.Geometry.ChangeVertexType(x));
        private void Pivot_OnValueChanged(Vector3 newValue) => Edit(_meshNode.PivotPoint, newValue, x => _meshNode.PivotPoint = x);

        // Showing a mesh sets the same properties as editing it does, with the values it already has
        private void Edit<T>(T currentValue, T newValue, Action<T> apply)
        {
            if (EqualityComparer<T>.Default.Equals(currentValue, newValue))
                return;

            apply(newValue);
            _eventHub.Publish(new KitbashPanelEditedEvent(_meshNode));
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
