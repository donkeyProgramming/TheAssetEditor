using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Editors.BmdEditor.Elements;
using Editors.BmdEditor.Exporting;
using Editors.BmdEditor.Services;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.WpfWindow;
using Microsoft.Xna.Framework;
using Shared.Core.Commands;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
using Shared.GameFormats.Bmd;
using Shared.GameFormats.RigidModel.Transforms;
using Shared.Ui.Common;

namespace Editors.BmdEditor.ViewModels
{
    public class BmdEditorViewModel : NotifyPropertyChangedImpl, IEditorInterface, IFileEditor, ISaveableEditor, IDisposable
    {
        private readonly IPackFileService _packFileService;
        private readonly IEditorManager _editorCreator;
        private readonly IStandardDialogs _standardDialogs;
        private readonly UnsavedChangesGuard _unsavedChanges;
        private readonly IPackFileDialogs _packFileDialogs;
        private readonly IFileSystemAccess _fileSystemAccess;
        private readonly IFileSaveService _fileSaveService;
        private readonly Shared.Core.Events.IEventHub _eventHub;
        private BmdFile? _bmdFile;

        private string _displayName = "BMD Editor";
        public string DisplayName { get => _displayName; set => SetAndNotify(ref _displayName, value); }
        public PackFile CurrentFile { get; private set; } = null!;
        public string StatusText { get; set; } = "Ready";

        private bool _hasUnsavedChanges;
        public bool HasUnsavedChanges
        {
            get => _hasUnsavedChanges;
            set => SetAndNotify(ref _hasUnsavedChanges, value);
        }

        public BmdFile? BmdFile
        {
            get => _bmdFile;
            set => SetAndNotify(ref _bmdFile, value);
        }

        public ObservableCollection<BmdElementViewModel> AllElements { get; } = [];
        public ObservableCollection<BattlefieldBuildingViewModel> BattlefieldBuildings { get; } = [];
        public ObservableCollection<BattlefieldBuildingFarViewModel> BattlefieldBuildingFars { get; } = [];
        public ObservableCollection<CaptureLocationViewModel> CaptureLocations { get; } = [];
        public ObservableCollection<EFLineViewModel> EFLines { get; } = [];
        public ObservableCollection<GoOutlineViewModel> GoOutlines { get; } = [];
        public ObservableCollection<NonTerrainOutlineViewModel> NonTerrainOutlines { get; } = [];
        public ObservableCollection<BuildingProjectileEmitterViewModel> BuildingProjectileEmitters { get; } = [];
        public ObservableCollection<ZonesTemplateViewModel> ZonesTemplates { get; } = [];
        public ObservableCollection<BmdInfoViewModel> BmdInfos { get; } = [];
        public ObservableCollection<PropInfoViewModel> Props { get; } = [];
        public ObservableCollection<VfxInfoViewModel> VfxInfos { get; } = [];
        public ObservableCollection<PointLightInfoViewModel> PointLights { get; } = [];
        public ObservableCollection<SpotLightInfoViewModel> SpotLights { get; } = [];
        public ObservableCollection<SoundInfoViewModel> Sounds { get; } = [];
        public ObservableCollection<PolyMeshInfoViewModel> PolyMeshes { get; } = [];
        public ObservableCollection<LightProbeInfoViewModel> LightProbes { get; } = [];
        public ObservableCollection<TerrainHoleInfoViewModel> TerrainHoles { get; } = [];
        public ObservableCollection<PlayableAreaViewModel> PlayableAreas { get; } = [];
        public ObservableCollection<CscInfoViewModel> CscInfos { get; } = [];
        public ObservableCollection<DeploymentViewModel> Deployments { get; } = [];

        /// <summary>Category sections shown in the (collapsible) component tree - built from the
        /// typed collections above whenever they're (re)loaded.</summary>
        public ObservableCollection<BmdCategoryGroupViewModel> ComponentGroups { get; } = [];

