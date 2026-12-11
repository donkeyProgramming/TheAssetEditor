using System.IO;
using Editors.KitbasherEditor.Commands;
using Editors.Shared.Core.ImportExport;
using Editors.KitbasherEditor.Core.MenuBarViews;
using GameWorld.Core.Commands.Object;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Editors.KitbasherEditor.Services.SceneSaving;
using Shared.Core.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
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
        private readonly IUiCommandFactory _commandFactory;
        private readonly SceneManager _sceneManager;
        private readonly SaveService _saveService;
        private readonly GeometrySaveSettings _saveSettings;
        private readonly IExportFileContextMenuHelper _exportFileContextMenuHelper;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;

        public QuickExportPosedMeshCommand(
            AnimationsContainerComponent animationsContainerComponent,
            SelectionManager selectionManager,
            IUiCommandFactory commandFactory,
            SceneManager sceneManager,
            SaveService saveService,
            GeometrySaveSettings saveSettings,
            IExportFileContextMenuHelper exportFileContextMenuHelper,
            IStandardDialogs standardDialogs,
            LocalizationManager localizationManager)
        {
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
            _animationsContainerComponent = animationsContainerComponent;
            _selectionManager = selectionManager;
            _commandFactory = commandFactory;
            _sceneManager = sceneManager;
            _saveService = saveService;
            _saveSettings = saveSettings;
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

                // Step 1: Create a posed static mesh (same as CreateStaticMeshCommand)
                var meshes = new List<Rmv2MeshNode>();
                var groupNodeContainer = new GroupNode("posedMesh_Export");
                var root = _sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel);
                var lod0 = root.GetLodNodes()[0];
                lod0.AddObject(groupNodeContainer);

                // Hide originals while we create posed copies so they are not included in the save
                var originalVisibility = new Dictionary<Rmv2MeshNode, bool>();
                foreach (var meshNode in selectedMeshNodes)
                {
                    originalVisibility[meshNode] = meshNode.IsVisible;
                    meshNode.IsVisible = false;

                    var cpy = SceneNodeHelper.CloneNode(meshNode) as Rmv2MeshNode;
                    if (cpy != null)
                    {
                        cpy.IsVisible = true;
                        groupNodeContainer.AddObject(cpy);
                        meshes.Add(cpy);
                    }
                }

                // Step 2: Pose the meshes at the current animation frame
                _commandFactory.CreateWithBuilder<CreateAnimatedMeshPoseCommand>()
                    .IsUndoable(false)
                    .Configure(x => x.Configure(meshes, frame, true))
                    .BuildAndExecute();

                // Step 3: Save the posed mesh to a temporary file
                var tempPath = Path.Combine(Path.GetTempPath(), $"posed_{Guid.NewGuid():N}.rigid_model_v2");

                // Update save settings with temp path
                _saveSettings.OutputName = tempPath;

                // Temporarily replace LOD children so only the posed group is saved
                var lodNodes = root.GetLodNodes();
                var originalLodChildren = new Dictionary<Rmv2LodNode, List<ISceneNode>>();
                foreach (var lod in lodNodes)
                {
                    originalLodChildren[lod] = new List<ISceneNode>(lod.Children);
                    lod.Children.Clear();
                }

                // Add posed group to lod0 for saving
                if (lodNodes.Count > 0)
                    lodNodes[0].AddObject(groupNodeContainer);

                var saveResult = _saveService.Save(root, _saveSettings);
                if (saveResult is null || saveResult.Status == false)
                {
                    // Restore LOD children before returning
                    foreach (var kv in originalLodChildren)
                    {
                        var lod = kv.Key;
                        var list = kv.Value;
                        lod.Children.Clear();
                        foreach (var child in list)
                            lod.AddObject(child);
                    }

                    _standardDialogs.ShowDialogBox(_localizationManager.Get("KitbasherTool.QuickExport.SaveFailed"), _localizationManager.Get("Dialog.ErrorTitle"));
                    return;
                }

                // Step 4: Create a PackFile from the temporary file and export
                try
                {
                    // If the save returned an in-memory RmvFile, serialize that; otherwise read the file bytes
                    byte[] fileBytes;
                    if (saveResult.GeneratedMesh != null)
                    {
                        // Serialize RmvFile to bytes
                        fileBytes = ModelFactory.Create().Save(saveResult.GeneratedMesh);
                    }
                    else if (!string.IsNullOrWhiteSpace(saveResult.GeneratedMeshPath) && File.Exists(saveResult.GeneratedMeshPath))
                    {
                        fileBytes = File.ReadAllBytes(saveResult.GeneratedMeshPath);
                    }
                    else
                    {
                        // Fallback: try reading tempPath if it exists
                        if (File.Exists(tempPath))
                            fileBytes = File.ReadAllBytes(tempPath);
                        else
                        {
                            _standardDialogs.ShowDialogBox(_localizationManager.Get("KitbasherTool.QuickExport.SaveFailed"), _localizationManager.Get("Dialog.ErrorTitle"));
                            return;
                        }
                    }

                    var posedPackFile = PackFile.CreateFromBytes(Path.GetFileName(tempPath), fileBytes);

                    _exportFileContextMenuHelper.ShowDialog(posedPackFile);

                    // Clean up temp file after export dialog closes
                    try
                    {
                        if (File.Exists(tempPath))
                            File.Delete(tempPath);
                    }
                    catch
                    {
                        // Ignore cleanup errors
                    }
                    finally
                    {
                        // Restore original visibility and remove the temporary posed group
                        foreach (var kv in originalVisibility)
                        {
                            kv.Key.IsVisible = kv.Value;
                        }

                        // Remove posed group from scene
                        var parent = groupNodeContainer.Parent;
                        if (parent != null)
                            parent.RemoveObject(groupNodeContainer);
                        // Restore original LOD children
                        foreach (var kv in originalLodChildren)
                        {
                            var lod = kv.Key;
                            var list = kv.Value;
                            lod.Children.Clear();
                            foreach (var child in list)
                                lod.AddObject(child);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("KitbasherTool.QuickExport.Failed"), ex.Message), _localizationManager.Get("Dialog.ErrorTitle"));
                }
            }
            catch (Exception ex)
            {
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("KitbasherTool.QuickExport.Failed"), ex.Message), _localizationManager.Get("Dialog.ErrorTitle"));
            }
        }
    }
}
