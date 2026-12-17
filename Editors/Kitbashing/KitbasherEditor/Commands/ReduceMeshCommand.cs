using Editors.KitbasherEditor.Services.SceneSaving.Lod.MeshDecimatorIntegration;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.Commands
{
    public class ReduceMeshCommand : IAeUndoCommandCommand
    {
        List<Rmv2MeshNode> _meshList;
        List<MeshObject> _originalGeometry = new List<MeshObject>();
        float _factor;
        SelectionManager _selectionManager;
        ISelectionState _oldState;

        public ReduceMeshCommand(SelectionManager selectionManager)
        {
            _selectionManager = selectionManager;
        }

        public void Configure(List<Rmv2MeshNode> meshList, float factor)
        {
            _meshList = meshList;
            _factor = factor;
        }

        public string HintText { get => "Reduce mesh"; }
        public bool IsMutation => _meshList.Any(SceneNodeHelper.IsPartOfEditableModel);


        public void Execute()
        {
            _oldState = _selectionManager.GetStateCopy();

            foreach (var meshNode in _meshList)
            {
                var originalMesh = meshNode.Geometry;

                var reducedMesh = DecimatorMeshOptimizer.GetReducedMeshCopy(originalMesh, _factor);
                meshNode.Geometry = reducedMesh;
                _originalGeometry.Add(originalMesh);
            }
        }

        public void Undo()
        {
            for (var i = 0; i < _meshList.Count; i++)
                _meshList[i].Geometry = _originalGeometry[i];

            _selectionManager.SetState(_oldState);
        }
    }
}