        public ICommand RefreshCommand { get; }
        public IRelayCommand ExportCommand { get; }
        public ICommand NewCommand { get; }
        public ICommand OpenCommand { get; }
        public ICommand SaveCommand { get; }
        public ICommand UndoCommand { get; }
        public ICommand RedoCommand { get; }
        public bool CanUndo => _history.CanUndo;
        public bool CanRedo => _history.CanRedo;
        public ICommand NavigateToReferencedFileCommand { get; }
        public ICommand GizmoTranslateCommand { get; }
        public ICommand GizmoRotateCommand { get; }
        public ICommand GizmoScaleCommand { get; }
        public ICommand GizmoOffCommand { get; }
        public ICommand AddPropCommand { get; }
        public ICommand AddDecalCommand { get; }
        public ICommand AddVfxCommand { get; }
        public ICommand AddPointLightCommand { get; }
        public ICommand AddSpotLightCommand { get; }
        public ICommand AddSoundCommand { get; }
        public ICommand AddPolyMeshCommand { get; }
        public ICommand AddLightProbeCommand { get; }
        public ICommand AddTerrainHoleCommand { get; }
        public ICommand AddCscCommand { get; }
        public ICommand DeleteSelectedCommand { get; }

        private BmdElementViewModel? _selectedComponent;
        public BmdElementViewModel? SelectedComponent
        {
            get => _selectedComponent;
            set
            {
                SetAndNotify(ref _selectedComponent, value);
                NotifyPropertyChanged(nameof(HasSelection));
                NotifyPropertyChanged(nameof(CanDeleteSelection));
            }
        }

        public bool HasSelection => SelectedComponent != null;
        public bool CanDeleteSelection => FindInFile(SelectedComponent) != null;

        private string _componentDetails = "Select a component to view details";
        public string ComponentDetails
        {
            get => _componentDetails;
            set => SetAndNotify(ref _componentDetails, value);
        }

        private readonly BmdSceneCreator _bmdSceneCreator;
        private readonly SelectionManager _selectionManager;
        private readonly BmdElementLoader _bmdElementLoader;
        private readonly BmdGizmoComponent _gizmo;

        // The BMD as written bytes before and after each edit; the selection is the element's index in AllElements.
        private readonly SnapshotEditHistory<int> _history;

        public IWpfGame Scene { get; set; }

        public BmdEditorViewModel(
            IPackFileService packFileService,
            IEditorManager editorCreator,
            IStandardDialogs standardDialogs,
            UnsavedChangesGuard unsavedChanges,
            IPackFileDialogs packFileDialogs,
            IFileSystemAccess fileSystemAccess,
            IFileSaveService fileSaveService,
            Shared.Core.Events.IEventHub eventHub,
            IWpfGame gameWorld,
            BmdSceneCreator bmdSceneCreator,
            SelectionManager selectionManager,
            IComponentInserter componentInserter,
            BmdElementLoader bmdElementLoader,
            BmdGizmoComponent gizmoComponent)
        {
            _packFileService = packFileService;
            _editorCreator = editorCreator;
            _standardDialogs = standardDialogs;
            _unsavedChanges = unsavedChanges;
            _packFileDialogs = packFileDialogs;
            _fileSystemAccess = fileSystemAccess;
            _fileSaveService = fileSaveService;
            _eventHub = eventHub;
            _bmdSceneCreator = bmdSceneCreator;
            _selectionManager = selectionManager;
            _bmdElementLoader = bmdElementLoader;
            _gizmo = gizmoComponent;

            Scene = gameWorld;

            // Ensure all game components are added to the editor
            componentInserter.Execute();

            RefreshCommand = new RelayCommand(Refresh);
            // The Terry export writes a campaign prefab project, so battle-map .bin BMDs are left out.
            ExportCommand = new RelayCommand(Export, () => CurrentFile != null && BmdFileNames.IsPrefab(CurrentFile.Name));
            NewCommand = new RelayCommand(New);
            OpenCommand = new RelayCommand(Open);
            SaveCommand = new RelayCommand(() => Save());
            UndoCommand = new RelayCommand(() => { WpfHelpers.CommitFocusedTextBox(); _history.Undo(); });
            RedoCommand = new RelayCommand(() => { WpfHelpers.CommitFocusedTextBox(); _history.Redo(); });
            NavigateToReferencedFileCommand = new RelayCommand<string>(NavigateToReferencedFile);
            GizmoTranslateCommand = new RelayCommand(() => _gizmo.SetMode(GameWorld.Core.Components.Gizmo.GizmoMode.Translate));
            GizmoRotateCommand = new RelayCommand(() => _gizmo.SetMode(GameWorld.Core.Components.Gizmo.GizmoMode.Rotate));
            GizmoScaleCommand = new RelayCommand(() => _gizmo.SetMode(GameWorld.Core.Components.Gizmo.GizmoMode.NonUniformScale));
            GizmoOffCommand = new RelayCommand(_gizmo.Disable);
            AddPropCommand = new RelayCommand(AddProp);
            AddDecalCommand = new RelayCommand(AddDecal);
            AddVfxCommand = new RelayCommand(AddVfx);
            AddPointLightCommand = new RelayCommand(AddPointLight);
            AddSpotLightCommand = new RelayCommand(AddSpotLight);
            AddSoundCommand = new RelayCommand(AddSound);
            AddPolyMeshCommand = new RelayCommand(AddPolyMesh);
            AddLightProbeCommand = new RelayCommand(AddLightProbe);
            AddTerrainHoleCommand = new RelayCommand(AddTerrainHole);
            AddCscCommand = new RelayCommand(AddCsc);
            DeleteSelectedCommand = new RelayCommand(DeleteSelected);

            _eventHub.Register<SelectionChangedEvent>(this, OnSelectionChanged);

            _history = new SnapshotEditHistory<int>(() => BmdWriter.Write(BmdFile!), () => SelectedComponent == null ? -1 : AllElements.IndexOf(SelectedComponent), ApplySnapshot);
            _history.Changed += () =>
            {
                HasUnsavedChanges = _history.HasUnsavedChanges;
                NotifyPropertyChanged(nameof(CanUndo));
                NotifyPropertyChanged(nameof(CanRedo));
            };
            _gizmo.DragStarted += _history.BeginGesture;
            _gizmo.DragEnded += () => RecordOrMarkUnrecorded(() => _history.EndGesture());
        }

