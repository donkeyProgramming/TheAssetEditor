using GameWorld.Core.Components;
using GameWorld.Core.Components.Navigation;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Shared.Core.ErrorHandling;

namespace GameWorld.Core.Services
{
    public class FocusSelectableObjectService
    {
        private readonly ILogger _logger;
        private readonly SelectionManager _selectionManager;
        private readonly ArcBallCamera _camera;
        private readonly SceneManager _sceneManager;
        private readonly ViewportNavigationState _navigation;

        public FocusSelectableObjectService(SelectionManager selectionManager, ArcBallCamera arcBallCamera,
            SceneManager sceneManager, IScopedLogger scopedLogger, ViewportNavigationState navigation)
        {
            _navigation = navigation;
            _logger = scopedLogger.ForContext<FocusSelectableObjectService>();
            _selectionManager = selectionManager;
            _camera = arcBallCamera;
            _sceneManager = sceneManager;
        }

        public void LookAt(Vector3 position)
        {
            _navigation.CancelTransition();
            _camera.LookAt = position;
        }

        internal bool TryGetSelectionBounds(out BoundingBox bounds) =>
            ViewportSelectionBounds.TryGet(_selectionManager.GetState(), out bounds);

        public void FocusSelection()
        {
            _logger.Here().Information("Focusing on selection");
            var selection = _selectionManager.GetState();
            if (ViewportSelectionBounds.TryGet(selection, out var bounds))
            {
                FocusBounds(bounds, selection.Mode == GeometrySelectionMode.Object);
            }
            else if (selection.Mode is GeometrySelectionMode.Vertex or GeometrySelectionMode.Face &&
                selection.GetSingleSelectedObject() is { } node)
            {
                var origin = SceneManager.GetRenderWorldMatrix(node).Translation;
                FocusBounds(new BoundingBox(origin, origin), resize: false);
            }
        }

        public void FocusScene()
        {
            var mainNode = _sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel);
            if (mainNode != null)
                FocusObjects(mainNode.GetMeshNodes(0).Cast<ISelectable>().ToList());
        }

        public void FocusObjects(List<ISelectable> items)
        {
            if (ViewportSelectionBounds.TryGet(items, out var bounds))
                FocusBounds(bounds, resize: true);
        }

        private void FocusBounds(BoundingBox bounds, bool resize)
        {
            if (_navigation.TryFrameBounds(bounds))
                return;

            LookAt((bounds.Min + bounds.Max) * 0.5f);
            if (resize)
                _camera.Zoom = Vector3.Distance(bounds.Min, bounds.Max) * 0.5f / MathF.Tan(MathHelper.PiOver4 * 0.5f);
        }

        public void ResetCamera()
        {
            if (_navigation.TryReset())
                return;

            LookAt(Vector3.Zero);
            _camera.Zoom = 10;
        }
    }
}
