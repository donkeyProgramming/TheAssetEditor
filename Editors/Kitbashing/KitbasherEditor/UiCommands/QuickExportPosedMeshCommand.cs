using Editors.KitbasherEditor.Commands;
using Editors.Shared.Core.ImportExport;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Editors.KitbasherEditor.Services.SceneSaving;
using Editors.KitbasherEditor.Services.SceneSaving.Geometry;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.GameFormats.RigidModel;
using Editors.KitbasherEditor.Core.MenuSystem;

namespace Editors.KitbasherEditor.UiCommands
{
    public class QuickExportPosedMeshCommand : ITransientKitbasherUiCommand
    {
        // The formats on offer come from the exporter plugins that are turned on, such as glTF Import and Export
        public string ToolTip { get; set; } = "Pose selected mesh at current frame and open export dialog";
        public ActionEnabledRule EnabledRule => ActionEnabledRule.AtleastOneObjectSelected;
        public Hotkey? HotKey { get; } = null;

        private readonly AnimationsContainerComponent _animationsContainerComponent;
        private readonly SelectionManager _selectionManager;
        private readonly SceneManager _sceneManager;
        private readonly NodeToRmvSaveHelper _nodeToRmvSaveHelper;
        private readonly ApplicationSettingsService _applicationSettingsService;
        private readonly IExportFileContextMenuHelper _exportFileContextMenuHelper;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;

        public QuickExportPosedMeshCommand(
            AnimationsContainerComponent animationsContainerComponent,
            SelectionManager selectionManager,
            SceneManager sceneManager,
            NodeToRmvSaveHelper nodeToRmvSaveHelper,
            ApplicationSettingsService applicationSettingsService,
            IExportFileContextMenuHelper exportFileContextMenuHelper,
            IStandardDialogs standardDialogs,
            LocalizationManager localizationManager)
        {
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
            _animationsContainerComponent = animationsContainerComponent;
            _selectionManager = selectionManager;
            _sceneManager = sceneManager;
            _nodeToRmvSaveHelper = nodeToRmvSaveHelper;
            _applicationSettingsService = applicationSettingsService;
            _exportFileContextMenuHelper = exportFileContextMenuHelper;
        }

        public void Execute()
        {
            try
            {
                // Get the current animation frame
                var animationPlayers = _animationsContainerComponent;
                var mainPlayer = animationPlayers.Get("MainPlayer");

                var frame = mainPlayer.GetCurrentAnimationFrame();
                if (frame is null)
                {
                    _standardDialogs.ShowDialogBox(_localizationManager.Get("KitbasherTool.AnimationNeeded"), _localizationManager.Get("Dialog.ErrorTitle"));
                    return;
                }

                var state = _selectionManager.GetState<ObjectSelectionState>();
                var selectedObjects = state.SelectedObjects();
                var selectedMeshNodes = selectedObjects.OfType<Rmv2MeshNode>().ToList();

                if (!selectedMeshNodes.Any())
                {
                    _standardDialogs.ShowDialogBox(_localizationManager.Get("KitbasherTool.NoMeshSelected"), _localizationManager.Get("Dialog.ErrorTitle"));
                    return;
                }

                // Says which plugins add exporters, before any work is done
                var exportTarget = PackFile.CreateFromBytes("posed.rigid_model_v2", []);
                if (!_exportFileContextMenuHelper.CanExportFile(exportTarget))
                {
                    _exportFileContextMenuHelper.ShowDialog(exportTarget);
                    return;
                }

                // Everything below works on copies outside the scene: the model, its save settings and the pack stay as they are
                var meshes = new List<Rmv2MeshNode>();
                try
                {
                    var lod = new Rmv2LodNode("Lod 0", 0);
                    var model = new Rmv2ModelNode("posedMesh_Export");
                    model.AddObject(lod);
                    foreach (var meshNode in selectedMeshNodes)
                    {
                        var copy = SceneNodeHelper.CloneNode(meshNode);
                        copy.Name = meshNode.Name;
                        meshes.Add(copy);
                        lod.AddObject(copy);
                    }

                    var poseCommand = new CreateAnimatedMeshPoseCommand();
                    poseCommand.Configure(meshes, frame, true);
                    poseCommand.Execute();

                    var mainNode = _sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel);
                    var settings = new GeometrySaveSettings(_applicationSettingsService)
                    {
                        NumberOfLodsToGenerate = 1,
                        OnlySaveVisible = false,
                        AttachmentPoints = mainNode.AttachmentPoints,
                    };
                    settings.RefreshLodSettings();

                    var version = settings.GeometryOutputType == GeometryStrategy.Rmv6 ? RmvVersionEnum.RMV2_V6 : RmvVersionEnum.RMV2_V7;
                    var rmvFile = _nodeToRmvSaveHelper.Generate(model, version, mainNode.SkeletonNode.Skeleton, settings);
                    var fileBytes = ModelFactory.Create().Save(rmvFile);

                    _exportFileContextMenuHelper.ShowDialog(PackFile.CreateFromBytes($"posed_{Guid.NewGuid():N}.rigid_model_v2", fileBytes));
                }
                finally
                {
                    foreach (var mesh in meshes)
                        mesh.Geometry.RemoveGraphicsCardResources();
                }
            }
            catch (Exception ex)
            {
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("KitbasherTool.QuickExport.Failed"), ex.Message), _localizationManager.Get("Dialog.ErrorTitle"));
            }
        }
    }
}