        public void LoadFile(PackFile packFile)
        {
            // Parsed first: a file that fails to load must not take over the open file's save destination.
            var data = packFile.DataSource.ReadData();
            using var stream = new MemoryStream(data);
            ShowFile(new BmdParser(stream).Parse(), packFile, packFile.Name, data);
        }

        // An empty WH3 prefab with no file yet; the first Save asks where to put it
        private void New()
        {
            if (!_unsavedChanges.MayReplace(this))
                return;
            ShowFile(BmdElementFactory.CreateEmptyPrefab(), null, "New prefab.bmd");
            _history.MarkUnsaved();
        }

        private void ShowFile(BmdFile parsed, PackFile? packFile, string name, byte[]? loadedBytes = null)
        {
            // The first undo snapshot is taken before any editor state changes, so a file the writer
            // refuses can't leave the editor half switched. Such a file falls back to its loaded bytes.
            byte[] firstSnapshot;
            try
            {
                firstSnapshot = BmdWriter.Write(parsed);
            }
            catch when (loadedBytes != null)
            {
                firstSnapshot = loadedBytes;
            }

            CurrentFile = packFile!;
            DisplayName = name;
            ExportCommand.NotifyCanExecuteChanged();
            _gizmo.SetTarget(null);
            SelectedComponent = null;
            ComponentDetails = "Select a component to view details";

            BmdFile = parsed;
            _history.InitializeLoadedDocument(firstSnapshot);

            // A (re)load reads everything from the packs again, referenced BMDs and prop models included.
            _bmdElementLoader.ClearReferencedBmdCache();
            PopulateViewModels();
            _bmdSceneCreator.BuildScene(BmdFile!, AllElements, reuseLoadedModels: false);
        }

        // Records an edit already made to BmdFile as one undo step (inside a gizmo drag, the drag records when it ends)
        private void Edited(int? selectedIndexBefore = null) => RecordOrMarkUnrecorded(() =>
        {
            if (selectedIndexBefore is int index)
                _history.RecordChange(index);
            else
                _history.RecordChange();
        });

        private void RecordOrMarkUnrecorded(Action record)
        {
            try
            {
                record();
            }
            catch (Exception e)
            {
                // A value the writer can't write yet: still unsaved, the next edit that writes records from the last good state
                _history.MarkUnrecordedChange();
                StatusText = $"Edit not added to undo: {e.Message}";
            }
        }

        private void ApplySnapshot(byte[] bytes, int selectedIndex)
        {
            using var stream = new MemoryStream(bytes);
            _gizmo.SetTarget(null);
            _selectionManager.GetState<ObjectSelectionState>()?.Clear();
            SelectedComponent = null;
            ComponentDetails = "Select a component to view details";

            BmdFile = new BmdParser(stream).Parse();
            RebuildAfterEdit();

            if (selectedIndex >= 0 && selectedIndex < AllElements.Count)
                SelectComponent(AllElements[selectedIndex]);
        }

