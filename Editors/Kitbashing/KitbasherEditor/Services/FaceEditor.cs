using System.Collections.Generic;
using System.Linq;
using Editors.KitbasherEditor.Commands;
using Editors.KitbasherEditor.Services;
using GameWorld.Core.Commands;
using GameWorld.Core.Commands.Face;
using GameWorld.Core.Commands.Object;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Services;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.Services
{
    public class FaceEditor
    {
        private readonly IUiCommandFactory _commandFactory;

        public FaceEditor(IUiCommandFactory commandFactory)
        {
            _commandFactory = commandFactory;
        }

        public void DeleteFaces(FaceSelectionState faceSelectionState)
        {
            var selectedFaceCount = faceSelectionState.CurrentSelection().Count() * 3;
            var totalObjectFaceCount = faceSelectionState.RenderObject.Geometry.GetIndexCount();

            if (selectedFaceCount == totalObjectFaceCount)
            {
                _commandFactory.CreateWithBuilder<DeleteObjectsCommand>().Configure(x => x.Configure(new List<ISelectable>() { faceSelectionState.RenderObject })).BuildAndExecute();
            }
            else
            {
                _commandFactory.CreateWithBuilder<DeleteFaceCommand>().Configure(x => x.Configure(faceSelectionState.RenderObject.Geometry, faceSelectionState.CurrentSelection())).BuildAndExecute();
            }
        }

        public void GrowSelection(FaceSelectionState faceSelectionState, bool combineOverlappingVertexes)
        {
            var selectedFaceIndecies = new List<ushort>();
            var indexBuffer = faceSelectionState.RenderObject.Geometry.GetIndexBuffer();
            foreach (var face in faceSelectionState.SelectedFaces)
            {
                selectedFaceIndecies.Add(indexBuffer[face]);
                selectedFaceIndecies.Add(indexBuffer[face + 1]);
                selectedFaceIndecies.Add(indexBuffer[face + 2]);
            }

            var newSelection = MeshSplitterService.GrowFaceSelection(faceSelectionState.RenderObject.Geometry, selectedFaceIndecies, combineOverlappingVertexes);

            _commandFactory.CreateWithBuilder<FaceSelectionCommand>()
               .Configure(x => x.Configure(newSelection))
               .BuildAndExecute();
        }

        public void DuplicatedSelectedFacesToNewMesh(FaceSelectionState faceSelectionState, bool deleteOriginal)
        {
            _commandFactory.CreateWithBuilder<DuplicateFacesCommand>()
             .Configure(x => x.Configure(faceSelectionState.RenderObject, faceSelectionState.SelectedFaces, deleteOriginal))
             .BuildAndExecute();
        }

        public void ConvertSelectionToVertex(FaceSelectionState faceSelectionState)
        {
            _commandFactory.CreateWithBuilder<ConvertFacesToVertexSelectionCommand>()
                .Configure(x => x.Configure(faceSelectionState))
                .BuildAndExecute();
        }
    }
}
