using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;


namespace Editors.KitbasherEditor.ChildEditors.PinTool.Commands
{
    public class SkinWrapRiggingCommand : IAeUndoCommandCommand
    {
        private readonly ILogger _logger;
        private readonly SelectionManager _selectionManager;

        private ISelectionState? _selectionOldState;
        private List<MeshObject>? _originalGeometries;
        private List<Rmv2MeshNode> _giveAnimationToList = [];
        private List<Rmv2MeshNode> _takeAnimationFromList = [];

        public string HintText { get => "Skin wrap re-rigging"; }
        public bool IsMutation => _giveAnimationToList.Any(SceneNodeHelper.IsPartOfEditableModel);

        public SkinWrapRiggingCommand(SelectionManager selectionManager, IScopedLogger scopedLogger)
        {
            _logger = scopedLogger.ForContext<SkinWrapRiggingCommand>();
            _selectionManager = selectionManager;
        }

        public void Configure(IEnumerable<Rmv2MeshNode> giveAnimationTo, List<Rmv2MeshNode> takeAnimationFrom)
        {
            _giveAnimationToList = giveAnimationTo.ToList();
            _takeAnimationFromList = takeAnimationFrom;
        }

        public void Execute()
        {
            if (_takeAnimationFromList.Count == 0 || _giveAnimationToList.Count == 0)
                throw new InvalidOperationException("SkinWrapRiggingCommand not configured before Execute");

            _originalGeometries = _giveAnimationToList.Select(x => x.Geometry.Clone()).ToList();
            foreach (var geo in _originalGeometries)
                geo.RemoveGraphicsCardResources();

            _selectionOldState = _selectionManager.GetStateCopy();

            var firstSource = _takeAnimationFromList[0];
            _logger.Here().Information("Executing skin wrap: {TargetCount} target meshes, {SourceCount} source meshes, vertex format '{Format}'",
                _giveAnimationToList.Count, _takeAnimationFromList.Count, firstSource.Geometry.VertexFormat);

            foreach (var giveAnimationTo in _giveAnimationToList)
            {
                giveAnimationTo.Geometry.ChangeVertexType(firstSource.Geometry.VertexFormat, false);
                giveAnimationTo.Geometry.UpdateSkeletonName(firstSource.Geometry.SkeletonName);

                var maxBoneInfluences = giveAnimationTo.Geometry.WeightCount;

                for (var i = 0; i < giveAnimationTo.Geometry.VertexCount(); i++)
                {
                    var localVertexPos = giveAnimationTo.Geometry.VertexArray[i].Position3();
                    var worldVertexPos = localVertexPos + giveAnimationTo.Position;

                    var result = RegiggingHelper.FindClosestBoneWeightsMultiMesh(worldVertexPos, _takeAnimationFromList, maxBoneInfluences);

                    giveAnimationTo.Geometry.SetVertexBlendIndex(i, result.BoneIndices);
                    giveAnimationTo.Geometry.SetVertexWeights(i, result.BlendWeights);
                }

                giveAnimationTo.Geometry.RebuildVertexBuffer();
            }
        }

        public void Undo()
        {
            if (_originalGeometries == null || _selectionOldState == null)
                return;

            for (var i = 0; i < _giveAnimationToList.Count; i++)
            {
                _giveAnimationToList[i].Geometry.RemoveGraphicsCardResources(); // Remove old
                _originalGeometries[i].EnsureGraphicsResourcesCreated();        // Enable new
                _giveAnimationToList[i].Geometry = _originalGeometries[i];      // Swap
            }

            _selectionManager.SetState(_selectionOldState);
        }
    }
}