        /// <summary>After an element is added or deleted: rebuilds the view models and the scene from
        /// the in-memory BmdFile, reusing the referenced BMDs and prop models already loaded.</summary>
        private void RebuildAfterEdit()
        {
            PopulateViewModels();
            _bmdSceneCreator.BuildScene(BmdFile!, AllElements, reuseLoadedModels: true);
        }

        // "Add" menu: add a default element to its BmdFile list, rebuild the scene and view models
        // from the in-memory BmdFile, and select the new element.

        private void FinishAdd(Func<BmdElementViewModel?> findNewElement)
        {
            if (BmdFile == null)
                return;

            RebuildAfterEdit();
            Edited();

            var newElement = findNewElement();
            if (newElement != null)
                SelectComponent(newElement);
        }

        private void AddProp()
        {
            if (BmdFile == null)
                return;
            var result = _packFileDialogs.DisplayBrowseDialog([".rigid_model_v2", ".wsmodel"]);
            if (result.Result == false || result.File == null)
                return;

            BmdFile.PropInfos.Add(BmdElementFactory.CreateProp(_packFileService.GetFullPath(result.File)));
            FinishAdd(() => Props.LastOrDefault());
        }

        private void AddDecal()
        {
            if (BmdFile == null)
                return;
            var result = _packFileDialogs.DisplayBrowseDialog([".rigid_model_v2", ".wsmodel"]);
            if (result.Result == false || result.File == null)
                return;

            BmdFile.PropInfos.Add(BmdElementFactory.CreateProp(_packFileService.GetFullPath(result.File), isDecal: true));
            FinishAdd(() => Props.LastOrDefault());
        }

        private void AddVfx()
        {
            if (BmdFile == null)
                return;
            var input = _standardDialogs.ShowTextInputDialog("VFX path (e.g. env_forest_dust)");
            if (input.Result == false || string.IsNullOrWhiteSpace(input.Text))
                return;

            BmdFile.VfxInfos.Add(BmdElementFactory.CreateVfx(input.Text.Trim()));
            FinishAdd(() => VfxInfos.LastOrDefault());
        }

        private void AddPointLight()
        {
            if (BmdFile == null)
                return;
            BmdFile.PointLights.Add(BmdElementFactory.CreatePointLight());
            FinishAdd(() => PointLights.LastOrDefault());
        }

        private void AddSpotLight()
        {
            if (BmdFile == null)
                return;
            BmdFile.SpotLights.Add(BmdElementFactory.CreateSpotLight());
            FinishAdd(() => SpotLights.LastOrDefault());
        }

        private void AddSound()
        {
            if (BmdFile == null)
                return;
            var input = _standardDialogs.ShowTextInputDialog("Sound event (e.g. Play_My_Sound)");
            if (input.Result == false || string.IsNullOrWhiteSpace(input.Text))
                return;

            BmdFile.Sounds.Add(BmdElementFactory.CreateSound(input.Text.Trim()));
            FinishAdd(() => Sounds.LastOrDefault());
        }

        private void AddPolyMesh()
        {
            if (BmdFile == null)
                return;
            var input = _standardDialogs.ShowTextInputDialog("Material name");
            if (input.Result == false)
                return;

            BmdFile.PolyMeshes.Add(BmdElementFactory.CreatePolyMesh(input.Text?.Trim() ?? string.Empty));
            FinishAdd(() => PolyMeshes.LastOrDefault());
        }

        private void AddLightProbe()
        {
            if (BmdFile == null)
                return;
            BmdFile.LightProbes.Add(BmdElementFactory.CreateLightProbe());
            FinishAdd(() => LightProbes.LastOrDefault());
        }

        private void AddTerrainHole()
        {
            if (BmdFile == null)
                return;
            BmdFile.TerrainHoles.Add(BmdElementFactory.CreateTerrainHole());
            FinishAdd(() => TerrainHoles.LastOrDefault());
        }

        private void AddCsc()
        {
            if (BmdFile == null)
                return;
            var result = _packFileDialogs.DisplayBrowseDialog([".csc"]);
            if (result.Result == false || result.File == null)
                return;

            BmdFile.CscInfos.Add(BmdElementFactory.CreateCsc(_packFileService.GetFullPath(result.File)));
            FinishAdd(() => CscInfos.LastOrDefault());
        }

        // Only elements in this file's own lists: the children of a referenced BMD belong to that file.
        private (System.Collections.IList List, object Item)? FindInFile(BmdElementViewModel? element)
        {
            if (BmdFile == null)
                return null;

            (System.Collections.IList List, object Item)? entry = element switch
            {
                PropInfoViewModel prop => (BmdFile.PropInfos, prop.Prop),
                VfxInfoViewModel vfx => (BmdFile.VfxInfos, vfx.Vfx),
                PointLightInfoViewModel light => (BmdFile.PointLights, light.Light),
                SpotLightInfoViewModel light => (BmdFile.SpotLights, light.Light),
                SoundInfoViewModel sound => (BmdFile.Sounds, sound.Sound),
                PolyMeshInfoViewModel mesh => (BmdFile.PolyMeshes, mesh.Mesh),
                LightProbeInfoViewModel probe => (BmdFile.LightProbes, probe.Probe),
                TerrainHoleInfoViewModel hole => (BmdFile.TerrainHoles, hole.Hole),
                CscInfoViewModel csc => (BmdFile.CscInfos, csc.Csc),
                _ => null,
            };
            return entry is { } found && found.List.Contains(found.Item) ? entry : null;
        }

        private void DeleteSelected()
        {
            if (FindInFile(SelectedComponent) is not { } entry)
                return;

            var selectedIndex = AllElements.IndexOf(SelectedComponent!);
            entry.List.Remove(entry.Item);
            _gizmo.SetTarget(null);
            _selectionManager.GetState<ObjectSelectionState>()?.Clear();
            SelectedComponent = null;
            ComponentDetails = "Select a component to view details";

            RebuildAfterEdit();
            Edited(selectedIndex);
        }

        // A BMD picked from the loaded packs, the way a tab opened from the Tools menu gets one
        private void Open()
        {
            if (!_unsavedChanges.MayReplace(this))
                return;
            var picked = _packFileDialogs.DisplayBrowseDialog([BmdFileNames.BmdExtension, BmdFileNames.BinExtension], BmdFileNames.IsBmd);
            if (!picked.Result || picked.File == null)
                return;
            try
            {
                LoadFile(picked.File);
            }
            catch (Exception e)
            {
                _standardDialogs.ShowExceptionWindow(e, $"Failed to load '{picked.File.Name}' as a BMD file.");
            }
        }

        public bool Save()
        {
            if (BmdFile == null)
                return false;

            try
            {
                var bytes = BmdWriter.Write(BmdFile);
                var extension = CurrentFile == null ? BmdFileNames.BmdExtension : Path.GetExtension(CurrentFile.Name);
                var result = _fileSaveService.SaveOpenFile(CurrentFile, extension, bytes);
                if (result != null)
                {
                    CurrentFile = result;
                    DisplayName = result.Name;
                    ExportCommand.NotifyCanExecuteChanged();
                    _history.MarkSaved();
                    StatusText = $"Saved {result.Name}";
                    return true;
                }
                return false;
            }
            catch (Exception e)
            {
                _standardDialogs.ShowExceptionWindow(e, "Failed to save the BMD file. The file on disk is unchanged.");
                return false;
            }
        }

        private void PopulateViewModels()
        {
            if (BmdFile == null) return;

            AllElements.Clear();
            BattlefieldBuildings.Clear();
            BattlefieldBuildingFars.Clear();
            CaptureLocations.Clear();
            EFLines.Clear();
            GoOutlines.Clear();
            NonTerrainOutlines.Clear();
            BuildingProjectileEmitters.Clear();
            ZonesTemplates.Clear();
            BmdInfos.Clear();
            Props.Clear();
            VfxInfos.Clear();
            PointLights.Clear();
            SpotLights.Clear();
            Sounds.Clear();
            PolyMeshes.Clear();
            LightProbes.Clear();
            TerrainHoles.Clear();
            PlayableAreas.Clear();
            CscInfos.Clear();
            Deployments.Clear();

            _bmdElementLoader.LoadElements(BmdFile,
                AllElements, BmdInfos, BattlefieldBuildings, BattlefieldBuildingFars,
                CaptureLocations, EFLines, GoOutlines, NonTerrainOutlines,
                BuildingProjectileEmitters, ZonesTemplates, Props, VfxInfos,
                PointLights, SpotLights, Sounds, PolyMeshes, LightProbes,
                TerrainHoles, PlayableAreas, CscInfos, Deployments,
                loadChildBmds: true);

            // Mark the file dirty and push the edited transform back into the 3D view whenever a
            // transform (or other editable) property changes on any of the 10 editable categories.
            foreach (var element in AllElements)
                element.Modified += () => OnElementModified(element);

            _referencedElements.Clear();
            foreach (var reference in BmdInfos)
                AddReferencedElements(reference.ChildElements);

            RebuildComponentGroups();
        }

        // Elements of the BMDs this file references. They are shown, but belong to other files, so
        // the gizmo doesn't move them.
        private readonly HashSet<BmdElementViewModel> _referencedElements = [];

        private void AddReferencedElements(IEnumerable<BmdElementViewModel> elements)
        {
            foreach (var element in elements)
            {
                _referencedElements.Add(element);
                AddReferencedElements(element.Children);
            }
        }

        private void SetGizmoTarget(BmdElementViewModel? component) =>
            _gizmo.SetTarget(component != null && _referencedElements.Contains(component) ? null : component);

        /// <summary>Splits the flat typed collections into named, collapsible sections for the
        /// component tree - including separating decal props from regular props.</summary>
        private void RebuildComponentGroups()
        {
            ComponentGroups.Clear();

            void AddGroup(string header, IReadOnlyCollection<BmdElementViewModel> items)
            {
                if (items.Count > 0)
                    ComponentGroups.Add(new BmdCategoryGroupViewModel($"{header} ({items.Count})", items));
            }

            AddGroup("Props", Props.Where(p => !p.Prop.IsDecal).ToList());
            AddGroup("Decals", Props.Where(p => p.Prop.IsDecal).ToList());
            AddGroup("VFX", VfxInfos);
            AddGroup("Point Lights", PointLights);
            AddGroup("Spot Lights", SpotLights);
            AddGroup("Sounds", Sounds);
            AddGroup("Poly Meshes", PolyMeshes);
            AddGroup("Light Probes", LightProbes);
            AddGroup("Terrain Holes", TerrainHoles);
            AddGroup("Composite Scenes", CscInfos);
            AddGroup("Referenced BMDs", BmdInfos);
            AddGroup("Battlefield Buildings", BattlefieldBuildings);
            AddGroup("Battlefield Building Fars", BattlefieldBuildingFars);
            AddGroup("Capture Locations", CaptureLocations);
            AddGroup("EF Lines", EFLines);
            AddGroup("Go Outlines", GoOutlines);
            AddGroup("Non-Terrain Outlines", NonTerrainOutlines);
            AddGroup("Building Projectile Emitters", BuildingProjectileEmitters);
            AddGroup("Zones Templates", ZonesTemplates);
            AddGroup("Playable Areas", PlayableAreas);
            AddGroup("Deployments", Deployments);
        }

        private void OnElementModified(BmdElementViewModel element)
        {
            _bmdSceneCreator.RefreshVisual(element);
            Edited();
        }

        /// <summary>Marks the file dirty for details-panel fields bound directly to the underlying
        /// domain object (flags, strings, etc.) rather than through a dedicated view-model
        /// property - those plain POCOs don't raise <see cref="BmdElementViewModel.Modified"/>
        /// themselves.</summary>
        public void OnAuxFieldModified() => Edited();

        private void Refresh()
        {
            if (CurrentFile != null)
            {
                LoadFile(CurrentFile);
            }
        }

        private void Export()
        {
            if (BmdFile == null)
                return;

            var folderResult = _standardDialogs.ShowSystemFolderBrowserDialog();
            if (!folderResult.Result || string.IsNullOrWhiteSpace(folderResult.FolderPath))
                return;

            var baseName = Path.GetFileNameWithoutExtension(CurrentFile.Name);
            var project = BmdTerryProjectWriter.Build(BmdFile, BmdReferenceResolver.Create(_packFileService));

            var terryPath = Path.Combine(folderResult.FolderPath, baseName + ".terry");
            var layerPath = Path.Combine(folderResult.FolderPath, $"{baseName}.{project.LayerEntityId}.layer");

            _fileSystemAccess.FileWriteAllBytes(terryPath, Encoding.UTF8.GetBytes(project.TerryXml));
            _fileSystemAccess.FileWriteAllBytes(layerPath, Encoding.UTF8.GetBytes(project.LayerXml));
        }

        private void NavigateToReferencedFile(string? fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return;

            var referencedFile = _packFileService.FindFile(fileName);
            if (referencedFile != null)
            {
                var openCommand = new OpenEditorCommand(_editorCreator, _packFileService);
                openCommand.Execute(referencedFile);
            }
        }

        public void SelectComponent(BmdElementViewModel component)
        {
            SelectedComponent = component;
            ComponentDetails = BmdElementDetails.Describe(component);
            SetGizmoTarget(component);

            SelectComponentIn3DScene(component);
        }

        private void SelectComponentIn3DScene(BmdElementViewModel component)
        {
            if (_bmdSceneCreator.ComponentNodes.TryGetValue(component, out var sceneNode))
            {
                // Find the first selectable child node (Rmv2MeshNode implements ISelectable)
                var selectableNode = FindFirstSelectableNode(sceneNode);
                if (selectableNode != null)
                {
                    var objectSelection = _selectionManager.GetState<ObjectSelectionState>();
                    if (objectSelection != null)
                    {
                        objectSelection.Clear();
                        objectSelection.ModifySelectionSingleObject(selectableNode, false);
                    }
                }
            }
        }

        private static ISelectable? FindFirstSelectableNode(ISceneNode sceneNode)
        {
            if (sceneNode is ISelectable selectable)
                return selectable;
            
            foreach (var child in sceneNode.Children)
            {
                var found = FindFirstSelectableNode(child);
                if (found != null)
                    return found;
            }
            
            return null;
        }

        public void Close() 
        {
            _bmdSceneCreator.ClearHighlight();
            
            AllElements.Clear();
            BattlefieldBuildings.Clear();
            BattlefieldBuildingFars.Clear();
            CaptureLocations.Clear();
            EFLines.Clear();
            GoOutlines.Clear();
            NonTerrainOutlines.Clear();
            BuildingProjectileEmitters.Clear();
            ZonesTemplates.Clear();
            BmdInfos.Clear();
            Props.Clear();
            VfxInfos.Clear();
            PointLights.Clear();
            SpotLights.Clear();
            Sounds.Clear();
            PolyMeshes.Clear();
            LightProbes.Clear();
            TerrainHoles.Clear();
            PlayableAreas.Clear();
            CscInfos.Clear();
            Deployments.Clear();
            ComponentGroups.Clear();
        }

        private void OnSelectionChanged(SelectionChangedEvent selectionEvent)
        {
            if (selectionEvent.NewState is ObjectSelectionState objectSelection)
            {
                var selectedObject = objectSelection.GetSingleSelectedObject();
                if (selectedObject != null)
                {
                    var component = FindComponentBySceneNode(selectedObject);
                    if (component != null)
                    {
                        // Update the selected component in the UI without triggering another selection change
                        SelectedComponent = component;
                        ComponentDetails = BmdElementDetails.Describe(component);
                        SetGizmoTarget(component);
                    }
                }
            }
        }

        private BmdElementViewModel? FindComponentBySceneNode(ISelectable sceneNode)
        {
            foreach (var kvp in _bmdSceneCreator.ComponentNodes)
            {
                var component = kvp.Key;
                var node = kvp.Value;

                // Check if this node or any of its children match the selected scene node
                if (IsNodeOrDescendant(node, sceneNode))
                    return component;
            }

            return null;
        }

        private static bool IsNodeOrDescendant(ISceneNode node, ISelectable target)
        {
            if (node == target)
                return true;
            
            foreach (var child in node.Children)
            {
                if (IsNodeOrDescendant(child, target))
                    return true;
            }
            
            return false;
        }


        public void Dispose()
        {
            _bmdSceneCreator.ClearHighlight();
            
            _eventHub?.UnRegister(this);
            GC.SuppressFinalize(this);
        }
    }

    /// <summary>A collapsible, named section of the component tree (e.g. "Props (12)"), grouping
    /// one category's elements together instead of showing everything in one flat list.</summary>
    public class BmdCategoryGroupViewModel(string header, IReadOnlyCollection<BmdElementViewModel> items)
    {
        public string Header { get; } = header;
        public IReadOnlyCollection<BmdElementViewModel> Items { get; } = items;
    }
}
